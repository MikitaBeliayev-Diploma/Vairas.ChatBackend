namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class AssistantRunRepository(ChatDbContext db) : IAssistantRunRepository
{
    /// <summary>A conversation has one open run at most; the limit only bounds a read that should return one row.</summary>
    private const int MaxRows = 100;

    public Task<AssistantRun?> FindAsync(Guid schoolId, Guid conversationId, Guid id, CancellationToken ct)
    {
        return OfConversation(schoolId, conversationId).SingleOrDefaultAsync(r => r.Id == id, ct);
    }

    public Task<AssistantRun?> FindByTriggerMessageAsync(
        Guid schoolId,
        Guid conversationId,
        Guid messageId,
        CancellationToken ct
    )
    {
        return OfConversation(schoolId, conversationId).SingleOrDefaultAsync(r => r.TriggerMessageId == messageId, ct);
    }

    public async Task<IReadOnlyList<AssistantRun>> ListActiveAsync(
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    )
    {
        return await OfConversation(schoolId, conversationId)
            .Where(r =>
                r.Status == RunStatus.Queued
                || r.Status == RunStatus.Running
                || r.Status == RunStatus.AwaitingConfirmation
            )
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(MaxRows)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<AssistantRun>> ListOverdueAsync(
        Guid schoolId,
        Guid conversationId,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        return await OfConversation(schoolId, conversationId)
            .Where(r => (r.Status == RunStatus.Queued || r.Status == RunStatus.Running) && r.DeadlineAt <= now)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(MaxRows)
            .ToArrayAsync(ct);
    }

    public void Add(AssistantRun run)
    {
        db.Runs.Add(run);
    }

    private IQueryable<AssistantRun> OfConversation(Guid schoolId, Guid conversationId)
    {
        return db.Runs.Where(r => r.SchoolId == schoolId && r.ConversationId == conversationId);
    }
}
