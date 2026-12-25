namespace Vairas.ChatBackend.Business.Interfaces;

public interface IReadToolRunner
{
    /// <summary>
    /// Reads facts from the service that owns them and records that the call was made. The facts themselves are not
    /// stored: they are context for one answer and are read again next time.
    /// </summary>
    Task<JsonElement> RunAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        ChatActor actor,
        CancellationToken ct
    );
}
