namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>Recorded intent, with execution explicitly disabled in v1.</summary>
public sealed record ApprovalDto(
    Guid ConfirmationId,
    Guid PreviewId,
    Guid OperationId,
    DateTimeOffset ConfirmedAt,
    DateTimeOffset ExpiresAt,
    bool ExecutionAllowed = false
);
