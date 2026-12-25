namespace Vairas.ChatBackend.Business.Interfaces;

public interface IAssistantRunProcessor
{
    /// <summary>
    /// Answers a started run: calls the model, makes the tool calls it asks for and stores the answer. Whatever
    /// goes wrong, the run is closed with the reason before the failure is reported.
    /// </summary>
    Task<ChatReplyDto> ProcessAsync(AssistantRunWork work, ChatActor actor, CancellationToken ct);

    /// <summary>
    /// The stored answer of a run; called inside a transaction. A run that is not completed has none: the call fails
    /// with the reason the run is still open or was closed for.
    /// </summary>
    Task<ChatReplyDto> ReadReplyAsync(Guid schoolId, Guid conversationId, AssistantRun run, CancellationToken ct);
}
