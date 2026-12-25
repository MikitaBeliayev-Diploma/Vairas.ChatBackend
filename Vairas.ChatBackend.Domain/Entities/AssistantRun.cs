namespace Vairas.ChatBackend.Domain.Entities;

/// <summary>The work of answering one message: the model calls and the tool calls between them.</summary>
public sealed class AssistantRun : ISchoolRow
{
    public Guid SchoolId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid Id { get; set; }
    public Guid TriggerMessageId { get; set; }
    public Guid? ResponseMessageId { get; set; }
    public int AttemptNo { get; set; } = 1;
    public Guid ModelDeploymentId { get; set; }
    public string PromptVersion { get; set; } = "chat-prompt/1";
    public string ExecutionProfile { get; set; } = "PreviewOnlyV1";

    /// <summary>After this moment the run is closed as interrupted, whatever it was doing.</summary>
    public DateTimeOffset DeadlineAt { get; set; }
    public RunStatus Status { get; set; }
    public long Revision { get; set; } = 1;
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>The answer is still being worked on, so the conversation accepts no other message.</summary>
    public bool IsActive => Status is RunStatus.Queued or RunStatus.Running or RunStatus.AwaitingConfirmation;

    public void Start(DateTimeOffset now)
    {
        Status = RunStatus.Running;
        StartedAt = NotBefore(now, CreatedAt);
        Revision++;
    }

    /// <summary>The token counts are stored only when the model reported them for every call of the run.</summary>
    public void Complete(Guid responseMessageId, long? inputTokens, long? outputTokens, DateTimeOffset now)
    {
        ResponseMessageId = responseMessageId;
        Status = RunStatus.Completed;
        FinishedAt = NotBefore(now, StartedAt ?? CreatedAt);
        Revision++;
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
    }

    public void Fail(string code, DateTimeOffset now)
    {
        Close(RunStatus.Failed, code, now);
    }

    public void Cancel(string code, DateTimeOffset now)
    {
        Close(RunStatus.Cancelled, code, now);
    }

    private void Close(RunStatus status, string code, DateTimeOffset now)
    {
        Status = status;
        ErrorCode = code;
        FinishedAt = NotBefore(now, StartedAt ?? CreatedAt);
        Revision++;
    }

    /// <summary>The clock may step back; a finish stamp never precedes the start stamp.</summary>
    private static DateTimeOffset NotBefore(DateTimeOffset now, DateTimeOffset floor)
    {
        return now < floor ? floor : now;
    }
}
