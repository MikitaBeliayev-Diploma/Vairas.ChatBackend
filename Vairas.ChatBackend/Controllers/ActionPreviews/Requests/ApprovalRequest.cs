namespace Vairas.ChatBackend.Controllers.ActionPreviews.Requests;

/// <summary>Exact human approval; it never requests dispatch.</summary>
public sealed record ApprovalRequest(Guid OperationId, string ArgumentsFingerprint, bool Approved);
