namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class ToolInvocationRepository(ChatDbContext db) : IToolInvocationRepository
{
    /// <summary>One answer makes a handful of tool calls; the limit only bounds the read.</summary>
    private const int MaxRows = 100;

    /// <summary>A long conversation can leave more open calls behind; all of them are closed with it.</summary>
    private const int MaxRowsOfConversation = 1000;

    public Task<ToolInvocation?> FindAsync(Guid schoolId, Guid id, CancellationToken ct)
    {
        return db.ToolInvocations.SingleOrDefaultAsync(i => i.SchoolId == schoolId && i.Id == id, ct);
    }

    public Task<ToolInvocation?> FindActionAsync(Guid schoolId, Guid id, CancellationToken ct)
    {
        return db.ToolInvocations.SingleOrDefaultAsync(
            i => i.SchoolId == schoolId && i.Id == id && i.Effect == ToolEffect.Write,
            ct
        );
    }

    public Task<ToolInvocation?> FindActionUnderwayAsync(
        Guid schoolId,
        Guid conversationId,
        Guid? exceptId,
        CancellationToken ct
    )
    {
        return ActionsOfConversation(schoolId, conversationId)
            .Where(i => i.Status == InvocationStatus.Executing || i.Status == InvocationStatus.Unknown)
            .SingleOrDefaultAsync(i => exceptId == null || i.Id != exceptId, ct);
    }

    public async Task<IReadOnlyList<ToolInvocation>> ListActionsAwaitingDecisionAsync(
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    )
    {
        return await Ordered(
                ActionsOfConversation(schoolId, conversationId)
                    .Where(i =>
                        i.Status == InvocationStatus.AwaitingConfirmation || i.Status == InvocationStatus.Confirmed
                    )
            )
            .Take(MaxRows)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ToolInvocation>> ListActionsOfRunAsync(
        Guid schoolId,
        Guid runId,
        CancellationToken ct
    )
    {
        return await Ordered(
                db.ToolInvocations.Where(i =>
                    i.SchoolId == schoolId && i.RunId == runId && i.Effect == ToolEffect.Write
                )
            )
            .Take(MaxRows)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ToolInvocation>> ListUnfinishedOfConversationAsync(
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    )
    {
        return await Ordered(
                Unfinished(db.ToolInvocations.Where(i => i.SchoolId == schoolId && i.ConversationId == conversationId))
            )
            .Take(MaxRowsOfConversation)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ToolInvocation>> ListUnfinishedOfRunAsync(
        Guid schoolId,
        Guid runId,
        CancellationToken ct
    )
    {
        return await Ordered(Unfinished(db.ToolInvocations.Where(i => i.SchoolId == schoolId && i.RunId == runId)))
            .Take(MaxRows)
            .ToArrayAsync(ct);
    }

    public void Add(ToolInvocation invocation)
    {
        db.ToolInvocations.Add(invocation);
    }

    private IQueryable<ToolInvocation> ActionsOfConversation(Guid schoolId, Guid conversationId)
    {
        return db.ToolInvocations.Where(i =>
            i.SchoolId == schoolId && i.ConversationId == conversationId && i.Effect == ToolEffect.Write
        );
    }

    /// <summary>The states of <see cref="ToolInvocation.IsFinished"/>, written out so the database can filter by them.</summary>
    private static IQueryable<ToolInvocation> Unfinished(IQueryable<ToolInvocation> invocations)
    {
        return invocations.Where(i =>
            i.Status != InvocationStatus.Succeeded
            && i.Status != InvocationStatus.Rejected
            && i.Status != InvocationStatus.Failed
            && i.Status != InvocationStatus.Expired
            && i.Status != InvocationStatus.Cancelled
        );
    }

    private static IQueryable<ToolInvocation> Ordered(IQueryable<ToolInvocation> invocations)
    {
        return invocations.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id);
    }
}
