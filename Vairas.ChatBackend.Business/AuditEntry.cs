using System.Text.Json;
using System.Text.Json.Serialization;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

/// <summary>
/// School audit metadata without conversation identifiers, text or arguments: who requested the write through which
/// channel, the fingerprint of the exact request, who confirmed it and when, and the outcome (US-020).
/// </summary>
public sealed record AuditEntry(
    Guid OperationId,
    string Tool,
    string Outcome,
    DateTimeOffset RecordedAt,
    Guid ActorUserId,
    string Channel,
    string? RequestDigest,
    DateTimeOffset RequestedAt,
    Guid? ConfirmedByUserId,
    DateTimeOffset? ConfirmedAt,
    string? ErrorCode
);
