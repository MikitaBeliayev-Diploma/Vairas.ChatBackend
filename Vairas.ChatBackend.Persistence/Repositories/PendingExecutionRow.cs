namespace Vairas.ChatBackend.Persistence.Repositories;

/// <summary>One row of the database function <c>chat_pending_executions</c>.</summary>
internal sealed class PendingExecutionRow
{
    public Guid SchoolId { get; set; }
    public Guid UserId { get; set; }
    public Guid PreviewId { get; set; }
}
