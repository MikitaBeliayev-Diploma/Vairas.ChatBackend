namespace Vairas.ChatBackend.Business.Services;

public sealed class ActionPreviewService(
    IUnitOfWork unitOfWork,
    IActionConfirmationRepository confirmations,
    IChatAdmission admission,
    IPreparedActionRegistry preparedActions,
    TimeProvider clock
) : IActionPreviewService
{
    public async Task<PreviewResponse> GetAsync(Guid schoolId, Guid previewId, ChatActor actor, CancellationToken ct)
    {
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var invocation = await preparedActions.LoadAsync(transaction, schoolId, previewId, actor, access, ct);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return PreviewDocuments.ToResponse(invocation);
    }

    public async Task<ApprovalResponse> ApproveAsync(
        Guid schoolId,
        Guid previewId,
        ApprovalRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        if (!request.Approved || request.OperationId != operation || operation == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ExactApprovalRequired);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        ToolInvocation snapshot;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct))
        {
            snapshot = await preparedActions.LoadAsync(transaction, schoolId, previewId, actor, access, ct);
            // The approval must name this operation, this exact document and come from the identity it was shown to.
            if (
                snapshot.OperationId != operation
                || snapshot.ActionDigest != request.ArgumentsFingerprint
                || PreviewDocuments.ActorIdentityId(snapshot) != actor.IdentityId
            )
            {
                throw new ConflictException(FailureReasons.ConfirmationMismatch);
            }

            var earlier = await confirmations.FindAsync(schoolId, previewId, ct);
            if (earlier is not null)
            {
                await transaction.CommitAsync(ct);
                return ToResponse(snapshot, earlier);
            }

            if (snapshot.Status != InvocationStatus.AwaitingConfirmation)
            {
                throw new ConflictException(FailureReasons.PreviewNotConfirmable);
            }

            await transaction.CommitAsync(ct);
        }

        // The owner is asked outside a transaction; what was read above is checked again afterwards.
        await preparedActions.EnsureUnchangedAsync(schoolId, snapshot, actor, ct);
        (actor, access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var confirming = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var invocation = await preparedActions.LoadAsync(confirming, schoolId, previewId, actor, access, ct);
        var confirmation = await confirmations.FindAsync(schoolId, previewId, ct);
        if (confirmation is not null)
        {
            return ToResponse(invocation, confirmation);
        }

        if (
            invocation.Status != InvocationStatus.AwaitingConfirmation
            || invocation.Revision != snapshot.Revision
            || CanonicalJson.Hash(PreviewDocuments.Read(invocation)) != request.ArgumentsFingerprint
        )
        {
            throw new ConflictException(FailureReasons.PreviewNotConfirmable);
        }

        confirmation = new()
        {
            SchoolId = schoolId,
            ConversationId = invocation.ConversationId,
            InvocationId = previewId,
            ConfirmedByUserId = actor.UserId,
            ConfirmedDigest = invocation.ActionDigest!,
            ConfirmedAt = StoredTime.Now(clock),
        };
        confirmations.Add(confirmation);
        await confirming.SaveAsync(ct);
        invocation.Confirm();
        admission.EnsureFresh(actor, access);
        await confirming.CommitAsync(ct);
        return ToResponse(invocation, confirmation);
    }

    /// <summary>The confirmation has no identifier of its own: an action has at most one, so it is named by the action.</summary>
    private static ApprovalResponse ToResponse(ToolInvocation invocation, ActionConfirmation confirmation)
    {
        return new(
            invocation.Id,
            invocation.Id,
            invocation.OperationId,
            confirmation.ConfirmedAt,
            invocation.ExpiresAt!.Value
        );
    }
}
