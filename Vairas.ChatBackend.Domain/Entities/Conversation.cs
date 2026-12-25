namespace Vairas.ChatBackend.Domain.Entities;

/// <summary>
/// A conversation of one person with the assistant in one school. It remembers the access the person had when it
/// was opened (<see cref="AccessStamp"/>); when that access changes, the conversation is closed.
/// </summary>
public sealed class Conversation : ISchoolRow
{
    /// <summary>Whether prepared actions can be carried out from this conversation or only shown.</summary>
    public string ExecutionProfile { get; set; } = "PreviewOnlyV1";
    public Guid SchoolId { get; set; }
    public Guid Id { get; set; }
    public Guid OwnerUserId { get; set; }

    /// <summary>The idempotency key of the request that opened the conversation.</summary>
    public Guid CreationRequestId { get; set; }
    public string AccessStamp { get; set; } = "";
    public string? Title { get; set; }
    public ConversationStatus Status { get; set; }
    public long Revision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }

    /// <summary>The idempotency key of the request that archived the conversation, kept to answer its repeat.</summary>
    public Guid? ArchiveRequestId { get; set; }
    public long? ArchiveExpectedRevision { get; set; }

    public bool IsOpen => Status == ConversationStatus.Open;

    public void Archive(DateTimeOffset now)
    {
        Status = ConversationStatus.Archived;
        ArchivedAt = now < CreatedAt ? CreatedAt : now;
        Revision++;
    }

    public void RememberArchiveRequest(Guid requestId, long expectedRevision)
    {
        ArchiveRequestId = requestId;
        ArchiveExpectedRevision = expectedRevision;
    }

    public bool WasArchivedBy(Guid requestId, long expectedRevision)
    {
        return ArchiveRequestId == requestId && ArchiveExpectedRevision == expectedRevision;
    }
}
