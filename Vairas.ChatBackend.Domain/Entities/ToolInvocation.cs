namespace Vairas.ChatBackend.Domain.Entities;

/// <summary>
/// One tool call of the assistant. A read fetches facts for the answer. An action (<see cref="ToolEffect.Write"/>)
/// is only prepared here: a person sees it, confirms it and only then is it carried out by the service that owns
/// the data.
/// </summary>
public sealed class ToolInvocation : ISchoolRow
{
    /// <summary>When the recovery worker may ask the owner again whether the action was carried out.</summary>
    public DateTimeOffset? RecoveryAfter { get; set; }
    public Guid SchoolId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public int SequenceNo { get; set; }
    public string ToolName { get; set; } = "";
    public string ToolContractVersion { get; set; } = "chat-tools/1";
    public ToolEffect Effect { get; set; }

    /// <summary>The service that owns the data the tool reads or changes.</summary>
    public string TargetContext { get; set; } = "";
    public string CanonicalArguments { get; set; } = "{}";

    /// <summary>The document a person confirms, in canonical JSON; <see cref="ActionDigest"/> is its hash.</summary>
    public string? Preview { get; set; }
    public string? ExpectedSourceRevisions { get; set; }
    public string? ActionDigest { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public Guid OperationId { get; set; }
    public InvocationStatus Status { get; set; }
    public long Revision { get; set; } = 1;
    public string? ResultReference { get; set; }
    public string? ResultSummary { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Nothing changes the call any more.</summary>
    public bool IsFinished =>
        Status
            is InvocationStatus.Succeeded
                or InvocationStatus.Rejected
                or InvocationStatus.Failed
                or InvocationStatus.Expired
                or InvocationStatus.Cancelled;

    /// <summary>A prepared action a person can still confirm or have carried out.</summary>
    public bool AwaitsDecision => Status is InvocationStatus.AwaitingConfirmation or InvocationStatus.Confirmed;

    /// <summary>The call was sent to the owner and its outcome is not stored yet.</summary>
    public bool IsUnderway => Status is InvocationStatus.Executing or InvocationStatus.Unknown;

    public void Start(DateTimeOffset now)
    {
        Status = InvocationStatus.Executing;
        StartedAt = NotBefore(now, CreatedAt);
        Revision++;
    }

    public void Succeed(DateTimeOffset now)
    {
        Finish(InvocationStatus.Succeeded, ErrorCode, now);
    }

    public void Reject(string code, DateTimeOffset now)
    {
        Finish(InvocationStatus.Rejected, code, now);
    }

    public void Cancel(string code, DateTimeOffset now)
    {
        Finish(InvocationStatus.Cancelled, code, now);
    }

    /// <summary>The time a person had to confirm the action ran out.</summary>
    public void Expire(DateTimeOffset now)
    {
        Finish(InvocationStatus.Expired, ErrorCode, now);
    }

    public void Confirm()
    {
        Status = InvocationStatus.Confirmed;
        Revision++;
    }

    /// <summary>
    /// The answer the call belongs to failed or ran out of time. An action already sent to its owner may have been
    /// carried out, so it stays open as <see cref="InvocationStatus.Unknown"/> until the owner is asked.
    /// </summary>
    public void Interrupt(string code, DateTimeOffset now)
    {
        if (Status == InvocationStatus.Unknown)
        {
            return;
        }

        if (Effect == ToolEffect.Write && Status == InvocationStatus.Executing)
        {
            LoseTrack(code);
            return;
        }

        Finish(Effect == ToolEffect.Write ? InvocationStatus.Cancelled : InvocationStatus.Failed, code, now);
    }

    /// <summary>
    /// The conversation is closed. What was not sent yet is cancelled; a read that was under way failed; an action
    /// already sent stays open as <see cref="InvocationStatus.Unknown"/>.
    /// </summary>
    public void Abandon(string code, DateTimeOffset now)
    {
        if (Status == InvocationStatus.Unknown)
        {
            return;
        }

        if (Effect == ToolEffect.Write && Status == InvocationStatus.Executing)
        {
            LoseTrack(code);
            return;
        }

        Finish(Status == InvocationStatus.Executing ? InvocationStatus.Failed : InvocationStatus.Cancelled, code, now);
    }

    /// <summary>
    /// Stores what the owner answered. An outcome that is still unknown leaves the action open for the recovery
    /// worker.
    /// </summary>
    public void RecordOutcome(
        InvocationStatus status,
        string? code,
        string? resultReference,
        string resultSummary,
        DateTimeOffset now
    )
    {
        Status = status;
        ErrorCode = code;
        ResultReference = resultReference;
        ResultSummary = resultSummary;
        FinishedAt = status == InvocationStatus.Unknown ? null : NotBefore(now, StartedAt ?? CreatedAt);
        Revision++;
    }

    public void PostponeRecovery(DateTimeOffset until)
    {
        RecoveryAfter = until;
        Revision++;
    }

    private void Finish(InvocationStatus status, string? code, DateTimeOffset now)
    {
        Status = status;
        ErrorCode = code;
        FinishedAt = NotBefore(now, StartedAt ?? CreatedAt);
        Revision++;
    }

    private void LoseTrack(string code)
    {
        Status = InvocationStatus.Unknown;
        ErrorCode = code;
        FinishedAt = null;
        Revision++;
    }

    /// <summary>
    /// A wall clock can step back by a fraction of a second (time synchronisation of a virtual machine). A start or
    /// finish stamp earlier than the stamp before it would break the stored time order and fail the whole request.
    /// </summary>
    private static DateTimeOffset NotBefore(DateTimeOffset now, DateTimeOffset floor)
    {
        return now < floor ? floor : now;
    }
}
