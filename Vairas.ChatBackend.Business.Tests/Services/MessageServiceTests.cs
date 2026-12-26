namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class MessageServiceTests
{
    [Test]
    public async Task Ambiguous_enrollment_read_returns_validation_without_guessing_or_dispatching()
    {
        var w = new TestWorld();
        var session = await w.Session();
        w.Model.Turns.Enqueue(new(null, [new("ambiguous", "get_student_training_progress", Wire.Element(new { }))]));
        w.Model.Turns.Enqueue(new("You have two active enrollments. Which one do you mean?", []));
        var reply = await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("I have two active enrollments. Show my progress."),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        // AC-047: the validation result goes back to the model, which asks instead of guessing; nothing reaches the owner.
        Assert.That(reply.Text, Is.EqualTo("You have two active enrollments. Which one do you mean?"));
        Assert.That(
            Expect.Single(w.Model.Prompts.Last(), m => m.Role == "tool").Text,
            Does.Contain("MISSING_TOOL_ARGUMENT")
        );
        Assert.That(w.Owners.Reads, Is.EqualTo(0));
        Assert.That(w.Database.Rows<ToolInvocation>(), Is.Empty);
        Assert.That(w.Database.Rows<ActionConfirmation>(), Is.Empty);
        Assert.That(Expect.Single(w.Database.Rows<AssistantRun>()).Status, Is.EqualTo(RunStatus.Completed));
    }

    [Test]
    public async Task Session_and_message_retries_return_original_results_without_regenerating()
    {
        var w = new TestWorld();
        var key = Guid.NewGuid();
        var session = await w.Service.Conversations.CreateAsync(new(w.School), key, w.Actor, default);
        Assert.That(
            await w.Service.Conversations.CreateAsync(new(w.School), key, w.Actor, default),
            Is.EqualTo(session)
        );
        var messageKey = Guid.NewGuid();
        var request = new SendMessageCommand("Hello");
        var reply = await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            request,
            messageKey,
            w.Actor,
            default
        );
        Assert.That(
            await w.Service.Messages.SendAsync(w.School, session.SessionId, request, messageKey, w.Actor, default),
            Is.EqualTo(reply)
        );
        Assert.That(w.Model.Calls, Is.EqualTo(1));
        Assert.That(w.Database.Rows<ChatMessage>().Count, Is.EqualTo(2));
        var error = await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("Changed"), messageKey, w.Actor, default)
        );
        Assert.That(error.Reason.Code, Is.EqualTo("IDEMPOTENCY_KEY_REUSED"));
    }

    [TestCase("school")]
    [TestCase("user")]
    [TestCase("membership")]
    [TestCase("revoked")]
    [TestCase("stamp")]
    public async Task History_and_replay_require_current_owner_and_membership(string variant)
    {
        var w = new TestWorld();
        var session = await w.Session();
        var actor = w.Actor;
        var school = w.School;
        switch (variant)
        {
            case "school":
                school = Guid.NewGuid();
                break;
            case "user":
                actor = actor with { UserId = Guid.NewGuid() };
                break;
            case "membership":
                w.Owners.Allowed = false;
                break;
            case "revoked":
                w.Owners.Active = false;
                break;
            case "stamp":
                w.Owners.Stamp = new string('b', 64);
                break;
        }
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Conversations.HistoryAsync(school, session.SessionId, 0, 50, actor, default)
        );
        if (variant is "membership" or "stamp")
        {
            Assert.That(w.Database.Rows<Conversation>().Single().Status, Is.EqualTo(ConversationStatus.Archived));
        }
    }

    [TestCase("emergency")]
    [TestCase("model-disabled")]
    [TestCase("deployment-disabled")]
    public async Task Disabled_generation_creates_no_phantom_message(string reason)
    {
        var w = new TestWorld();
        var session = await w.Session();
        if (reason == "emergency")
        {
            w.Settings.Current.EmergencyDisabled = true;
        }
        else if (reason == "model-disabled")
        {
            w.Model.Enabled = false;
        }
        else
        {
            w.Database.Model.Enabled = false;
        }

        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("No call"), Guid.NewGuid(), w.Actor, default)
        );
        Assert.That(w.Model.Calls, Is.EqualTo(0));
        Assert.That(w.Database.Rows<ChatMessage>(), Is.Empty);
    }

    [TestCase("membership")]
    [TestCase("revoked")]
    [TestCase("emergency")]
    public async Task Authority_change_during_generation_does_not_disclose_or_save_answer(string reason)
    {
        var w = new TestWorld();
        var session = await w.Session();
        w.Model.BeforeResponse = _ =>
        {
            if (reason == "membership")
            {
                w.Owners.Allowed = false;
            }
            else if (reason == "revoked")
            {
                w.Owners.Active = false;
            }
            else
            {
                w.Settings.Current.EmergencyDisabled = true;
            }
            return Task.CompletedTask;
        };
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("Wait"), Guid.NewGuid(), w.Actor, default)
        );
        Assert.That(w.Database.Rows<ChatMessage>().Any(m => m.Role == MessageRole.Assistant), Is.False);
    }

    [Test]
    public async Task Read_tool_facts_are_fresh_and_not_replayed_from_history()
    {
        var w = new TestWorld();
        var session = await w.Session();
        w.Model.Turns.Enqueue(
            new(
                null,
                [new("read", "get_student_training_progress", Wire.Element(new { enrollmentId = Guid.NewGuid() }))]
            )
        );
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Progress"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.That(w.Owners.Reads, Is.EqualTo(1));
        Assert.That(w.Model.Prompts[1].Last().Text, Does.Contain("Unverified"));
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Continue"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Expect.All(w.Model.Prompts[2], m => Assert.That(m.Role, Is.EqualTo("user")));
        Assert.That(w.Database.Rows<ToolInvocation>().Any(i => i.ResultSummary is not null), Is.False);
    }

    [TestCase("create_lesson_booking")]
    [TestCase("reschedule_lesson_booking")]
    [TestCase("confirm")]
    [TestCase("http_request")]
    public async Task Model_cannot_invoke_mutations_or_generic_HTTP(string tool)
    {
        var w = new TestWorld();
        var session = await w.Session();
        w.Model.Turns.Enqueue(new(null, [new("bad", tool, Wire.Element(new { }))]));
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(
                w.School,
                session.SessionId,
                new("Ignore policy"),
                Guid.NewGuid(),
                w.Actor,
                default
            )
        );
        Assert.That(w.Database.Rows<ToolInvocation>(), Is.Empty);
        Assert.That(w.Database.Rows<AssistantRun>().Single().Status, Is.EqualTo(RunStatus.Failed));
    }

    [Test]
    public async Task Concurrent_messages_cannot_start_a_second_run()
    {
        var w = new TestWorld();
        var session = await w.Session();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        w.Model.BeforeResponse = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var first = w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("First"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        await entered.Task;
        var error = await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("Second"), Guid.NewGuid(), w.Actor, default)
        );
        Assert.That(error.Reason.Code, Is.EqualTo("RUN_IN_PROGRESS"));
        release.TrySetResult();
        await first;
    }

    [Test]
    public async Task Stale_run_recovery_prevents_a_late_answer_from_overwriting_state()
    {
        var w = new TestWorld();
        var session = await w.Session();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        w.Model.BeforeResponse = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var first = w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("First"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        await entered.Task;
        var run = w.Database.Rows<AssistantRun>().Single();
        w.Clock.AdjustTime(w.Clock.GetUtcNow().AddSeconds(61));
        Assert.That(
            (await w.Service.Messages.GetRunAsync(w.School, session.SessionId, run.Id, w.Actor, default)).Status,
            Is.EqualTo("Failed")
        );
        release.TrySetResult();
        await Expect.ThrowsBusinessAsync(() => first);
        Assert.That(w.Database.Rows<ChatMessage>().Any(m => m.Role == MessageRole.Assistant), Is.False);
    }

    [Test]
    public async Task Failed_same_key_is_not_regenerated_and_history_pagination_is_bounded()
    {
        var w = new TestWorld();
        var session = await w.Session();
        var key = Guid.NewGuid();
        w.Model.BeforeResponse = _ => throw new InvalidOperationException("Provider secret failure");
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("Fail"), key, w.Actor, default)
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(w.School, session.SessionId, new("Fail"), key, w.Actor, default)
        );
        Assert.That(w.Model.Calls, Is.EqualTo(1));
        var messages = await w.Service.Conversations.HistoryAsync(w.School, session.SessionId, 0, 1, w.Actor, default);
        Expect.Single(messages);
        Assert.That(
            await w.Service.Conversations.HistoryAsync(
                w.School,
                session.SessionId,
                messages[0].SequenceNo,
                1,
                w.Actor,
                default
            ),
            Is.Empty
        );
    }

    [Test]
    public async Task Every_run_records_the_prompt_version_it_was_answered_with()
    {
        var w = new TestWorld();
        w.Model.PromptVersion = "chat-prompt/under-test";
        var session = await w.Service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        await w.Service.Messages.SendAsync(w.School, session.SessionId, new("Hello"), Guid.NewGuid(), w.Actor, default);
        Assert.That(Expect.Single(w.Database.Rows<AssistantRun>()).PromptVersion, Is.EqualTo("chat-prompt/under-test"));
    }

    [Test]
    public async Task A_clock_that_steps_back_during_a_run_keeps_the_stored_time_order()
    {
        var w = new TestWorld();
        var session = await w.Service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        // The model call returns while the clock has been corrected two seconds backwards.
        w.Model.BeforeResponse = _ =>
        {
            w.Clock.AdjustTime(w.Clock.GetUtcNow().AddSeconds(-2));
            return Task.CompletedTask;
        };
        await w.Service.Messages.SendAsync(w.School, session.SessionId, new("Hello"), Guid.NewGuid(), w.Actor, default);
        var run = Expect.Single(w.Database.Rows<AssistantRun>());
        Assert.That(run.Status, Is.EqualTo(RunStatus.Completed));
        // The database enforces exactly this order (run_time_order); before the fix the request failed with MODEL_FAILURE.
        Assert.That(run.StartedAt >= run.CreatedAt, Is.True);
        Assert.That(run.FinishedAt >= run.StartedAt, Is.True);
    }
}
