namespace Vairas.ChatBackend.Business.Models;

/// <summary>
/// Narrows the school audit (AC-052): entries requested before a moment (the next page), with one outcome, of one tool,
/// or the single attempt with a given operation.
/// </summary>
/// <param name="BeforeOperationId">With <paramref name="Before"/>: the operation of the last entry shown, so that entries requested at the same instant are not skipped.</param>
public sealed record AuditFilter(
    DateTimeOffset? Before = null,
    string? Outcome = null,
    string? Tool = null,
    Guid? OperationId = null,
    Guid? BeforeOperationId = null
);
