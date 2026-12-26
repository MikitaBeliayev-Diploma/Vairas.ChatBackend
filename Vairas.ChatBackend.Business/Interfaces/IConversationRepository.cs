namespace Vairas.ChatBackend.Business.Interfaces;

public interface IConversationRepository
{
    Task<Conversation?> FindAsync(Guid schoolId, Guid id, CancellationToken ct);

    Task<Conversation?> FindOwnedAsync(Guid schoolId, Guid id, Guid ownerUserId, CancellationToken ct);

    /// <summary>The conversation an earlier request with the same idempotency key opened.</summary>
    Task<Conversation?> FindByCreationRequestAsync(
        Guid schoolId,
        Guid ownerUserId,
        Guid requestId,
        CancellationToken ct
    );

    /// <summary>
    /// Whether the person has already opened a conversation with this idempotency key, in any school. A key belongs
    /// to one request of a person, and the conversations of the other schools cannot be read from here. Two requests
    /// with the same key wait for each other until the first one ends.
    /// </summary>
    Task<bool> IsCreationRequestUsedAsync(Guid ownerUserId, Guid requestId, CancellationToken ct);

    /// <summary>
    /// Whether the person has already archived a conversation with this idempotency key, in any school. Two requests
    /// with the same key wait for each other until the first one ends.
    /// </summary>
    Task<bool> IsArchiveRequestUsedAsync(Guid ownerUserId, Guid requestId, CancellationToken ct);

    /// <summary>
    /// The conversations of a person opened with the given access, newest first. <paramref name="before"/> and
    /// <paramref name="beforeId"/> name the last conversation of the previous page; conversations created at the same
    /// instant are told apart by their ID.
    /// </summary>
    Task<IReadOnlyList<Conversation>> ListOwnedAsync(
        Guid schoolId,
        Guid ownerUserId,
        string accessStamp,
        DateTimeOffset? before,
        Guid? beforeId,
        int limit,
        CancellationToken ct
    );

    void Add(Conversation conversation);
}
