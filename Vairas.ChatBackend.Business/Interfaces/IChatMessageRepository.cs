namespace Vairas.ChatBackend.Business.Interfaces;

public interface IChatMessageRepository
{
    Task<ChatMessage?> FindAsync(Guid schoolId, Guid conversationId, Guid id, CancellationToken ct);

    /// <summary>The message an earlier request with the same idempotency key stored.</summary>
    Task<ChatMessage?> FindByClientRequestAsync(
        Guid schoolId,
        Guid conversationId,
        Guid clientRequestId,
        CancellationToken ct
    );

    /// <summary>The last message of the conversation; the next one gets the following sequence number.</summary>
    Task<ChatMessage?> FindLatestAsync(Guid schoolId, Guid conversationId, CancellationToken ct);

    /// <summary>Messages with a sequence number above <paramref name="afterSequenceNo"/>, oldest first.</summary>
    Task<IReadOnlyList<ChatMessage>> ListAfterAsync(
        Guid schoolId,
        Guid conversationId,
        long afterSequenceNo,
        int limit,
        CancellationToken ct
    );

    /// <summary>The latest messages the person wrote, newest first.</summary>
    Task<IReadOnlyList<ChatMessage>> ListLatestOfUserAsync(
        Guid schoolId,
        Guid conversationId,
        int limit,
        CancellationToken ct
    );

    void Add(ChatMessage message);
}
