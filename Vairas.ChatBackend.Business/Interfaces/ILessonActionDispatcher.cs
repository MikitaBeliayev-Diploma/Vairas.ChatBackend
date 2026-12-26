namespace Vairas.ChatBackend.Business.Interfaces;

public interface ILessonActionDispatcher
{
    Task<LessonActionReceipt> ExecuteAsync(LessonAction action, ChatActor actor, CancellationToken ct);
    Task<LessonActionReceipt> ResolveAsync(LessonAction action, CancellationToken ct);
}
