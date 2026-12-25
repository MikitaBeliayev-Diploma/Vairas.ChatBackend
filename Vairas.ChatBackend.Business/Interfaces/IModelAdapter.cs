namespace Vairas.ChatBackend.Business.Interfaces;

public interface IModelAdapter
{
    bool Enabled { get; }

    /// <summary>Version of the system prompt this adapter sends; recorded with every run.</summary>
    string PromptVersion => "chat-prompt/1";
    Task<ModelTurn> GenerateAsync(
        ModelDeployment model,
        IReadOnlyList<ModelMessage> messages,
        IReadOnlyList<ToolDefinition> tools,
        CancellationToken ct
    );
}
