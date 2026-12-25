namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>
/// The actions the assistant prepared for a person to confirm, and the attempts the owner refused. Each is one
/// tool call with the effect <see cref="ToolEffect.Write"/>.
/// </summary>
public interface IPreparedActionRegistry
{
    /// <summary>
    /// Stores the action the owner agreed to prepare. An earlier action of the conversation that still waits for a
    /// decision is cancelled: only the latest one can be confirmed.
    /// </summary>
    Task<PreviewResponse> SaveAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        OwnerPreview owner,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>
    /// Stores an attempt that was refused before anything could be shown. It is finished at once, with the refusal
    /// code, so the audit of the school names it.
    /// </summary>
    Task SaveRefusedAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        string code,
        ChatActor actor,
        CancellationToken ct
    );

    /// <summary>
    /// The prepared action of a conversation of the caller. An action nobody confirmed in time is closed as expired
    /// on the way; a refused attempt is reported as not found.
    /// </summary>
    Task<ToolInvocation> LoadAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid previewId,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    );

    /// <summary>
    /// Asks the owner to prepare the action again and compares the answer with what the person was shown. When the
    /// owner refuses now or the answer differs, the stored action ends as rejected with that reason and the call fails.
    /// </summary>
    Task EnsureUnchangedAsync(Guid schoolId, ToolInvocation snapshot, ChatActor actor, CancellationToken ct);
}
