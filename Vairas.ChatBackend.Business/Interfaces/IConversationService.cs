namespace Vairas.ChatBackend.Business.Interfaces;

public interface IConversationService
{
    /// <summary>Opens a conversation. A repeat of the request with the same idempotency key returns the same one.</summary>
    Task<SessionResponse> CreateAsync(
        CreateSessionRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>The conversations of the caller in the school, newest first, one page at a time.</summary>
    Task<IReadOnlyList<SessionResponse>> ListAsync(
        Guid schoolId,
        DateTimeOffset? before,
        int limit,
        ChatActor actor,
        CancellationToken ct,
        Guid? beforeId = null
    );

    Task<SessionResponse> GetAsync(Guid schoolId, Guid conversationId, ChatActor actor, CancellationToken ct);

    /// <summary>The messages of the conversation after the given sequence number, oldest first.</summary>
    Task<IReadOnlyList<MessageResponse>> HistoryAsync(
        Guid schoolId,
        Guid conversationId,
        long after,
        int limit,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>Closes the conversation for good. Whatever was open in it is cancelled.</summary>
    Task<SessionResponse> ArchiveAsync(
        Guid schoolId,
        Guid conversationId,
        ArchiveRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );
}
