namespace Vairas.ChatBackend.Business.Services;

public sealed class LessonExecutionService(
    IUnitOfWork unitOfWork,
    IConversationRepository conversations,
    IToolInvocationRepository invocations,
    IActionConfirmationRepository confirmations,
    IAuditRepository audit,
    IChatAdmission admission,
    IConversationLifecycle lifecycle,
    IPreparedActionRegistry preparedActions,
    IChatSettings settings,
    TimeProvider clock,
    ILessonActionDispatcher? dispatcher = null
) : ILessonExecutionService
{
    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<LessonActionReceipt> GetAsync(
        Guid schoolId,
        Guid previewId,
        ChatActor actor,
        CancellationToken ct
    )
    {
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var invocation = await preparedActions.LoadAsync(transaction, schoolId, previewId, actor, access, ct);
        // An action of a conversation that only shows previews has no execution to report.
        _ = PreviewDocuments.FrozenAction(invocation);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return PreviewDocuments.ToReceipt(invocation);
    }

    public async Task<LessonActionReceipt> ExecuteAsync(
        Guid schoolId,
        Guid previewId,
        ApproveActionCommand command,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        if (!command.Approved || command.OperationId != operation || operation == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ExactApprovalRequired);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        ToolInvocation snapshot;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct))
        {
            snapshot = await preparedActions.LoadAsync(transaction, schoolId, previewId, actor, access, ct);
            var bound = PreviewDocuments.FrozenAction(snapshot).Binding;
            // Only the person, in the browser session, the action was prepared for may have it carried out.
            if (
                bound.IdentityId != actor.IdentityId
                || bound.SessionId != actor.SessionId
                || bound.UserId != actor.UserId
                || snapshot.OperationId != operation
                || snapshot.ActionDigest != command.ArgumentsFingerprint
            )
            {
                throw new ConflictException(FailureReasons.ConfirmationMismatch);
            }

            await transaction.CommitAsync(ct);
            EnsureExecutable(snapshot);
            if (!snapshot.AwaitsDecision)
            {
                return PreviewDocuments.ToReceipt(snapshot);
            }
        }

        if (!settings.Current.ConfirmedLessonActionsEnabled || dispatcher is null)
        {
            throw new ServiceUnavailableException(FailureReasons.LessonActionsDisabled);
        }

        await preparedActions.EnsureUnchangedAsync(schoolId, snapshot, actor, ct);
        (actor, access) = await admission.AdmitAsync(schoolId, actor, ct);
        var (action, settled) = await StartAsync(schoolId, snapshot, command, actor, access, ct);
        if (action is null)
        {
            return settled!;
        }

        LessonActionReceipt receipt;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(ChatLimits.Execution);
            receipt = await dispatcher.ExecuteAsync(action, actor, deadline.Token);
        }
        catch (Exception)
        {
            // The command may have reached the owner. The recovery worker asks the owner what happened.
            receipt = OutcomeUnknown(operation);
        }

        using var cleanup = new CancellationTokenSource(ChatLimits.Cleanup);
        var saved = await SaveOutcomeAsync(action, receipt, cleanup.Token);
        // The outcome is stored whatever happened to the request; it is disclosed only to a caller who still has access.
        (actor, access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var disclosure = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(disclosure, schoolId, action.Binding.ConversationId, actor, access, ct);
        admission.EnsureFresh(actor, access);
        return saved;
    }

    public async Task<LessonAuthorization> AuthorizeAsync(LessonAuthorizationQuery query, CancellationToken ct)
    {
        LessonActions.Validate(query.Action);
        var binding = query.Action.Binding;
        await using var transaction = await unitOfWork.BeginTransactionAsync(
            binding.SchoolId,
            binding.UserId,
            false,
            ct
        );
        var invocation = await invocations.FindAsync(binding.SchoolId, binding.PreviewId, ct);
        if (
            invocation is null
            || invocation.ConversationId != binding.ConversationId
            || !invocation.IsUnderway
            || PreviewDocuments.FrozenAction(invocation).Binding != binding
        )
        {
            return new(false);
        }

        var confirmation = await confirmations.FindAsync(binding.SchoolId, binding.PreviewId, ct);
        var conversation = await conversations.FindAsync(binding.SchoolId, binding.ConversationId, ct);
        if (
            confirmation is null
            || confirmation.ConfirmedDigest != binding.ActionDigest
            || confirmation.ConfirmedByUserId != binding.UserId
            || confirmation.ConfirmedAt >= invocation.ExpiresAt
            || conversation?.ExecutionProfile != ExecutionProfiles.ConfirmedLessonActions
        )
        {
            return new(false);
        }

        // Recovery may settle a command that was already sent after the capability was switched off, the
        // conversation closed or the time ran out, but it can never start one.
        if (
            !query.Reconcile
            && (!settings.Current.ConfirmedLessonActionsEnabled || !conversation.IsOpen || invocation.ExpiresAt <= Now)
        )
        {
            return new(false);
        }

        return new(true, confirmation.ConfirmedAt, invocation.ExpiresAt);
    }

    public async Task ReconcileAsync(CancellationToken ct)
    {
        if (dispatcher is null)
        {
            return;
        }

        var pending = await audit.ListPendingExecutionsAsync(
            Now.Subtract(ChatLimits.RecoveryDelay),
            ChatLimits.RecoveryBatch,
            ct
        );
        foreach (var location in pending)
        {
            try
            {
                var action = await ClaimAsync(location, ct);
                if (action is null)
                {
                    continue;
                }

                var receipt = await dispatcher.ResolveAsync(action, ct);
                await SaveOutcomeAsync(action, receipt, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // The action stays open; the next scan asks about it again.
            }
        }
    }

    /// <summary>
    /// Records the confirmation, if there is none yet, and marks the action as sent, in one transaction, before the
    /// owner is called. When the action ended meanwhile there is nothing to send: its stored outcome is returned
    /// instead of the command.
    /// </summary>
    private async Task<(LessonAction? Action, LessonActionReceipt? Settled)> StartAsync(
        Guid schoolId,
        ToolInvocation snapshot,
        ApproveActionCommand command,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    )
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var invocation = await preparedActions.LoadAsync(transaction, schoolId, snapshot.Id, actor, access, ct);
        var conversation = await conversations.FindAsync(schoolId, invocation.ConversationId, ct);
        if (conversation?.IsOpen != true)
        {
            throw new ConflictException(FailureReasons.ConversationArchived);
        }

        EnsureExecutable(invocation);
        if (!invocation.AwaitsDecision)
        {
            return (null, PreviewDocuments.ToReceipt(invocation));
        }

        if (
            invocation.Revision != snapshot.Revision
            || invocation.ActionDigest != command.ArgumentsFingerprint
            || !settings.Current.ConfirmedLessonActionsEnabled
        )
        {
            throw new ConflictException(FailureReasons.PreviewNotConfirmable);
        }

        var underway = await invocations.FindActionUnderwayAsync(
            schoolId,
            invocation.ConversationId,
            invocation.Id,
            ct
        );
        if (underway is not null)
        {
            throw new ConflictException(FailureReasons.ExecutionInProgress);
        }

        if (await confirmations.FindAsync(schoolId, invocation.Id, ct) is null)
        {
            confirmations.Add(
                new ActionConfirmation
                {
                    SchoolId = schoolId,
                    ConversationId = invocation.ConversationId,
                    InvocationId = invocation.Id,
                    ConfirmedByUserId = actor.UserId,
                    ConfirmedDigest = invocation.ActionDigest!,
                    ConfirmedAt = Now,
                }
            );
            await transaction.SaveAsync(ct);
            invocation.Confirm();
            await transaction.SaveAsync(ct);
        }

        invocation.Start(Now);
        var action = PreviewDocuments.FrozenAction(invocation);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return (action, null);
    }

    /// <summary>
    /// Takes an action for one recovery attempt and postpones the next one, so two scans do not ask the owner about
    /// the same action at once.
    /// </summary>
    private async Task<LessonAction?> ClaimAsync(ExecutionLocation location, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(
            location.SchoolId,
            location.UserId,
            true,
            ct
        );
        var invocation = await invocations.FindAsync(location.SchoolId, location.PreviewId, ct);
        if (invocation is null || !invocation.IsUnderway || invocation.RecoveryAfter > Now)
        {
            return null;
        }

        var action = PreviewDocuments.FrozenAction(invocation);
        invocation.PostponeRecovery(Now.Add(ChatLimits.RecoveryDelay));
        await transaction.CommitAsync(ct);
        return action;
    }

    /// <summary>
    /// Stores the answer of the owner. An answer that does not fit the command (another operation, a status the
    /// owner cannot give, a booking without a lesson) is not trusted: the outcome stays unknown.
    /// </summary>
    private async Task<LessonActionReceipt> SaveOutcomeAsync(
        LessonAction action,
        LessonActionReceipt receipt,
        CancellationToken ct
    )
    {
        var binding = action.Binding;
        if (!IsPlausible(receipt, binding))
        {
            receipt = OutcomeUnknown(binding.OperationId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(
            binding.SchoolId,
            binding.UserId,
            true,
            ct
        );
        var invocation = await invocations.FindAsync(binding.SchoolId, binding.PreviewId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        // Another request or the recovery worker stored the outcome first; that one stands.
        if (!invocation.IsUnderway)
        {
            return PreviewDocuments.ToReceipt(invocation);
        }

        if (invocation.Status == InvocationStatus.Unknown && receipt.Status == ReceiptStatuses.Unknown)
        {
            return PreviewDocuments.ToReceipt(invocation);
        }

        invocation.RecordOutcome(
            receipt.Status switch
            {
                ReceiptStatuses.Committed => InvocationStatus.Succeeded,
                ReceiptStatuses.Rejected => InvocationStatus.Rejected,
                _ => InvocationStatus.Unknown,
            },
            receipt.Code,
            receipt.LessonId?.ToString("D"),
            JsonSerializer.Serialize(receipt, LessonActions.Json),
            Now
        );
        await transaction.CommitAsync(ct);
        return receipt;
    }

    private static bool IsPlausible(LessonActionReceipt receipt, LessonActionBinding binding)
    {
        if (receipt.OperationId != binding.OperationId)
        {
            return false;
        }

        // A booking creates a lesson (201); a move changes one (200).
        var committedStatus = binding.Kind == ActionKinds.Booking ? 201 : 200;
        return receipt.Status switch
        {
            ReceiptStatuses.Committed => receipt.HttpStatus == committedStatus
                && receipt.LessonId is not null
                && receipt.LessonId != Guid.Empty
                && receipt.Version is >= 1,
            ReceiptStatuses.Rejected => receipt.HttpStatus is >= 400 and < 500,
            _ => false,
        };
    }

    private static void EnsureExecutable(ToolInvocation invocation)
    {
        if (invocation.Status is InvocationStatus.Expired or InvocationStatus.Cancelled or InvocationStatus.Failed)
        {
            throw new ConflictException(FailureReasons.PreviewNotExecutable);
        }
    }

    private static LessonActionReceipt OutcomeUnknown(Guid operationId)
    {
        return new(operationId, ReceiptStatuses.Unknown, Code: FailureReasons.ExecutionOutcomeUnknown.Code);
    }
}
