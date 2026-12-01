namespace Vairas.ChatBackend.Business;

/// <summary>
/// Narrows the school audit (AC-052): entries requested before a moment (the next page), with one outcome, of one tool,
/// or the single attempt with a given operation.
/// </summary>
public sealed record AuditFilter(DateTimeOffset? Before = null, string? Outcome = null, string? Tool = null, Guid? OperationId = null);
