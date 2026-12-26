namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>What happens to a conversation apart from the messages: who may open it, how it is closed and tidied up.</summary>
public interface IConversationLifecycle
{
    /// <summary>
    /// The conversation of the caller. When the access to the school is gone or is no longer the one the conversation
    /// was opened with, the conversation is closed for good and reported as not found.
    /// </summary>
    Task<Conversation> LoadAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid id,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    );

    /// <summary>Archives the conversation and ends whatever was still open in it, with the given reason code.</summary>
    Task CloseAsync(
        IUnitOfWorkTransaction transaction,
        Conversation conversation,
        string reasonCode,
        CancellationToken ct
    );

    /// <summary>Closes the runs whose deadline has passed and the prepared actions nobody confirmed in time.</summary>
    Task RecoverExpiredAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid conversationId,
        CancellationToken ct
    );
}
