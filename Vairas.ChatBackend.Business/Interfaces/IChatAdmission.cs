namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>Asks the owners of sessions and of school access whether the caller may use the assistant right now.</summary>
public interface IChatAdmission
{
    /// <summary>
    /// Checks the session and reads the access to the school. Whether that access allows anything is for the caller
    /// to decide: a person who lost access must still get the same answer as for a conversation that does not exist.
    /// </summary>
    Task<Admission> AdmitAsync(Guid schoolId, ChatActor actor, CancellationToken ct);

    /// <summary>Fails when the check is older than the owners allow; called right before something is disclosed or saved.</summary>
    void EnsureFresh(ChatActor actor, SchoolAccess access);
}
