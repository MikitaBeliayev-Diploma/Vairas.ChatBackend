namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>
/// Tool calls of the assistant. An action is a call with the effect <see cref="ToolEffect.Write"/>: something a
/// person confirms before it is carried out.
/// </summary>
public interface IToolInvocationRepository
{
    Task<ToolInvocation?> FindAsync(Guid schoolId, Guid id, CancellationToken ct);

    Task<ToolInvocation?> FindActionAsync(Guid schoolId, Guid id, CancellationToken ct);

    /// <summary>
    /// The action of the conversation that was sent to its owner and has no stored outcome yet, other than
    /// <paramref name="exceptId"/>. While there is one, no other action of the conversation is prepared or carried
    /// out.
    /// </summary>
    Task<ToolInvocation?> FindActionUnderwayAsync(
        Guid schoolId,
        Guid conversationId,
        Guid? exceptId,
        CancellationToken ct
    );

    /// <summary>The actions of the conversation a person can still confirm or have carried out.</summary>
    Task<IReadOnlyList<ToolInvocation>> ListActionsAwaitingDecisionAsync(
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    );

    /// <summary>Every action prepared or refused while the run was answered.</summary>
    Task<IReadOnlyList<ToolInvocation>> ListActionsOfRunAsync(Guid schoolId, Guid runId, CancellationToken ct);

    /// <summary>The calls of the conversation that are not finished.</summary>
    Task<IReadOnlyList<ToolInvocation>> ListUnfinishedOfConversationAsync(
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    );

    /// <summary>The calls of the run that are not finished.</summary>
    Task<IReadOnlyList<ToolInvocation>> ListUnfinishedOfRunAsync(Guid schoolId, Guid runId, CancellationToken ct);

    void Add(ToolInvocation invocation);
}
