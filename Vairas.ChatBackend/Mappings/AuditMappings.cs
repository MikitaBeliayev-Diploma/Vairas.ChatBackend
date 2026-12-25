namespace Vairas.ChatBackend.Mappings;

public static class AuditMappings
{
    public static AuditEntry ToResponse(this AuditEntryDto entry)
    {
        return new(
            entry.OperationId,
            entry.Tool,
            entry.Outcome,
            entry.RecordedAt,
            entry.ActorUserId,
            entry.Channel,
            entry.RequestDigest,
            entry.RequestedAt,
            entry.ConfirmedByUserId,
            entry.ConfirmedAt,
            entry.ErrorCode
        );
    }
}
