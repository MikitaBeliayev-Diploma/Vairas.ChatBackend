namespace Vairas.ChatBackend.Controllers.Validations.Requests;

/// <summary>Restricted workload query for an exact saved confirmation.</summary>
public sealed record ConfirmationQuery(
    Guid SchoolId,
    Guid SessionId,
    Guid PreviewId,
    Guid IdentityId,
    Guid OperationId,
    string ArgumentsFingerprint
);
