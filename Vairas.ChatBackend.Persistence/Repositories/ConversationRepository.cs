namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class ConversationRepository(ChatDbContext db) : IConversationRepository
{
    public Task<Conversation?> FindAsync(Guid schoolId, Guid id, CancellationToken ct)
    {
        return db.Conversations.SingleOrDefaultAsync(c => c.SchoolId == schoolId && c.Id == id, ct);
    }

    public Task<Conversation?> FindOwnedAsync(Guid schoolId, Guid id, Guid ownerUserId, CancellationToken ct)
    {
        return db.Conversations.SingleOrDefaultAsync(
            c => c.SchoolId == schoolId && c.Id == id && c.OwnerUserId == ownerUserId,
            ct
        );
    }

    public Task<Conversation?> FindByCreationRequestAsync(
        Guid schoolId,
        Guid ownerUserId,
        Guid requestId,
        CancellationToken ct
    )
    {
        return db.Conversations.SingleOrDefaultAsync(
            c => c.SchoolId == schoolId && c.OwnerUserId == ownerUserId && c.CreationRequestId == requestId,
            ct
        );
    }

    public Task<Conversation?> FindByArchiveRequestAsync(
        Guid schoolId,
        Guid ownerUserId,
        Guid requestId,
        CancellationToken ct
    )
    {
        return db.Conversations.SingleOrDefaultAsync(
            c => c.SchoolId == schoolId && c.OwnerUserId == ownerUserId && c.ArchiveRequestId == requestId,
            ct
        );
    }

    public async Task<IReadOnlyList<Conversation>> ListOwnedAsync(
        Guid schoolId,
        Guid ownerUserId,
        string accessStamp,
        DateTimeOffset? before,
        Guid? beforeId,
        int limit,
        CancellationToken ct
    )
    {
        return await db
            .Conversations.Where(c =>
                c.SchoolId == schoolId && c.OwnerUserId == ownerUserId && c.AccessStamp == accessStamp
            )
            .Where(c =>
                before == null || c.CreatedAt < before || c.CreatedAt == before && c.Id.CompareTo(beforeId!.Value) < 0
            )
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(limit)
            .ToArrayAsync(ct);
    }

    public void Add(Conversation conversation)
    {
        db.Conversations.Add(conversation);
    }
}
