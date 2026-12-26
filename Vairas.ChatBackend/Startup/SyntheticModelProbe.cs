namespace Vairas.ChatBackend.Startup;

/// <summary>
/// The <c>--probe-model</c> command: sends one made-up message to the configured model and reports whether it
/// answered. No school, no person and no tool takes part.
/// </summary>
public static class SyntheticModelProbe
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);

    public static async Task RunAsync()
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var options = configuration.GetSection(ConfigurationConstants.ModelSection).Get<ModelOptions>() ?? new();
        if (
            configuration[ConfigurationConstants.LiveProbeVariable] != ConfigurationConstants.LiveProbeSyntheticOnly
            || !options.Enabled
            || !options.AllowSyntheticCloud
            || options.RealPersonalDataEnabled
            || !Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != SecurityConstants.HttpsScheme
            || endpoint.UserInfo.Length != 0
            || string.IsNullOrWhiteSpace(options.Deployment)
            || string.IsNullOrWhiteSpace(options.Region)
        )
        {
            throw new InvalidOperationException(
                "Explicit synthetic-only probe and HTTPS model configuration required."
            );
        }

        var prompt = new PromptLibrary(
            Options.Create(
                configuration.GetSection(ConfigurationConstants.PromptSection).Get<PromptOptions>() ?? new()
            ),
            new DefaultChatLimits()
        );
        using var adapter = new AzureModelAdapter(options, prompt, TimeProvider.System);
        using var deadline = new CancellationTokenSource(Deadline);
        var deployment = new ModelDeployment
        {
            Provider = IntegrationConstants.ModelProvider,
            DeploymentName = options.Deployment,
            Region = options.Region,
            EndpointConfigKey = ConfigurationConstants.ModelEndpointKey,
            CredentialSecretRef = ConfigurationConstants.ModelCredentialKey,
        };
        var result = await adapter.GenerateAsync(
            deployment,
            [
                new ModelMessage(
                    "user",
                    "Synthetic test: reply with a short greeting. No personal data, school or action is involved."
                ),
            ],
            [],
            deadline.Token
        );
        if (string.IsNullOrWhiteSpace(result.Text) || result.Calls.Count != 0)
        {
            throw new InvalidOperationException("Unexpected probe response.");
        }

        Console.WriteLine(
            JsonSerializer.Serialize(
                new
                {
                    syntheticCloudProbe = "PASSED",
                    promptVersion = prompt.Version,
                    result.InputTokens,
                    result.OutputTokens,
                    businessDispatch = false,
                }
            )
        );
    }
}
