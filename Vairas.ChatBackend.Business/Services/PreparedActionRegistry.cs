namespace Vairas.ChatBackend.Business.Services;

public sealed class PreparedActionRegistry(
    IUnitOfWork unitOfWork,
    IToolInvocationRepository invocations,
    IChatAdmission admission,
    IConversationLifecycle lifecycle,
    IAssistantRunGuard runGuard,
    IChatOwners owners,
    IChatSettings settings,
    TimeProvider clock
) : IPreparedActionRegistry
{
    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<PreviewResponse> SaveAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        OwnerPreview owner,
        ChatActor actor,
        CancellationToken ct
    )
    {
        var expectedKind = toolName == ToolNames.PreviewLessonBooking ? ActionKinds.Booking : ActionKinds.Rescheduling;
        if (owner.PreviewVersion != ToolContracts.OwnerPreview || owner.Kind != expectedKind)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
        }

        // Fails before anything is stored when the answer of the owner cannot be written in canonical form.
        _ = CanonicalJson.Serialize(Wire.Element(owner));
        (actor, var access) = await admission.AdmitAsync(scope.SchoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        var conversation = await lifecycle.LoadAsync(
            transaction,
            scope.SchoolId,
            scope.ConversationId,
            actor,
            access,
            ct
        );
        runGuard.EnsureModelEnabled();
        await runGuard.LoadRunningAsync(scope, ct);
        if (await invocations.FindActionUnderwayAsync(scope.SchoolId, scope.ConversationId, null, ct) is not null)
        {
            throw new ConflictException(FailureReasons.ExecutionInProgress);
        }

        var awaiting = await invocations.ListActionsAwaitingDecisionAsync(scope.SchoolId, scope.ConversationId, ct);
        foreach (var earlier in awaiting)
        {
            earlier.Cancel(FailureReasons.PreviewSuperseded.Code, Now);
        }

        await transaction.SaveAsync(ct);
        var invocation = new ToolInvocation
        {
            Id = Guid.NewGuid(),
            SchoolId = scope.SchoolId,
            ConversationId = scope.ConversationId,
            RunId = scope.RunId,
            SequenceNo = sequence,
            ToolName = toolName,
            Effect = ToolEffect.Write,
            TargetContext = TargetContexts.Scheduling,
            CanonicalArguments = CanonicalJson.Serialize(arguments),
            ExpectedSourceRevisions = CanonicalJson.Serialize(owner.SourceRevisions),
            ExpiresAt = Now.AddSeconds(settings.Current.PreviewSeconds),
            OperationId = Guid.NewGuid(),
            Status = InvocationStatus.AwaitingConfirmation,
        };
        var document = PreviewDocuments.Prepared(invocation, conversation, owner, actor);
        invocation.Preview = CanonicalJson.Serialize(document);
        invocation.ActionDigest = CanonicalJson.Hash(document);
        invocation.CreatedAt = Now;
        invocations.Add(invocation);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return PreviewDocuments.ToResponse(invocation);
    }

    public async Task SaveRefusedAsync(
        RunScope scope,
        int sequence,
        string toolName,
        JsonElement arguments,
        string code,
        ChatActor actor,
        CancellationToken ct
    )
    {
        (actor, var access) = await admission.AdmitAsync(scope.SchoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(transaction, scope.SchoolId, scope.ConversationId, actor, access, ct);
        await runGuard.LoadRunningAsync(scope, ct);
        var created = Now;
        var finished = Now;
        var invocation = new ToolInvocation
        {
            Id = Guid.NewGuid(),
            SchoolId = scope.SchoolId,
            ConversationId = scope.ConversationId,
            RunId = scope.RunId,
            SequenceNo = sequence,
            ToolName = toolName,
            Effect = ToolEffect.Write,
            TargetContext = TargetContexts.Scheduling,
            CanonicalArguments = CanonicalJson.Serialize(arguments),
            ExpectedSourceRevisions = CanonicalJson.Serialize(Wire.Element(new { })),
            ExpiresAt = created.AddSeconds(settings.Current.PreviewSeconds),
            OperationId = Guid.NewGuid(),
            Status = InvocationStatus.Rejected,
            ErrorCode = code,
            CreatedAt = created,
            // The clock may step back between the two readings; the finish never precedes the creation.
            FinishedAt = finished < created ? created : finished,
        };
        var document = PreviewDocuments.Refused(invocation, arguments, code, actor);
        invocation.Preview = CanonicalJson.Serialize(document);
        invocation.ActionDigest = CanonicalJson.Hash(document);
        invocations.Add(invocation);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
    }

    public async Task<ToolInvocation> LoadAsync(
        IUnitOfWorkTransaction transaction,
        Guid schoolId,
        Guid previewId,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    )
    {
        var invocation = await invocations.FindActionAsync(schoolId, previewId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        await lifecycle.LoadAsync(transaction, schoolId, invocation.ConversationId, actor, access, ct);
        if (PreviewDocuments.IsRefused(invocation))
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        if (invocation.ExpiresAt <= Now && invocation.AwaitsDecision)
        {
            invocation.Expire(Now);
        }

        return invocation;
    }

    public async Task EnsureUnchangedAsync(
        Guid schoolId,
        ToolInvocation snapshot,
        ChatActor actor,
        CancellationToken ct
    )
    {
        OwnerPreview current;
        try
        {
            current = await owners.PreviewAsync(
                snapshot.ToolName,
                Wire.Read<JsonElement>(snapshot.CanonicalArguments),
                schoolId,
                actor,
                ct
            );
        }
        catch (VairasBaseException refused) when (Refusals.IsExplainable(refused))
        {
            await RefuseAsync(schoolId, snapshot.Id, refused.Reason.Code, actor, ct);
            throw;
        }

        if (!PreviewDocuments.Matches(snapshot, current))
        {
            await RefuseAsync(schoolId, snapshot.Id, FailureReasons.PreviewStale.Code, actor, ct);
            throw new ConflictException(FailureReasons.PreviewStale);
        }
    }

    /// <summary>
    /// Ends a prepared action as rejected, so the audit names the reason instead of showing a silent expiry. An
    /// action that is no longer waiting for a decision is left as it is.
    /// </summary>
    private async Task RefuseAsync(Guid schoolId, Guid previewId, string code, ChatActor actor, CancellationToken ct)
    {
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var invocation = await LoadAsync(transaction, schoolId, previewId, actor, access, ct);
        if (!invocation.AwaitsDecision)
        {
            return;
        }

        invocation.Reject(code, Now);
        await transaction.CommitAsync(ct);
    }
}
