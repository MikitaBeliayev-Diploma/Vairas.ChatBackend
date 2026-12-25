namespace Vairas.ChatBackend.Business.Commands;

/// <summary>Exact human approval; it never requests dispatch.</summary>
public sealed record ApproveActionCommand(Guid OperationId, string ArgumentsFingerprint, bool Approved);
