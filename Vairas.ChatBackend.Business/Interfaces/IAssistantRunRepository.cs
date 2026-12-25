namespace Vairas.ChatBackend.Business.Interfaces;

public interface IAssistantRunRepository
{
    Task<AssistantRun?> FindAsync(Guid schoolId, Guid conversationId, Guid id, CancellationToken ct);

    /// <summary>The run that answers the given message.</summary>
    Task<AssistantRun?> FindByTriggerMessageAsync(
        Guid schoolId,
        Guid conversationId,
        Guid messageId,
        CancellationToken ct
    );

    /// <summary>The runs of the conversation that are not closed yet; normally there is at most one.</summary>
    Task<IReadOnlyList<AssistantRun>> ListActiveAsync(Guid schoolId, Guid conversationId, CancellationToken ct);

    /// <summary>The queued and running runs whose deadline has passed.</summary>
    Task<IReadOnlyList<AssistantRun>> ListOverdueAsync(
        Guid schoolId,
        Guid conversationId,
        DateTimeOffset now,
        CancellationToken ct
    );

    void Add(AssistantRun run);
}
