using System.Text;
using System.Text.Json;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

public sealed partial class ChatService
{
    public async Task<ChatReply> MessageAsync(
        Guid school,
        Guid conversation,
        SendMessageRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        ChatRules.Id(operation);
        ChatRules.Text(request.Text);
        if (request.SchoolId is Guid specified && specified != school)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        (actor, var access) = await Admission(school, actor, ct);
        Guid runId;
        ModelDeployment deployment;
        List<ModelMessage> history;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Options.RunSeconds));
        await using (var session = await store.OpenAsync(school, actor.UserId, true, ct))
        {
            var c = await Conversation(session, conversation, actor, access, ct);
            if (c.Status != ConversationStatus.Open)
            {
                throw new ConflictException(FailureReasons.ConversationArchived);
            }

            await RecoverExpired(session, conversation, ct);
            var prior = await session.FindAsync<ChatMessage>(
                m => m.ConversationId == conversation && m.ClientRequestId == operation,
                ct
            );
            if (prior is not null)
            {
                if (prior.Content != request.Text)
                {
                    throw new ConflictException(FailureReasons.IdempotencyKeyReused);
                }

                var run = await session.FindAsync<AssistantRun>(
                    r => r.ConversationId == conversation && r.TriggerMessageId == prior.Id,
                    ct
                ) ?? throw new ServiceUnavailableException(FailureReasons.RunStateInvalid);
                var replay = await Reply(session, conversation, run, ct);
                await session.CommitAsync(ct);
                return replay;
            }
            if (
                await session.FindAsync<AssistantRun>(
                    r =>
                        r.ConversationId == conversation
                        && (
                            r.Status == RunStatus.Queued
                            || r.Status == RunStatus.Running
                            || r.Status == RunStatus.AwaitingConfirmation
                        ),
                    ct
                )
                is not null
            )
            {
                throw new ConflictException(FailureReasons.RunInProgress);
            }

            RequireModel();
            deployment = await session.ModelAsync(ct)
                ?? throw new ServiceUnavailableException(FailureReasons.ModelNotConfigured);
            var previous = await session.ListAsync<ChatMessage>(
                m => m.ConversationId == conversation && m.Role == MessageRole.User,
                ct,
                10,
                true
            );
            history = [];
            var bytes = 0;
            foreach (var message in previous)
            {
                var length = Encoding.UTF8.GetByteCount(message.Content);
                if (bytes + length > 16384)
                {
                    break;
                }

                bytes += length;
                history.Insert(0, new("user", message.Content));
            }
            history.Add(new("user", request.Text));
            var latest = (
                await session.ListAsync<ChatMessage>(m => m.ConversationId == conversation, ct, 1, true)
            ).SingleOrDefault();
            var input = new ChatMessage
            {
                Id = Guid.NewGuid(),
                SchoolId = school,
                ConversationId = conversation,
                SequenceNo = (latest?.SequenceNo ?? 0) + 1,
                Role = MessageRole.User,
                Content = request.Text,
                ClientRequestId = operation,
                CreatedAt = Now,
            };
            session.Add(input);
            await session.FlushAsync(ct);
            var created = new AssistantRun
            {
                Id = Guid.NewGuid(),
                SchoolId = school,
                ConversationId = conversation,
                TriggerMessageId = input.Id,
                ModelDeploymentId = deployment.Id,
                ExecutionProfile = c.ExecutionProfile,
                PromptVersion = model.PromptVersion,
                CreatedAt = Now,
                DeadlineAt = Now.AddSeconds(Options.RunSeconds),
            };
            session.Add(created);
            await session.FlushAsync(ct);
            created.Status = RunStatus.Running;
            created.StartedAt = After(created.CreatedAt);
            created.Revision++;
            runId = created.Id;
            Fresh(actor, access);
            await session.CommitAsync(ct);
        }
        try
        {
            var calls = 0;
            var toolSequence = 0;
            var previewCreated = false;
            // The model reads and writes the clock time of the school. Arguments become UTC instants before anything is
            // checked, stored or sent to an owner; only the copy of a tool result handed back to the model is rewritten.
            var zone = SchoolTime.Zone(Options.TimeZone);
            long inputTokens = 0,
                outputTokens = 0;
            var inputKnown = true;
            var outputKnown = true;
            for (var iteration = 0; iteration <= Options.MaxToolCalls; iteration++)
            {
                deadline.Token.ThrowIfCancellationRequested();
                RequireModel();
                (actor, access) = await Admission(school, actor, deadline.Token);
                await GuardRun(school, conversation, runId, actor, access, deadline.Token);
                using var modelDeadline = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                modelDeadline.CancelAfter(TimeSpan.FromSeconds(Options.ModelSeconds));
                var turn = await model.GenerateAsync(deployment, history, ToolCatalog.All, modelDeadline.Token);
                // A request the provider's safety filter blocked (for example a jailbreak attempt) ends with a polite refusal, not an error.
                if (turn.ContentFiltered)
                {
                    turn = turn with { Text = ContentRefusal.For(request.Text), Calls = [] };
                }

                if (turn.InputTokens is long input && input >= 0)
                {
                    inputTokens = checked(inputTokens + input);
                }
                else
                {
                    inputKnown = false;
                }

                if (turn.OutputTokens is long output && output >= 0)
                {
                    outputTokens = checked(outputTokens + output);
                }
                else
                {
                    outputKnown = false;
                }

                if (turn.Calls.Count == 0)
                {
                    if (string.IsNullOrWhiteSpace(turn.Text) || Encoding.UTF8.GetByteCount(turn.Text) > 32768)
                    {
                        throw new ServiceUnavailableException(FailureReasons.ModelResponseInvalid);
                    }

                    (actor, access) = await Admission(school, actor, deadline.Token);
                    await using var finish = await store.OpenAsync(school, actor.UserId, true, deadline.Token);
                    await Conversation(finish, conversation, actor, access, deadline.Token);
                    RequireModel();
                    var running = await CurrentRun(finish, conversation, runId, deadline.Token);
                    if ((await finish.ModelAsync(deadline.Token))?.Id != deployment.Id)
                    {
                        throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
                    }

                    var latest = (
                        await finish.ListAsync<ChatMessage>(
                            m => m.ConversationId == conversation,
                            deadline.Token,
                            1,
                            true
                        )
                    ).Single();
                    var response = new ChatMessage
                    {
                        Id = Guid.NewGuid(),
                        SchoolId = school,
                        ConversationId = conversation,
                        Role = MessageRole.Assistant,
                        Content = turn.Text,
                        SequenceNo = latest.SequenceNo + 1,
                        CreatedAt = Now,
                    };
                    finish.Add(response);
                    await finish.FlushAsync(deadline.Token);
                    running.ResponseMessageId = response.Id;
                    running.Status = RunStatus.Completed;
                    running.FinishedAt = After(running.StartedAt ?? running.CreatedAt);
                    running.Revision++;
                    running.InputTokens = inputKnown ? inputTokens : null;
                    running.OutputTokens = outputKnown ? outputTokens : null;
                    var reply = await Reply(finish, conversation, running, deadline.Token);
                    Fresh(actor, access);
                    await finish.CommitAsync(deadline.Token);
                    return reply;
                }
                if (
                    turn.Calls.Count > Options.MaxToolCalls - calls
                    || turn.Calls.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != turn.Calls.Count
                    || turn.Calls.Any(c => string.IsNullOrWhiteSpace(c.Id))
                )
                {
                    throw new BadRequestException(FailureReasons.ToolLimitExceeded);
                }

                history.Add(new("assistant", null, turn.Calls));
                foreach (var call in turn.Calls)
                {
                    calls++;
                    var definition = ToolCatalog.Definition(call.Name);
                    JsonElement arguments;
                    JsonElement result;
                    // A refusal the person can act on is handed back to the model as the tool result, so it can explain the
                    // reason or ask for the missing detail; the run is aborted only when the assistant itself cannot continue.
                    try
                    {
                        arguments = ToolCatalog.Normalize(call.Name, call.Arguments, school, zone);
                    }
                    catch (VairasBaseException refused) when (Explainable(refused))
                    {
                        // A change asked for with arguments the assistant may not use (another school, a malformed value) is a refused attempt too.
                        if (definition.Preview && call.Arguments.ValueKind == JsonValueKind.Object)
                        {
                            await RejectedPreview(
                                school,
                                conversation,
                                runId,
                                ++toolSequence,
                                call.Name,
                                call.Arguments,
                                refused.Reason.Code,
                                actor,
                                deadline.Token
                            );
                        }

                        history.Add(new("tool", Refusal(refused).GetRawText(), CallId: call.Id));
                        continue;
                    }
                    if (definition.Preview && previewCreated)
                    {
                        throw new BadRequestException(FailureReasons.PreviewLimitExceeded);
                    }

                    (actor, access) = await Admission(school, actor, deadline.Token);
                    if (!access.Allowed)
                    {
                        throw new NotFoundException(FailureReasons.ResourceNotAvailable);
                    }

                    if (definition.Preview)
                    {
                        OwnerPreview owner;
                        try
                        {
                            owner = await owners.PreviewAsync(call.Name, arguments, school, actor, deadline.Token);
                        }
                        catch (VairasBaseException refused) when (Explainable(refused))
                        {
                            await RejectedPreview(
                                school,
                                conversation,
                                runId,
                                ++toolSequence,
                                call.Name,
                                arguments,
                                refused.Reason.Code,
                                actor,
                                deadline.Token
                            );
                            history.Add(new("tool", Refusal(refused).GetRawText(), CallId: call.Id));
                            continue;
                        }
                        var preview = await SavePreview(
                            school,
                            conversation,
                            runId,
                            ++toolSequence,
                            call.Name,
                            arguments,
                            owner,
                            actor,
                            deadline.Token
                        );
                        previewCreated = true;
                        result = Wire.Element(preview);
                    }
                    else
                    {
                        try
                        {
                            result = await ReadTool(
                                school,
                                conversation,
                                runId,
                                ++toolSequence,
                                call.Name,
                                arguments,
                                actor,
                                deadline.Token
                            );
                        }
                        catch (VairasBaseException refused) when (Explainable(refused))
                        {
                            history.Add(new("tool", Refusal(refused).GetRawText(), CallId: call.Id));
                            continue;
                        }
                    }
                    if (Encoding.UTF8.GetByteCount(result.GetRawText()) > 32768)
                    {
                        throw new ServiceUnavailableException(FailureReasons.ToolResultTooLarge);
                    }

                    history.Add(new("tool", SchoolTime.ForModel(zone, result).GetRawText(), CallId: call.Id));
                }
            }
            throw new BadRequestException(FailureReasons.ToolLimitExceeded);
        }
        catch (Exception exception)
        {
            var reason =
                exception is VairasBaseException chat ? chat.Reason
                : exception is OperationCanceledException
                    ? ct.IsCancellationRequested ? FailureReasons.RequestCancelled
                        : FailureReasons.RunTimeout
                : FailureReasons.ModelFailure;
            await FailRun(school, conversation, runId, actor.UserId, reason.Code);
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

    /// <summary>Refusals a person can understand and act on: invalid input, a denied or missing resource, a conflict, a broken rule.</summary>
    private static bool Explainable(VairasBaseException e) =>
        e
            is BadRequestException
                or ForbiddenException
                or NotFoundException
                or ConflictException
                or UnprocessableEntityException;

    private static JsonElement Refusal(VairasBaseException e) =>
        Wire.Element(
            new
            {
                refused = true,
                code = e.Reason.Code,
                instruction = "The action was not carried out. Tell the person the reason in plain words using this code, or ask for the missing detail. Do not repeat the call with invented values.",
            }
        );

    private void RequireModel()
    {
        if (Options.EmergencyDisabled || !model.Enabled)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
        }
    }

    private async Task<AssistantRun> CurrentRun(IChatSession session, Guid conversation, Guid run, CancellationToken ct)
    {
        var current = await session.FindAsync<AssistantRun>(r => r.ConversationId == conversation && r.Id == run, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        if (current.Status != RunStatus.Running || current.DeadlineAt <= Now)
        {
            throw new ConflictException(FailureReasons.RunClosed);
        }

        return current;
    }

    private async Task GuardRun(
        Guid school,
        Guid conversation,
        Guid run,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    )
    {
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        await Conversation(session, conversation, actor, access, ct);
        await CurrentRun(session, conversation, run, ct);
        if (await session.ModelAsync(ct) is null)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
        }
    }

    private static async Task<ChatReply> Reply(
        IChatSession session,
        Guid conversation,
        AssistantRun run,
        CancellationToken ct
    )
    {
        if (run.Status != RunStatus.Completed)
        {
            throw new ConflictException(
                ChatRules.Active(run.Status) ? FailureReasons.RunInProgress
                : run.ErrorCode is null ? FailureReasons.RunFailed
                : FailureReasons.OfClosedRun(run.ErrorCode)
            );
        }

        var message = await session.FindAsync<ChatMessage>(
            m => m.ConversationId == conversation && m.Id == run.ResponseMessageId,
            ct
        ) ?? throw new ServiceUnavailableException(FailureReasons.RunStateInvalid);
        var preview = (
            await session.ListAsync<ToolInvocation>(i => i.RunId == run.Id && i.Effect == ToolEffect.Write, ct)
        ).SingleOrDefault(i => !RefusedAtPreview(i));
        return new(message.Id, message.Content, preview?.Id, run.Id);
    }

    private async Task<JsonElement> ReadTool(
        Guid school,
        Guid conversation,
        Guid runId,
        int sequence,
        string name,
        JsonElement arguments,
        ChatActor actor,
        CancellationToken ct
    )
    {
        Guid invocation;
        await using (var session = await store.OpenAsync(school, actor.UserId, true, ct))
        {
            RequireModel();
            await CurrentRun(session, conversation, runId, ct);
            var tool = new ToolInvocation
            {
                Id = Guid.NewGuid(),
                SchoolId = school,
                ConversationId = conversation,
                RunId = runId,
                SequenceNo = sequence,
                ToolName = name,
                TargetContext =
                    name == "get_student_training_progress" ? "LearningTracking"
                    : name is "get_my_enrollments" or "get_school_resources" ? "SchoolManagement"
                    : "Scheduling",
                CanonicalArguments = ChatRules.Canonical(arguments),
                OperationId = Guid.NewGuid(),
                Status = InvocationStatus.Prepared,
                CreatedAt = Now,
            };
            session.Add(tool);
            await session.FlushAsync(ct);
            tool.Status = InvocationStatus.Executing;
            tool.StartedAt = After(tool.CreatedAt);
            tool.Revision++;
            invocation = tool.Id;
            await session.CommitAsync(ct);
        }
        JsonElement result;
        try
        {
            result = await owners.ReadToolAsync(name, arguments, school, actor, ct);
        }
        catch (VairasBaseException refused) when (Explainable(refused))
        {
            await using var close = await store.OpenAsync(school, actor.UserId, true, ct);
            if (
                await close.FindAsync<ToolInvocation>(t => t.Id == invocation, ct) is
                { Status: InvocationStatus.Executing } open
            )
            {
                open.Status = InvocationStatus.Rejected;
                open.ErrorCode = refused.Reason.Code;
                open.FinishedAt = After(open.StartedAt ?? open.CreatedAt);
                open.Revision++;
                await close.CommitAsync(ct);
            }
            throw;
        }
        if (Encoding.UTF8.GetByteCount(result.GetRawText()) > 32768)
        {
            throw new ServiceUnavailableException(FailureReasons.ToolResultTooLarge);
        }

        await using (var finish = await store.OpenAsync(school, actor.UserId, true, ct))
        {
            RequireModel();
            await CurrentRun(finish, conversation, runId, ct);
            var tool = await finish.FindAsync<ToolInvocation>(t => t.Id == invocation, ct)
                ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
            if (tool.Status != InvocationStatus.Executing)
            {
                throw new ConflictException(FailureReasons.RunClosed);
            }

            tool.Status = InvocationStatus.Succeeded;
            tool.FinishedAt = After(tool.StartedAt ?? tool.CreatedAt);
            tool.Revision++;
            // Owner facts are transient model context; they are not retained as tool-result history.
            await finish.CommitAsync(ct);
        }
        return result;
    }

    private async Task FailRun(Guid school, Guid conversation, Guid runId, Guid user, string code)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await using var session = await store.OpenAsync(school, user, true, cleanup.Token);
            var run = await session.FindAsync<AssistantRun>(
                r => r.ConversationId == conversation && r.Id == runId,
                cleanup.Token
            );
            if (run is null || !ChatRules.Active(run.Status))
            {
                return;
            }

            foreach (
                var tool in await session.ListAsync<ToolInvocation>(
                    t => t.RunId == runId && !ChatRules.TerminalInvocations.Contains(t.Status),
                    cleanup.Token
                )
            )
            {
                if (tool.Status == InvocationStatus.Unknown)
                {
                    continue;
                }

                tool.Status =
                    tool.Effect == ToolEffect.Write && tool.Status == InvocationStatus.Executing
                        ? InvocationStatus.Unknown
                    : tool.Effect == ToolEffect.Read ? InvocationStatus.Failed
                    : InvocationStatus.Cancelled;
                tool.ErrorCode = code;
                tool.FinishedAt =
                    tool.Status == InvocationStatus.Unknown ? null : After(tool.StartedAt ?? tool.CreatedAt);
                tool.Revision++;
            }
            run.Status = RunStatus.Failed;
            run.ErrorCode = code;
            run.FinishedAt = After(run.StartedAt ?? run.CreatedAt);
            run.Revision++;
            await session.CommitAsync(cleanup.Token);
        }
        catch (Exception)
        { /* A later authenticated access performs deadline-based recovery. */
        }
    }
}
