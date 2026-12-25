namespace Vairas.ChatBackend.Business.Services;

public sealed class AssistantRunProcessor(
    IUnitOfWork unitOfWork,
    IAssistantRunRepository runs,
    IChatMessageRepository messages,
    IToolInvocationRepository invocations,
    IModelDeploymentRepository deployments,
    IChatAdmission admission,
    IConversationLifecycle lifecycle,
    IAssistantRunGuard runGuard,
    IPreparedActionRegistry preparedActions,
    IReadToolRunner readTools,
    IChatOwners owners,
    IModelAdapter model,
    IChatSettings settings,
    TimeProvider clock
) : IAssistantRunProcessor
{
    private ChatOptions Options => settings.Current;

    private DateTimeOffset Now => StoredTime.Now(clock);

    public async Task<ChatReplyDto> ProcessAsync(AssistantRunWork work, ChatActor actor, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Options.RunSeconds));
        try
        {
            return await AnswerAsync(work, new AssistantRunProgress(actor), deadline.Token);
        }
        catch (Exception exception)
        {
            var reason =
                exception is VairasBaseException refused ? refused.Reason
                : exception is OperationCanceledException
                    ? ct.IsCancellationRequested ? FailureReasons.RequestCancelled
                        : FailureReasons.RunTimeout
                : FailureReasons.ModelFailure;
            await FailAsync(work.Scope, actor.UserId, reason.Code);
            if (exception is VairasBaseException)
            {
                throw;
            }

            if (exception is OperationCanceledException && ct.IsCancellationRequested)
            {
                throw;
            }

            throw new ServiceUnavailableException(reason);
        }
    }

    public async Task<ChatReplyDto> ReadReplyAsync(
        Guid schoolId,
        Guid conversationId,
        AssistantRun run,
        CancellationToken ct
    )
    {
        if (run.Status != RunStatus.Completed)
        {
            throw new ConflictException(
                run.IsActive ? FailureReasons.RunInProgress
                : run.ErrorCode is null ? FailureReasons.RunFailed
                : FailureReasons.OfClosedRun(run.ErrorCode)
            );
        }

        var message = (
            run.ResponseMessageId is Guid messageId
                ? await messages.FindAsync(schoolId, conversationId, messageId, ct)
                : null
        ) ?? throw new ServiceUnavailableException(FailureReasons.RunStateInvalid);
        var actions = await invocations.ListActionsOfRunAsync(schoolId, run.Id, ct);
        var prepared = actions.SingleOrDefault(action => !PreviewDocuments.IsRefused(action));
        return new(message.Id, message.Content, prepared?.Id, run.Id);
    }

    /// <summary>
    /// The model is called until it answers with text. Every call may ask for tools; their results are appended to
    /// the conversation the model sees and the model is called again, a limited number of times.
    /// </summary>
    private async Task<ChatReplyDto> AnswerAsync(
        AssistantRunWork work,
        AssistantRunProgress progress,
        CancellationToken ct
    )
    {
        var scope = work.Scope;
        // The model reads and writes the clock time of the school. Arguments become UTC instants before anything is
        // checked, stored or sent to an owner; only the copy of a tool result handed back to the model is rewritten.
        var zone = SchoolTime.Zone(Options.TimeZone);
        for (var iteration = 0; iteration <= Options.MaxToolCalls; iteration++)
        {
            ct.ThrowIfCancellationRequested();
            runGuard.EnsureModelEnabled();
            var (actor, access) = await admission.AdmitAsync(scope.SchoolId, progress.Actor, ct);
            progress.Actor = actor;
            await EnsureRunningAsync(scope, actor, access, ct);
            var turn = await GenerateAsync(work, ct);
            progress.Tokens.Add(turn);
            if (turn.Calls.Count == 0)
            {
                return await CompleteAsync(work, progress, turn.Text, ct);
            }

            if (
                turn.Calls.Count > Options.MaxToolCalls - progress.Calls
                || turn.Calls.Select(call => call.Id).Distinct(StringComparer.Ordinal).Count() != turn.Calls.Count
                || turn.Calls.Any(call => string.IsNullOrWhiteSpace(call.Id))
            )
            {
                throw new BadRequestException(FailureReasons.ToolLimitExceeded);
            }

            work.History.Add(new(ModelRoles.Assistant, null, turn.Calls));
            foreach (var call in turn.Calls)
            {
                progress.Calls++;
                var result = await CallToolAsync(scope, progress, call, zone, ct);
                work.History.Add(new(ModelRoles.Tool, result, CallId: call.Id));
            }
        }

        throw new BadRequestException(FailureReasons.ToolLimitExceeded);
    }

    private async Task<ModelTurn> GenerateAsync(AssistantRunWork work, CancellationToken ct)
    {
        using var modelDeadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        modelDeadline.CancelAfter(TimeSpan.FromSeconds(Options.ModelSeconds));
        var turn = await model.GenerateAsync(work.Deployment, work.History, ToolCatalog.All, modelDeadline.Token);
        // A request the safety filter of the provider blocked (a jailbreak attempt, for example) ends with a polite
        // refusal, not with an error.
        return turn.ContentFiltered ? turn with { Text = ContentRefusal.For(work.RequestText), Calls = [] } : turn;
    }

    /// <summary>
    /// Makes one tool call and returns what the model reads as its result. A refusal the person can act on is
    /// returned as the result; anything else ends the run.
    /// </summary>
    private async Task<string> CallToolAsync(
        RunScope scope,
        AssistantRunProgress progress,
        ModelCall call,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        var definition = ToolCatalog.Definition(call.Name);
        JsonElement arguments;
        try
        {
            arguments = ToolCatalog.Normalize(call.Name, call.Arguments, scope.SchoolId, zone);
        }
        catch (VairasBaseException refused) when (Refusals.IsExplainable(refused))
        {
            // An action asked for with arguments the assistant may not use (another school, a malformed value) is a
            // refused attempt too, and the audit shows it.
            if (definition.Preview && call.Arguments.ValueKind == JsonValueKind.Object)
            {
                await preparedActions.SaveRefusedAsync(
                    scope,
                    ++progress.ToolSequence,
                    call.Name,
                    call.Arguments,
                    refused.Reason.Code,
                    progress.Actor,
                    ct
                );
            }

            return Refusals.ForModel(refused);
        }

        if (definition.Preview && progress.PreviewCreated)
        {
            throw new BadRequestException(FailureReasons.PreviewLimitExceeded);
        }

        var (actor, access) = await admission.AdmitAsync(scope.SchoolId, progress.Actor, ct);
        progress.Actor = actor;
        if (!access.Allowed)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        return definition.Preview
            ? await PrepareActionAsync(scope, progress, call.Name, arguments, zone, ct)
            : await ReadFactsAsync(scope, progress, call.Name, arguments, zone, ct);
    }

    private async Task<string> PrepareActionAsync(
        RunScope scope,
        AssistantRunProgress progress,
        string toolName,
        JsonElement arguments,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        var actor = progress.Actor;
        OwnerPreview owner;
        try
        {
            owner = await owners.PreviewAsync(toolName, arguments, scope.SchoolId, actor, ct);
        }
        catch (VairasBaseException refused) when (Refusals.IsExplainable(refused))
        {
            await preparedActions.SaveRefusedAsync(
                scope,
                ++progress.ToolSequence,
                toolName,
                arguments,
                refused.Reason.Code,
                actor,
                ct
            );
            return Refusals.ForModel(refused);
        }

        var preview = await preparedActions.SaveAsync(
            scope,
            ++progress.ToolSequence,
            toolName,
            arguments,
            owner,
            actor,
            ct
        );
        progress.PreviewCreated = true;
        return ForModel(Wire.Element(preview), zone);
    }

    private async Task<string> ReadFactsAsync(
        RunScope scope,
        AssistantRunProgress progress,
        string toolName,
        JsonElement arguments,
        TimeZoneInfo zone,
        CancellationToken ct
    )
    {
        JsonElement result;
        try
        {
            result = await readTools.RunAsync(scope, ++progress.ToolSequence, toolName, arguments, progress.Actor, ct);
        }
        catch (VairasBaseException refused) when (Refusals.IsExplainable(refused))
        {
            return Refusals.ForModel(refused);
        }

        return ForModel(result, zone);
    }

    /// <summary>The result as the model reads it: moments are rewritten to the clock time of the school.</summary>
    private static string ForModel(JsonElement result, TimeZoneInfo zone)
    {
        if (Encoding.UTF8.GetByteCount(result.GetRawText()) > ChatLimits.AnswerBytes)
        {
            throw new ServiceUnavailableException(FailureReasons.ToolResultTooLarge);
        }

        return SchoolTime.ForModel(zone, result).GetRawText();
    }

    /// <summary>
    /// Stores the answer and completes the run. Everything is checked once more first: the model call took time, and
    /// an answer must not be saved for a person who lost access or for a run that was closed meanwhile.
    /// </summary>
    private async Task<ChatReplyDto> CompleteAsync(
        AssistantRunWork work,
        AssistantRunProgress progress,
        string? text,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > ChatLimits.AnswerBytes)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelResponseInvalid);
        }

        var scope = work.Scope;
        var (actor, access) = await admission.AdmitAsync(scope.SchoolId, progress.Actor, ct);
        progress.Actor = actor;
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(transaction, scope.SchoolId, scope.ConversationId, actor, access, ct);
        runGuard.EnsureModelEnabled();
        var run = await runGuard.LoadRunningAsync(scope, ct);
        if ((await deployments.FindEnabledAsync(ct))?.Id != work.Deployment.Id)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
        }

        var latest = await messages.FindLatestAsync(scope.SchoolId, scope.ConversationId, ct);
        var response = new ChatMessage
        {
            Id = Guid.NewGuid(),
            SchoolId = scope.SchoolId,
            ConversationId = scope.ConversationId,
            Role = MessageRole.Assistant,
            Content = text,
            SequenceNo = (latest?.SequenceNo ?? 0) + 1,
            CreatedAt = Now,
        };
        messages.Add(response);
        await transaction.SaveAsync(ct);
        run.Complete(response.Id, progress.Tokens.Input, progress.Tokens.Output, Now);
        var reply = await ReadReplyAsync(scope.SchoolId, scope.ConversationId, run, ct);
        admission.EnsureFresh(actor, access);
        await transaction.CommitAsync(ct);
        return reply;
    }

    /// <summary>Before every model call: the conversation is still the caller's, the run still running, the model still enabled.</summary>
    private async Task EnsureRunningAsync(RunScope scope, ChatActor actor, SchoolAccess access, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(scope.SchoolId, actor.UserId, true, ct);
        await lifecycle.LoadAsync(transaction, scope.SchoolId, scope.ConversationId, actor, access, ct);
        await runGuard.LoadRunningAsync(scope, ct);
        if (await deployments.FindEnabledAsync(ct) is null)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
        }
    }

    /// <summary>
    /// Closes the run as failed. It has its own short time limit because the request may already be cancelled. When
    /// even this fails, the next request to the conversation closes the run by its deadline.
    /// </summary>
    private async Task FailAsync(RunScope scope, Guid userId, string code)
    {
        using var cleanup = new CancellationTokenSource(ChatLimits.Cleanup);
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(
                scope.SchoolId,
                userId,
                true,
                cleanup.Token
            );
            var run = await runs.FindAsync(scope.SchoolId, scope.ConversationId, scope.RunId, cleanup.Token);
            if (run is null || !run.IsActive)
            {
                return;
            }

            foreach (
                var invocation in await invocations.ListUnfinishedOfRunAsync(scope.SchoolId, scope.RunId, cleanup.Token)
            )
            {
                invocation.Interrupt(code, Now);
            }

            run.Fail(code, Now);
            await transaction.CommitAsync(cleanup.Token);
        }
        catch (Exception)
        {
            // Nothing more can be done here; see the summary.
        }
    }
}
