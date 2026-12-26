namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>Carrying out a lesson booking or move a person confirmed in a conversation.</summary>
public interface ILessonExecutionService
{
    /// <summary>How the action ended, or its state while the outcome is not known.</summary>
    Task<LessonActionReceipt> GetAsync(Guid schoolId, Guid previewId, ChatActor actor, CancellationToken ct);

    /// <summary>
    /// Confirms the action, if that was not done yet, and has the owner carry it out once. A repeat returns the
    /// stored outcome.
    /// </summary>
    Task<LessonActionReceipt> ExecuteAsync(
        Guid schoolId,
        Guid previewId,
        ApproveActionCommand command,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>
    /// Answers the owner, who asks before carrying a command out whether a person confirmed exactly this command in
    /// a conversation that is still entitled to it.
    /// </summary>
    Task<LessonAuthorization> AuthorizeAsync(LessonAuthorizationQuery query, CancellationToken ct);

    /// <summary>Asks the owner about actions that were sent but have no stored outcome; run by the recovery worker.</summary>
    Task ReconcileAsync(CancellationToken ct);
}
