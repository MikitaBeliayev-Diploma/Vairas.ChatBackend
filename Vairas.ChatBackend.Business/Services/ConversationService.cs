namespace Vairas.ChatBackend.Business.Services;

public sealed class ConversationService(
    IUnitOfWork unitOfWork,
    IConversationRepository conversations,
    IChatMessageRepository messages,
    IChatAdmission admission,
    IConversationLifecycle lifecycle,
    IChatSettings settings,
    TimeProvider clock
) : IConversationService
{
    public async Task<SessionResponse> CreateAsync(
        CreateSessionRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        InputRules.RequireId(operation);
        if (request.ExecutionProfile is not (ExecutionProfiles.PreviewOnly or ExecutionProfiles.ConfirmedLessonActions))
        {
            throw new BadRequestException(FailureReasons.ExecutionProfileInvalid);
        }

        if (
            request.ExecutionProfile == ExecutionProfiles.ConfirmedLessonActions
            && !settings.Current.ConfirmedLessonActionsEnabled
        )
        {
            throw new ServiceUnavailableException(FailureReasons.LessonActionsDisabled);
        }

        (actor, var access) = await admission.AdmitAsync(request.SchoolId, actor, ct);
        if (!access.Allowed)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        var schoolId = request.SchoolId;
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        admission.EnsureFresh(actor, access);
        var existing = await conversations.FindByCreationRequestAsync(schoolId, actor.UserId, operation, ct);
        if (existing is not null)
        {
            if (existing.ExecutionProfile != request.ExecutionProfile)
            {
                throw new ConflictException(FailureReasons.IdempotencyKeyReused);
            }

            return ToResponse(await lifecycle.LoadAsync(transaction, schoolId, existing.Id, actor, access, ct));
        }

        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            SchoolId = schoolId,
            OwnerUserId = actor.UserId,
            CreationRequestId = operation,
            AccessStamp = access.AccessStamp,
            ExecutionProfile = request.ExecutionProfile,
            CreatedAt = StoredTime.Now(clock),
        };
        conversations.Add(conversation);
        await transaction.CommitAsync(ct);
        return ToResponse(conversation);
    }

    public async Task<IReadOnlyList<SessionResponse>> ListAsync(
        Guid schoolId,
        DateTimeOffset? before,
        int limit,
        ChatActor actor,
        CancellationToken ct,
        Guid? beforeId = null
    )
    {
        // The two parts of the page marker come together or not at all.
        if (limit is < 1 or > ChatLimits.MaxPageSize || before.HasValue != beforeId.HasValue || beforeId == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        if (!access.Allowed)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, false, ct);
        admission.EnsureFresh(actor, access);
        var page = await conversations.ListOwnedAsync(
            schoolId,
            actor.UserId,
            access.AccessStamp,
            before,
            beforeId,
            limit,
            ct
        );
        return page.Select(ToResponse).ToArray();
    }

    public async Task<SessionResponse> GetAsync(
        Guid schoolId,
        Guid conversationId,
        ChatActor actor,
        CancellationToken ct
    )
    {
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        return ToResponse(await lifecycle.LoadAsync(transaction, schoolId, conversationId, actor, access, ct));
    }

    public async Task<IReadOnlyList<MessageResponse>> HistoryAsync(
        Guid schoolId,
        Guid conversationId,
        long after,
        int limit,
        ChatActor actor,
        CancellationToken ct
    )
    {
        if (after < 0 || limit is < 1 or > ChatLimits.MaxPageSize)
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(transaction, schoolId, conversationId, actor, access, ct);
        var page = await messages.ListAfterAsync(schoolId, conversationId, after, limit, ct);
        return page.Select(m => new MessageResponse(m.Id, m.SequenceNo, m.Role.ToString(), m.Content, m.CreatedAt))
            .ToArray();
    }

    public async Task<SessionResponse> ArchiveAsync(
        Guid schoolId,
        Guid conversationId,
        ArchiveRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        InputRules.RequireId(operation);
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        var conversation = await lifecycle.LoadAsync(transaction, schoolId, conversationId, actor, access, ct);
        if (!conversation.IsOpen)
        {
            // A repeat of the request that archived the conversation gets the same answer; any other request is refused.
            if (!conversation.WasArchivedBy(operation, request.ExpectedRevision))
            {
                throw new ConflictException(FailureReasons.IdempotencyKeyReused);
            }

            return ToResponse(conversation);
        }

        if (conversation.Revision != request.ExpectedRevision)
        {
            throw new ConflictException(FailureReasons.RevisionConflict);
        }

        if (await conversations.FindByArchiveRequestAsync(schoolId, actor.UserId, operation, ct) is not null)
        {
            throw new ConflictException(FailureReasons.IdempotencyKeyReused);
        }

        await lifecycle.CloseAsync(transaction, conversation, FailureReasons.ConversationArchived.Code, ct);
        conversation.RememberArchiveRequest(operation, request.ExpectedRevision);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return ToResponse(conversation);
    }

    private static SessionResponse ToResponse(Conversation conversation)
    {
        return new(
            conversation.Id,
            conversation.SchoolId,
            conversation.Status.ToString(),
            conversation.Revision,
            conversation.CreatedAt,
            conversation.ExecutionProfile
        );
    }
}
