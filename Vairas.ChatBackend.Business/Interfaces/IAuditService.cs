namespace Vairas.ChatBackend.Business.Interfaces;

public interface IAuditService
{
    /// <summary>
    /// One page of the actions asked for through the assistant in a school, for a person entitled to audit it. It
    /// shows who asked, who confirmed and how it ended; never the conversation, its text or the arguments.
    /// </summary>
    Task<IReadOnlyList<AuditEntryDto>> ListAsync(
        Guid schoolId,
        int limit,
        ChatActor actor,
        CancellationToken ct,
        AuditFilter? filter = null
    );

    /// <summary>Tells another service whether a person confirmed exactly the action it describes.</summary>
    Task<ConfirmationEvidenceDto> FindConfirmationAsync(ConfirmationClaim query, CancellationToken ct);
}
