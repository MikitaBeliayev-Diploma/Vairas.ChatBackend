using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using OpenAI;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Domain;
using AiMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Vairas.ChatBackend.Integrations;

public sealed class AzureModelAdapter(
    ModelOptions options,
    ISystemPrompt prompt,
    TimeProvider clock,
    ILogger<AzureModelAdapter>? logger = null
) : IModelAdapter, IDisposable
{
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
            || model.Provider != "AzureOpenAI"
            || model.DeploymentName != options.Deployment
            || model.Region != options.Region
            || model.EndpointConfigKey != "Model:Endpoint"
            || model.CredentialSecretRef != "Model:Credential"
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
            if (message.Role == "tool")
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
            Tools = tools.Select(t => (AITool)new Declaration(t)).ToList(),
            MaxOutputTokens = 2048,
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

    public const int ThrottleRetries = 2;
    private static readonly ModelTurn Filtered = new(null, [], ContentFiltered: true);

    private static bool IsContentFilter(ClientResultException e)
    {
        try
        {
            using var body = JsonDocument.Parse(e.GetRawResponse()?.Content.ToString() ?? "");
            return body.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("code", out var code)
                && code.GetString() == "content_filter";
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
            && double.TryParse(ms, System.Globalization.CultureInfo.InvariantCulture, out var milliseconds)
        )
        {
            delay = TimeSpan.FromMilliseconds(milliseconds);
        }
        else if (
            headers is not null
            && headers.TryGetValue("retry-after", out var s)
            && double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
        )
        {
            delay = TimeSpan.FromSeconds(seconds);
        }

        return delay < TimeSpan.Zero ? TimeSpan.Zero
            : delay > TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5)
            : delay;
    }

    public void Dispose() => client?.Dispose();

    private sealed class Declaration(ToolDefinition definition) : AIFunctionDeclaration
    {
        public override string Name => definition.Name;
        public override string Description => definition.Description;
        public override JsonElement JsonSchema => definition.Schema;
    }
}
