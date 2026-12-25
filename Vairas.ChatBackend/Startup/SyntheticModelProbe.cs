using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Domain;
using Vairas.ChatBackend.Integrations;

namespace Vairas.ChatBackend.Startup;

public static class SyntheticModelProbe
{
    public static async Task RunAsync()
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var options = configuration.GetSection("Model").Get<ModelOptions>() ?? new();
        if (
            configuration["VAIRAS_CHAT_LIVE_PROBE"] != "synthetic-only"
            || !options.Enabled
            || !options.AllowSyntheticCloud
            || options.RealPersonalDataEnabled
            || !Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != "https"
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
            Microsoft.Extensions.Options.Options.Create(
                configuration.GetSection("Prompt").Get<PromptOptions>() ?? new()
            ),
            new FixedLimits()
        );
        using var adapter = new AzureModelAdapter(options, prompt, TimeProvider.System);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var deployment = new ModelDeployment
        {
            Provider = "AzureOpenAI",
            DeploymentName = options.Deployment,
            Region = options.Region,
            EndpointConfigKey = "Model:Endpoint",
            CredentialSecretRef = "Model:Credential",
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
            System.Text.Json.JsonSerializer.Serialize(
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

    private sealed class FixedLimits : Microsoft.Extensions.Options.IOptionsMonitor<ChatOptions>
    {
        public ChatOptions CurrentValue { get; } = new();

        public ChatOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<ChatOptions, string?> listener) => null;
    }
}
