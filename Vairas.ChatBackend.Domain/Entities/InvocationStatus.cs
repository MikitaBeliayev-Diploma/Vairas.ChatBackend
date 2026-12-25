namespace Vairas.ChatBackend.Domain.Entities;

public enum InvocationStatus
{
    Prepared,
    AwaitingConfirmation,
    Confirmed,
    Executing,
    Succeeded,
    Rejected,
    Failed,
    Unknown,
    Expired,
    Cancelled,
}
