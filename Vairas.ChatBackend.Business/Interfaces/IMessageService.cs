namespace Vairas.ChatBackend.Business.Interfaces;

public interface IMessageService
{
    /// <summary>
    /// Stores the message and answers it. A repeat of the request with the same idempotency key returns the stored
    /// answer and never asks the model again, also when the first attempt failed.
    /// </summary>
    Task<ChatReply> SendAsync(
        Guid schoolId,
        Guid conversationId,
        SendMessageRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>The state of the run that answers a message.</summary>
    Task<RunResponse> GetRunAsync(
        Guid schoolId,
        Guid conversationId,
        Guid runId,
        ChatActor actor,
        CancellationToken ct
    );
}
