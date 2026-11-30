using System.Text.Json;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.AI;
using OpenAI;
using System.ClientModel.Primitives;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Domain;
using AiMessage = Microsoft.Extensions.AI.ChatMessage;
using Vairas.ChatBackend.Configuration.Options;
namespace Vairas.ChatBackend.Integrations;


public sealed class AzureModelAdapter(ModelOptions options, ISystemPrompt prompt, TimeProvider clock) : IModelAdapter, IDisposable
{
    private IChatClient? client;
    public bool Enabled => options.Enabled;
    public string PromptVersion => prompt.Version;
    public async Task<ModelTurn> GenerateAsync(ModelDeployment model, IReadOnlyList<ModelMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct)
    {
        if (!Enabled || !options.AllowSyntheticCloud || options.RealPersonalDataEnabled || model.Provider != "AzureOpenAI" || model.DeploymentName != options.Deployment || model.Region != options.Region || model.EndpointConfigKey != "Model:Endpoint" || model.CredentialSecretRef != "Model:Credential") throw ChatErrors.Dependency("MODEL_CONFIGURATION_INVALID");
        var transportOptions = new AzureOpenAIClientOptions { RetryPolicy = new ClientRetryPolicy(0) };
        client ??= (options.ApiKey is null ? new AzureOpenAIClient(new Uri(options.Endpoint), new DefaultAzureCredential(), transportOptions) : new AzureOpenAIClient(new Uri(options.Endpoint), new AzureKeyCredential(options.ApiKey), transportOptions)).GetChatClient(options.Deployment).AsIChatClient();
        return await GenerateWithAsync(client, prompt.Compose(clock.GetUtcNow()), messages, tools, ct);
    }
    public static async Task<ModelTurn> GenerateWithAsync(IChatClient client, string system, IReadOnlyList<ModelMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct)
    {
        // The system message comes from the versioned prompt templates (Prompts/*.md), never from code.
        var prompt = new List<AiMessage> { new(ChatRole.System, system) };
        foreach (var message in messages)
        {
            if (message.Role == "tool") prompt.Add(new(ChatRole.Tool, [new FunctionResultContent(message.CallId!, JsonSerializer.Deserialize<JsonElement>(message.Text!))]));
            else if (message.Calls is { Count: > 0 }) prompt.Add(new(ChatRole.Assistant, message.Calls.Select(c => (AIContent)new FunctionCallContent(c.Id, c.Name, c.Arguments.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value))).ToList()));
            else prompt.Add(new(new ChatRole(message.Role), message.Text));
        }
        var response = await client.GetResponseAsync(prompt, new Microsoft.Extensions.AI.ChatOptions { Tools = tools.Select(t => (AITool)new Declaration(t)).ToList(), MaxOutputTokens = 2048 }, ct);
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().Select(c => new ModelCall(c.CallId, c.Name, Wire.Element(c.Arguments ?? new Dictionary<string, object?>()))).ToArray();
        return new(response.Text, calls, response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);
    }
    public void Dispose() => client?.Dispose();
    private sealed class Declaration(ToolDefinition definition) : AIFunctionDeclaration
    {
        public override string Name => definition.Name;
        public override string Description => definition.Description;
        public override JsonElement JsonSchema => definition.Schema;
    }
}
