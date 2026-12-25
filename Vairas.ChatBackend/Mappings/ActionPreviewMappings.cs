namespace Vairas.ChatBackend.Mappings;

public static class ActionPreviewMappings
{
    public static ApproveActionCommand ToCommand(this ApprovalRequest request)
    {
        return new(request.OperationId, request.ArgumentsFingerprint, request.Approved);
    }

    public static PreviewResponse ToResponse(this PreviewDto preview)
    {
        return new(
            preview.PreviewId,
            preview.OperationId,
            preview.Kind,
            preview.Arguments,
            preview.Display,
            preview.SourceRevisions,
            preview.ArgumentsFingerprint,
            preview.ExpiresAt,
            preview.Status,
            preview.ExecutionAllowed
        );
    }

    public static ApprovalResponse ToResponse(this ApprovalDto approval)
    {
        return new(
            approval.ConfirmationId,
            approval.PreviewId,
            approval.OperationId,
            approval.ConfirmedAt,
            approval.ExpiresAt,
            approval.ExecutionAllowed
        );
    }
}
