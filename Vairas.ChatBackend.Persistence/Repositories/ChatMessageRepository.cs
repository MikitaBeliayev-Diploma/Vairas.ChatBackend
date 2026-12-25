namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class ChatMessageRepository(ChatDbContext db) : IChatMessageRepository
{
    public Task<ChatMessage?> FindAsync(Guid schoolId, Guid conversationId, Guid id, CancellationToken ct)
    {
        return OfConversation(schoolId, conversationId).SingleOrDefaultAsync(m => m.Id == id, ct);
    }

    public Task<ChatMessage?> FindByClientRequestAsync(
        Guid schoolId,
        Guid conversationId,
        Guid clientRequestId,
        CancellationToken ct
    )
    {
        return OfConversation(schoolId, conversationId)
            .SingleOrDefaultAsync(m => m.ClientRequestId == clientRequestId, ct);
    }

    public Task<ChatMessage?> FindLatestAsync(Guid schoolId, Guid conversationId, CancellationToken ct)
    {
        return OfConversation(schoolId, conversationId).OrderByDescending(m => m.SequenceNo).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> ListAfterAsync(
        Guid schoolId,
        Guid conversationId,
        long afterSequenceNo,
        int limit,
        CancellationToken ct
    )
    {
        return await OfConversation(schoolId, conversationId)
            .Where(m => m.SequenceNo > afterSequenceNo)
            .OrderBy(m => m.SequenceNo)
            .Take(limit)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<ChatMessage>> ListLatestOfUserAsync(
        Guid schoolId,
        Guid conversationId,
        int limit,
        CancellationToken ct
    )
    {
        return await OfConversation(schoolId, conversationId)
            .Where(m => m.Role == MessageRole.User)
            .OrderByDescending(m => m.SequenceNo)
            .Take(limit)
            .ToArrayAsync(ct);
    }

    public void Add(ChatMessage message)
    {
        db.Messages.Add(message);
    }

    private IQueryable<ChatMessage> OfConversation(Guid schoolId, Guid conversationId)
    {
        return db.Messages.Where(m => m.SchoolId == schoolId && m.ConversationId == conversationId);
    }
}
