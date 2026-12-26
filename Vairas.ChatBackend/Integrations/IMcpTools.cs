namespace Vairas.ChatBackend.Integrations;

public interface IMcpTools
{
    Task<JsonElement> CallAsync(string name, JsonElement arguments, Guid school, ChatActor actor, CancellationToken ct);
}
