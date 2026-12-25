namespace Vairas.ChatBackend.Business.Services;

public sealed class MessageService(
    IUnitOfWork unitOfWork,
    IChatMessageRepository messages,
    IAssistantRunRepository runs,
    IModelDeploymentRepository deployments,
    IChatAdmission admission,
    IConversationLifecycle lifecycle,
    IAssistantRunGuard runGuard,
    IAssistantRunProcessor processor,
    IModelAdapter model,
    IChatSettings settings,
    TimeProvider clock
) : IMessageService
{
    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<ChatReply> SendAsync(
        Guid schoolId,
        Guid conversationId,
        SendMessageRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        InputRules.RequireId(operation);
        InputRules.RequireMessageText(request.Text);
        if (request.SchoolId is Guid specified && specified != schoolId)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        AssistantRunWork work;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct))
        {
            var conversation = await lifecycle.LoadAsync(transaction, schoolId, conversationId, actor, access, ct);
            if (!conversation.IsOpen)
            {
                throw new ConflictException(FailureReasons.ConversationArchived);
            }

            await lifecycle.RecoverExpiredAsync(transaction, schoolId, conversationId, ct);
            var repeated = await messages.FindByClientRequestAsync(schoolId, conversationId, operation, ct);
            if (repeated is not null)
            {
                var replay = await ReplayAsync(repeated, request, ct);
                await transaction.CommitAsync(ct);
                return replay;
            }

            if ((await runs.ListActiveAsync(schoolId, conversationId, ct)).Count > 0)
            {
                throw new ConflictException(FailureReasons.RunInProgress);
            }

            runGuard.EnsureModelEnabled();
            var deployment = await deployments.FindEnabledAsync(ct)
                ?? throw new ServiceUnavailableException(FailureReasons.ModelNotConfigured);
            var history = await RecallAsync(schoolId, conversationId, ct);
            history.Add(new(ModelRoles.User, request.Text));
            var latest = await messages.FindLatestAsync(schoolId, conversationId, ct);
            var message = new ChatMessage
            {
                Id = Guid.NewGuid(),
                SchoolId = schoolId,
                ConversationId = conversationId,
                SequenceNo = (latest?.SequenceNo ?? 0) + 1,
                Role = MessageRole.User,
                Content = request.Text,
                ClientRequestId = operation,
                CreatedAt = Now,
            };
            messages.Add(message);
            await transaction.SaveAsync(ct);
            var run = new AssistantRun
            {
                Id = Guid.NewGuid(),
                SchoolId = schoolId,
                ConversationId = conversationId,
                TriggerMessageId = message.Id,
                ModelDeploymentId = deployment.Id,
                ExecutionProfile = conversation.ExecutionProfile,
                PromptVersion = model.PromptVersion,
                CreatedAt = Now,
                DeadlineAt = Now.AddSeconds(settings.Current.RunSeconds),
            };
            runs.Add(run);
            await transaction.SaveAsync(ct);
            run.Start(Now);
            admission.EnsureFresh(actor, access);
            await transaction.CommitAsync(ct);
            work = new(new(schoolId, conversationId, run.Id), deployment, history, request.Text);
        }

        // The model and the owners are called outside any transaction: none of them is kept waiting for a lock.
        return await processor.ProcessAsync(work, actor, ct);
    }

    public async Task<RunResponse> GetRunAsync(
        Guid schoolId,
        Guid conversationId,
        Guid runId,
        ChatActor actor,
        CancellationToken ct
    )
    {
        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(transaction, schoolId, conversationId, actor, access, ct);
        await lifecycle.RecoverExpiredAsync(transaction, schoolId, conversationId, ct);
        var run = await runs.FindAsync(schoolId, conversationId, runId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        await transaction.CommitAsync(ct);
        return new(run.Id, run.Status.ToString(), run.ErrorCode, run.ResponseMessageId);
    }

    /// <summary>The answer to a message that was stored before under the same idempotency key.</summary>
    private async Task<ChatReply> ReplayAsync(ChatMessage stored, SendMessageRequest request, CancellationToken ct)
    {
        if (stored.Content != request.Text)
        {
            throw new ConflictException(FailureReasons.IdempotencyKeyReused);
        }

        var run = await runs.FindByTriggerMessageAsync(stored.SchoolId, stored.ConversationId, stored.Id, ct)
            ?? throw new ServiceUnavailableException(FailureReasons.RunStateInvalid);
        return await processor.ReadReplyAsync(stored.SchoolId, stored.ConversationId, run, ct);
    }

    /// <summary>
    /// What the model is reminded of: the latest messages of the person, oldest first, as many as fit the size
    /// limit. Earlier answers and tool results are left out on purpose, so facts are read again instead of repeated.
    /// </summary>
    private async Task<List<ModelMessage>> RecallAsync(Guid schoolId, Guid conversationId, CancellationToken ct)
    {
        var history = new List<ModelMessage>();
        var bytes = 0;
        var latestFirst = await messages.ListLatestOfUserAsync(
            schoolId,
            conversationId,
            ChatLimits.HistoryMessages,
            ct
        );
        foreach (var message in latestFirst)
        {
            var length = Encoding.UTF8.GetByteCount(message.Content);
            if (bytes + length > ChatLimits.HistoryBytes)
            {
                break;
            }

            bytes += length;
            history.Insert(0, new(ModelRoles.User, message.Content));
        }

        return history;
    }
}
