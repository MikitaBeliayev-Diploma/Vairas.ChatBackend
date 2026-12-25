namespace Vairas.ChatBackend.Persistence.Repositories;

/// <summary>One row of the database function <c>chat_audit_page</c>.</summary>
internal sealed class AuditEntryRow
{
    public Guid OperationId { get; set; }
    public string Tool { get; set; } = "";
    public string Outcome { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
    public Guid ActorUserId { get; set; }
    public string Channel { get; set; } = "";
    public string? RequestDigest { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? ConfirmedByUserId { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string? ErrorCode { get; set; }
}
