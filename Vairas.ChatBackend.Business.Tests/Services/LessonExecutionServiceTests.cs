namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class LessonExecutionServiceTests
{
    private static async Task<(
        TestWorld World,
        ChatServices Service,
        LessonDispatcherFixture Dispatcher,
        PreviewDto Preview
    )> Prepare(string kind = "Booking")
    {
        var w = new TestWorld();
        w.Settings.Current.ConfirmedLessonActionsEnabled = true;
        var dispatcher = new LessonDispatcherFixture();
        var service = w.WithDispatcher(dispatcher);
        var session = await service.Conversations.CreateAsync(
            new(w.School, LessonActions.Profile),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var args =
            kind == "Booking"
                ? w.Booking()
                : Wire.Element(
                    new
                    {
                        lessonId = Guid.NewGuid(),
                        enrollmentId = Guid.NewGuid(),
                        expectedVersion = 1,
                        startsAt = w.Clock.GetUtcNow().AddDays(1),
                        endsAt = w.Clock.GetUtcNow().AddDays(1).AddMinutes(45),
                        reason = "Изменение времени",
                    }
                );
        w.Model.Turns.Enqueue(
            new(
                null,
                [new("preview", kind == "Booking" ? "preview_lesson_booking" : "preview_lesson_rescheduling", args)]
            )
        );
        var reply = await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Prepare exact action"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var preview = await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        dispatcher.Check = async action =>
            Assert.That((await service.Executions.AuthorizeAsync(new(action), default)).Allowed, Is.True);
        return (w, service, dispatcher, preview);
    }

    [TestCase("Booking")]
    [TestCase("Rescheduling")]
    public async Task Exact_human_action_dispatches_once_and_replays_owner_receipt(string kind)
    {
        var (w, s, d, p) = await Prepare(kind);
        var approval = new ApproveActionCommand(p.OperationId, p.ArgumentsFingerprint, true);
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    s.Executions.ExecuteAsync(w.School, p.PreviewId, approval, p.OperationId, w.Actor, default)
                )
        );
        var receipt = await s.Executions.GetAsync(w.School, p.PreviewId, w.Actor, default);
        Assert.That(receipt.Status, Is.EqualTo("Committed"));
        Assert.That(d.Dispatches, Is.EqualTo(1));
        Expect.All(results, r => Assert.That(r.OperationId, Is.EqualTo(p.OperationId)));
        Expect.Single(w.Database.Rows<ActionConfirmation>());
        Assert.That(w.Database.Rows<ToolInvocation>().Single().Status, Is.EqualTo(InvocationStatus.Succeeded));
        Assert.That(
            await s.Executions.ExecuteAsync(w.School, p.PreviewId, approval, p.OperationId, w.Actor, default),
            Is.EqualTo(receipt)
        );
        Assert.That(w.Model.Calls, Is.EqualTo(2));
        Expect.All(w.Model.Prompts, prompt =>
            Assert.That(prompt.Any(m => m.Calls?.Any(c => c.Name.StartsWith("create_")) == true), Is.False)
        );
    }

    [TestCase("digest")]
    [TestCase("operation")]
    [TestCase("session")]
    [TestCase("stale")]
    [TestCase("expired")]
    [TestCase("disabled")]
    [TestCase("denied")]
    public async Task Invalid_consent_never_dispatches(string variant)
    {
        var (w, s, d, p) = await Prepare();
        var actor = w.Actor;
        var approval = new ApproveActionCommand(p.OperationId, p.ArgumentsFingerprint, true);
        switch (variant)
        {
            case "digest":
                approval = approval with { ArgumentsFingerprint = new('b', 64) };
                break;
            case "operation":
                approval = approval with { OperationId = Guid.NewGuid() };
                break;
            case "session":
                actor = actor with { SessionId = Guid.NewGuid() };
                break;
            case "stale":
                w.Owners.Revision++;
                break;
            case "expired":
                w.Clock.AdjustTime(w.Clock.GetUtcNow().AddMinutes(6));
                break;
            case "disabled":
                w.Settings.Current.ConfirmedLessonActionsEnabled = false;
                break;
            case "denied":
                w.Owners.Allowed = false;
                break;
        }
        await Expect.ThrowsBusinessAsync(() =>
            s.Executions.ExecuteAsync(w.School, p.PreviewId, approval, p.OperationId, actor, default)
        );
        Assert.That(d.Dispatches, Is.EqualTo(0));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Lost_response_or_failed_send_is_unknown_until_owner_recovery_even_after_archive(bool committed)
    {
        var (w, s, d, p) = await Prepare();
        d.LoseResponse = committed;
        d.ThrowBeforeCommit = !committed;
        var approval = new ApproveActionCommand(p.OperationId, p.ArgumentsFingerprint, true);
        Assert.That(
            (await s.Executions.ExecuteAsync(w.School, p.PreviewId, approval, p.OperationId, w.Actor, default)).Status,
            Is.EqualTo("Unknown")
        );
        var conversation = w.Database.Rows<Conversation>().Single();
        await s.Conversations.ArchiveAsync(
            w.School,
            conversation.Id,
            new(conversation.Revision),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.That(w.Database.Rows<ToolInvocation>().Single().Status, Is.EqualTo(InvocationStatus.Unknown));
        w.Owners.Active = false;
        w.Settings.Current.ConfirmedLessonActionsEnabled = false;
        await s.Executions.ReconcileAsync(default);
        Assert.That(
            w.Database.Rows<ToolInvocation>().Single().Status,
            Is.EqualTo(committed ? InvocationStatus.Succeeded : InvocationStatus.Rejected)
        );
        Assert.That(d.Dispatches, Is.EqualTo(1));
        Assert.That(d.Recoveries, Is.EqualTo(1));
        await Expect.ThrowsBusinessAsync(() => s.Executions.GetAsync(w.School, p.PreviewId, w.Actor, default));
    }

    [Test]
    public async Task Record_only_profile_cannot_be_upgraded_by_confirmation_or_execution()
    {
        var w = new TestWorld();
        var (_, p) = await w.Preview();
        await w.Service.Previews.ApproveAsync(
            w.School,
            p.PreviewId,
            new(p.OperationId, p.ArgumentsFingerprint, true),
            p.OperationId,
            w.Actor,
            default
        );
        var error = await Expect.ThrowsBusinessAsync(() =>
            w.Service.Executions.ExecuteAsync(
                w.School,
                p.PreviewId,
                new(p.OperationId, p.ArgumentsFingerprint, true),
                p.OperationId,
                w.Actor,
                default
            )
        );
        Assert.That(error.Reason.Code, Is.EqualTo("PREVIEW_ONLY"));
    }

    [Test]
    public async Task Authorization_is_bound_to_the_actual_payload_and_expires_only_for_new_execution()
    {
        var (w, s, d, p) = await Prepare();
        d.LoseResponse = true;
        await s.Executions.ExecuteAsync(
            w.School,
            p.PreviewId,
            new(p.OperationId, p.ArgumentsFingerprint, true),
            p.OperationId,
            w.Actor,
            default
        );
        var action = d.Action!;
        await Expect.ThrowsAsync<InvalidOperationException>(() =>
            s.Executions.AuthorizeAsync(
                new(action with { Arguments = Wire.Element(new { schoolId = w.School }) }),
                default
            )
        );
        Assert.That(
            (
                await s.Executions.AuthorizeAsync(
                    new(action with { Binding = action.Binding with { UserId = Guid.NewGuid() } }),
                    default
                )
            ).Allowed,
            Is.False
        );
        w.Clock.AdjustTime(w.Clock.GetUtcNow().AddMinutes(6));
        Assert.That((await s.Executions.AuthorizeAsync(new(action), default)).Allowed, Is.False);
        Assert.That((await s.Executions.AuthorizeAsync(new(action, true), default)).Allowed, Is.True);
    }
}
