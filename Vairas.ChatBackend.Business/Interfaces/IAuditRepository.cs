namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>
/// Reads that cross the conversations of several people. Row-level security hides those rows from the service, so
/// each read is a database function that returns only what its caller may know. None of them needs a transaction.
/// </summary>
public interface IAuditRepository
{
    /// <summary>One page of the audit of a school: who asked for which action, who confirmed it and how it ended.</summary>
    Task<IReadOnlyList<AuditEntryDto>> ListAsync(Guid schoolId, int limit, AuditFilter? filter, CancellationToken ct);

    /// <summary>Whether a person confirmed exactly the action the query describes.</summary>
    Task<ConfirmationEvidenceDto> FindConfirmationAsync(ConfirmationClaim query, CancellationToken ct);

    /// <summary>
    /// Actions sent to their owner whose outcome is not stored: those of unknown outcome and those started before
    /// <paramref name="startedBefore"/>.
    /// </summary>
    Task<IReadOnlyList<ExecutionLocation>> ListPendingExecutionsAsync(
        DateTimeOffset startedBefore,
        int limit,
        CancellationToken ct
    );
}
