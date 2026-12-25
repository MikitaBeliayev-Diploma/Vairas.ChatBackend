namespace Vairas.ChatBackend.Business.Services;

public sealed class ReadToolRunner(
    IUnitOfWork unitOfWork,
    IToolInvocationRepository invocations,
    IAssistantRunGuard runGuard,
    IChatOwners owners,
    TimeProvider clock
) : IReadToolRunner
{
    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<JsonElement> RunAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        ChatActor actor,
        CancellationToken ct
    )
    {
        var invocationId = await StartAsync(scope, sequence, toolName, arguments, actor, ct);
        JsonElement result;
        try
        {
            result = await owners.ReadToolAsync(toolName, arguments, scope.SchoolId, actor, ct);
        }
        catch (VairasBaseException refused) when (Refusals.IsExplainable(refused))
        {
            await RejectAsync(scope, invocationId, refused.Reason.Code, actor, ct);
            throw;
        }

        if (Encoding.UTF8.GetByteCount(result.GetRawText()) > ChatLimits.AnswerBytes)
        {
            throw new ServiceUnavailableException(FailureReasons.ToolResultTooLarge);
        }

        await FinishAsync(scope, invocationId, actor, ct);
        return result;
    }

    /// <summary>The call is stored as under way before the owner is asked, so an interrupted read leaves a trace.</summary>
    private async Task<Guid> StartAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        ChatActor actor,
        CancellationToken ct
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        runGuard.EnsureModelEnabled();
        await runGuard.LoadRunningAsync(scope, ct);
        var invocation = new ToolInvocation
        {
            Id = Guid.NewGuid(),
            SchoolId = scope.SchoolId,
            ConversationId = scope.ConversationId,
            RunId = scope.RunId,
            SequenceNo = sequence,
            ToolName = toolName,
            TargetContext = ToolCatalog.TargetContext(toolName),
            CanonicalArguments = CanonicalJson.Serialize(arguments),
            OperationId = Guid.NewGuid(),
            Status = InvocationStatus.Prepared,
            CreatedAt = Now,
        };
        invocations.Add(invocation);
        await transaction.SaveAsync(ct);
        invocation.Start(Now);
        await transaction.CommitAsync(ct);
        return invocation.Id;
    }

    private async Task RejectAsync(
        RunScope scope,
        Guid invocationId,
        string code,
        ChatActor actor,
        CancellationToken ct
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        var invocation = await invocations.FindAsync(scope.SchoolId, invocationId, ct);
        if (invocation is not { Status: InvocationStatus.Executing })
        {
            return;
        }

        invocation.Reject(code, Now);
        await transaction.CommitAsync(ct);
    }

    private async Task FinishAsync(RunScope scope, Guid invocationId, ChatActor actor, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        runGuard.EnsureModelEnabled();
        await runGuard.LoadRunningAsync(scope, ct);
        var invocation = await invocations.FindAsync(scope.SchoolId, invocationId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        // The run was closed while the owner was answering; the facts are not used.
        if (invocation.Status != InvocationStatus.Executing)
        {
            throw new ConflictException(FailureReasons.RunClosed);
        }

        invocation.Succeed(Now);
        await transaction.CommitAsync(ct);
    }
}
