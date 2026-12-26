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

    /// <summary>
    /// The two lookups below are database functions, because they cross the rows row-level security shows in one
    /// school. A function has no equivalent in EF Core, so the statements are raw SQL; every value is a parameter.
    /// </summary>
    public Task<bool> IsCreationRequestUsedAsync(Guid ownerUserId, Guid requestId, CancellationToken ct)
    {
        return db
            .Database.SqlQuery<bool>($"SELECT chat_creation_key_used({ownerUserId}, {requestId}) AS \"Value\"")
            .SingleAsync(ct);
    }

    public Task<bool> IsArchiveRequestUsedAsync(Guid ownerUserId, Guid requestId, CancellationToken ct)
    {
        return db
            .Database.SqlQuery<bool>($"SELECT chat_archive_key_used({ownerUserId}, {requestId}) AS \"Value\"")
            .SingleAsync(ct);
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
