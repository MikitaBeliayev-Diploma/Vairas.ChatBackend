using System.Linq.Expressions;
using System.Text.Json;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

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
