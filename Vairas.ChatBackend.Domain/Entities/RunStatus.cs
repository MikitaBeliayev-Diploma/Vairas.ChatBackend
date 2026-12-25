namespace Vairas.ChatBackend.Domain.Entities;

public enum RunStatus
{
    Queued,
    Running,
    AwaitingConfirmation,
    Completed,
    Failed,
    Cancelled,
}
