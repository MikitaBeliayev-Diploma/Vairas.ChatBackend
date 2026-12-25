namespace Vairas.ChatBackend.Mappings;

public static class ConfirmationMappings
{
    public static ConfirmationClaim ToClaim(this ConfirmationQuery request)
    {
        return new(
            request.SchoolId,
            request.SessionId,
            request.PreviewId,
            request.IdentityId,
            request.OperationId,
            request.ArgumentsFingerprint
        );
    }

    public static ConfirmationEvidence ToResponse(this ConfirmationEvidenceDto evidence)
    {
        return new(evidence.Confirmed, evidence.ExecutionAllowed, evidence.ConfirmedAt, evidence.ExpiresAt);
    }
}
