namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Sends the conversation to the model deployment in Azure OpenAI and reads its answer: text, or the tools it asks
/// to be called. What the conversation says is never logged here.
/// </summary>
public sealed class AzureModelAdapter(
    ModelOptions options,
    ISystemPrompt prompt,
    TimeProvider clock,
    ILogger<AzureModelAdapter>? logger = null
) : IModelAdapter, IDisposable
{
    public const int ThrottleRetries = 2;

    private const int MaxOutputTokens = 2048;
    private const string ToolRole = "tool";
    private const string ContentFilterCode = "content_filter";

    private static readonly TimeSpan LongestThrottleDelay = TimeSpan.FromSeconds(5);

    /// <summary>The answer to a prompt the safety filter of the provider stopped.</summary>
    private static readonly ModelTurn Filtered = new(null, [], ContentFiltered: true);

    private IChatClient? client;
    public bool Enabled => options.Enabled;
    public string PromptVersion => prompt.Version;

    public async Task<ModelTurn> GenerateAsync(
        ModelDeployment model,
        IReadOnlyList<ModelMessage> messages,
        IReadOnlyList<ToolDefinition> tools,
        CancellationToken ct
    )
    {
        if (
            !Enabled
            || !options.AllowSyntheticCloud
            || options.RealPersonalDataEnabled
            || model.Provider != IntegrationConstants.ModelProvider
            || model.DeploymentName != options.Deployment
            || model.Region != options.Region
            || model.EndpointConfigKey != ConfigurationConstants.ModelEndpointKey
            || model.CredentialSecretRef != ConfigurationConstants.ModelCredentialKey
        )
        {
            throw new ServiceUnavailableException(FailureReasons.ModelConfigurationInvalid);
        }

        var transportOptions = new AzureOpenAIClientOptions { RetryPolicy = new ClientRetryPolicy(0) };
        client ??= (
            options.ApiKey is null
                ? new AzureOpenAIClient(new Uri(options.Endpoint), new DefaultAzureCredential(), transportOptions)
                : new AzureOpenAIClient(
                    new Uri(options.Endpoint),
                    new AzureKeyCredential(options.ApiKey),
                    transportOptions
                )
        )
            .GetChatClient(options.Deployment)
            .AsIChatClient();
        try
        {
            return await GenerateWithAsync(client, prompt.Compose(clock.GetUtcNow()), messages, tools, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The run records only MODEL_FAILURE; the cause is logged here for operators. Only the exception type and the
            // provider's HTTP status are written, never prompt or message content.
            logger?.LogWarning(
                "Model call to deployment {Deployment} failed: {ExceptionType}, provider status {Status}",
                options.Deployment,
                e.GetType().FullName,
                (e as ClientResultException)?.Status
            );
            throw;
        }
    }

    public static async Task<ModelTurn> GenerateWithAsync(
        IChatClient client,
        string system,
        IReadOnlyList<ModelMessage> messages,
        IReadOnlyList<ToolDefinition> tools,
        CancellationToken ct
    )
    {
        // The system message comes from the versioned prompt templates (Prompts/*.md), never from code.
        var prompt = new List<AiMessage> { new(ChatRole.System, system) };
        foreach (var message in messages)
        {
            if (message.Role == ToolRole)
            {
                prompt.Add(
                    new(
                        ChatRole.Tool,
                        [
                            new FunctionResultContent(
                                message.CallId!,
                                JsonSerializer.Deserialize<JsonElement>(message.Text!)
                            ),
                        ]
                    )
                );
            }
            else if (message.Calls is { Count: > 0 })
            {
                prompt.Add(
                    new(
                        ChatRole.Assistant,
                        message
                            .Calls.Select(c =>
                                (AIContent)
                                    new FunctionCallContent(
                                        c.Id,
                                        c.Name,
                                        c.Arguments.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value)
                                    )
                            )
                            .ToList()
                    )
                );
            }
            else
            {
                prompt.Add(new(new ChatRole(message.Role), message.Text));
            }
        }
        var options = new Microsoft.Extensions.AI.ChatOptions
        {
            Tools = tools.Select(t => (AITool)new ToolDeclaration(t)).ToList(),
            MaxOutputTokens = MaxOutputTokens,
        };
        ChatResponse response;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                response = await client.GetResponseAsync(prompt, options, ct);
                break;
            }
            // The provider's safety filter (e.g. the jailbreak shield) rejected the prompt: answered as a refusal, not a failure.
            catch (ClientResultException e) when (e.Status == 400 && IsContentFilter(e))
            {
                return Filtered;
            }
            // A throttled call was rejected before the model saw it, so repeating it cannot repeat a tool call. The model
            // deadline of the caller still bounds the whole wait.
            catch (ClientResultException e) when (e.Status == 429 && attempt < ThrottleRetries)
            {
                await Task.Delay(ThrottleDelay(e, attempt), ct);
            }
        }
        if (response.FinishReason == ChatFinishReason.ContentFilter)
        {
            return Filtered;
        }

        var calls = response
            .Messages.SelectMany(m => m.Contents)
            .OfType<FunctionCallContent>()
            .Select(c => new ModelCall(
                c.CallId,
                c.Name,
                Wire.Element(c.Arguments ?? new Dictionary<string, object?>())
            ))
            .ToArray();
        return new(response.Text, calls, response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);
    }

    private static bool IsContentFilter(ClientResultException e)
    {
        try
        {
            using var body = JsonDocument.Parse(e.GetRawResponse()?.Content.ToString() ?? "");
            return body.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("code", out var code)
                && code.GetString() == ContentFilterCode;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The provider's own hint (retry-after-ms, retry-after) when present, otherwise 1 s, 2 s; never more than 5 s.</summary>
    public static TimeSpan ThrottleDelay(ClientResultException e, int attempt)
    {
        var headers = e.GetRawResponse()?.Headers;
        var delay = TimeSpan.FromSeconds(attempt + 1);
        if (
            headers is not null
            && headers.TryGetValue("retry-after-ms", out var ms)
            && double.TryParse(ms, CultureInfo.InvariantCulture, out var milliseconds)
        )
        {
            delay = TimeSpan.FromMilliseconds(milliseconds);
        }
        else if (
            headers is not null
            && headers.TryGetValue("retry-after", out var s)
            && double.TryParse(s, CultureInfo.InvariantCulture, out var seconds)
        )
        {
            delay = TimeSpan.FromSeconds(seconds);
        }

        return delay < TimeSpan.Zero ? TimeSpan.Zero
            : delay > LongestThrottleDelay ? LongestThrottleDelay
            : delay;
    }

    public void Dispose()
    {
        client?.Dispose();
    }
}
