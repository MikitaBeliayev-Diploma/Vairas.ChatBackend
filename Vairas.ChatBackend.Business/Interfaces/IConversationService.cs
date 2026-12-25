namespace Vairas.ChatBackend.Business.Interfaces;

public interface IConversationService
{
    /// <summary>Opens a conversation. A repeat of the request with the same idempotency key returns the same one.</summary>
    Task<SessionDto> CreateAsync(CreateSessionCommand command, Guid operation, ChatActor actor, CancellationToken ct);

    /// <summary>The conversations of the caller in the school, newest first, one page at a time.</summary>
    Task<IReadOnlyList<SessionDto>> ListAsync(
        Guid schoolId,
        DateTimeOffset? before,
        int limit,
        ChatActor actor,
        CancellationToken ct,
        Guid? beforeId = null
    );

    Task<SessionDto> GetAsync(Guid schoolId, Guid conversationId, ChatActor actor, CancellationToken ct);

    /// <summary>The messages of the conversation after the given sequence number, oldest first.</summary>
    Task<IReadOnlyList<MessageDto>> HistoryAsync(
        Guid schoolId,
        Guid conversationId,
        long after,
        int limit,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>Closes the conversation for good. Whatever was open in it is cancelled.</summary>
    Task<SessionDto> ArchiveAsync(
        Guid schoolId,
        Guid conversationId,
        ArchiveSessionCommand command,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );
}
