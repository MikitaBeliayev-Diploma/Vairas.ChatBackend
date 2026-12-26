namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class ActionPreviewServiceTests
{
    [Test]
    public async Task Confirmation_is_recorded_after_run_completion_but_never_dispatches()
    {
        var w = new TestWorld();
        var (session, preview) = await w.Preview();
        Assert.That(w.Database.Rows<AssistantRun>().Single().Status, Is.EqualTo(RunStatus.Completed));
        var body = new ApproveActionCommand(preview.OperationId, preview.ArgumentsFingerprint, true);
        var approval = await w.Service.Previews.ApproveAsync(
            w.School,
            preview.PreviewId,
            body,
            preview.OperationId,
            w.Actor,
            default
        );
        Assert.That(approval.ExecutionAllowed, Is.False);
        Assert.That(
            await w.Service.Previews.ApproveAsync(
                w.School,
                preview.PreviewId,
                body,
                preview.OperationId,
                w.Actor,
                default
            ),
            Is.EqualTo(approval)
        );
        Expect.Single(w.Database.Rows<ActionConfirmation>());
        Assert.That(w.Database.Rows<ToolInvocation>().Single().Status, Is.EqualTo(InvocationStatus.Confirmed));
        var query = new ConfirmationClaim(
            w.School,
            session.SessionId,
            preview.PreviewId,
            w.Actor.IdentityId,
            preview.OperationId,
            preview.ArgumentsFingerprint
        );
        var proof = await w.Service.Audit.FindConfirmationAsync(query, default);
        Assert.That(proof.Confirmed, Is.True);
        Assert.That(proof.ExecutionAllowed, Is.False);
        Assert.That(
            (
                await w.Service.Audit.FindConfirmationAsync(query with { IdentityId = Guid.NewGuid() }, default)
            ).Confirmed,
            Is.False
        );
        Assert.That(
            w.Database.Rows<ToolInvocation>()
                .Any(i => i.Status == InvocationStatus.Executing || i.Status == InvocationStatus.Succeeded),
            Is.False
        );
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Continue without executing"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
    }

    [TestCase("fingerprint")]
    [TestCase("operation")]
    [TestCase("declined")]
    [TestCase("expiry")]
    [TestCase("owner-change")]
    [TestCase("foreign-user")]
    public async Task Mismatched_or_stale_approval_never_creates_confirmation(string variant)
    {
        var w = new TestWorld();
        var (_, preview) = await w.Preview();
        var body = new ApproveActionCommand(preview.OperationId, preview.ArgumentsFingerprint, true);
        var actor = w.Actor;
        switch (variant)
        {
            case "fingerprint":
                body = body with { ArgumentsFingerprint = new string('f', 64) };
                break;
            case "operation":
                body = body with { OperationId = Guid.NewGuid() };
                break;
            case "declined":
                body = body with { Approved = false };
                break;
            case "expiry":
                w.Clock.AdjustTime(w.Clock.GetUtcNow().AddMinutes(6));
                break;
            case "owner-change":
                w.Owners.Revision++;
                break;
            case "foreign-user":
                actor = actor with { UserId = Guid.NewGuid() };
                break;
        }
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Previews.ApproveAsync(w.School, preview.PreviewId, body, preview.OperationId, actor, default)
        );
        Assert.That(w.Database.Rows<ActionConfirmation>(), Is.Empty);
    }

    [Test]
    public async Task Concurrent_approvals_have_one_immutable_winner()
    {
        var w = new TestWorld();
        var (_, preview) = await w.Preview();
        var request = new ApproveActionCommand(preview.OperationId, preview.ArgumentsFingerprint, true);
        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    w.Service.Previews.ApproveAsync(
                        w.School,
                        preview.PreviewId,
                        request,
                        preview.OperationId,
                        w.Actor,
                        default
                    )
                )
        );
        Expect.All(results, r => Assert.That(r, Is.EqualTo(results[0])));
        Expect.Single(w.Database.Rows<ActionConfirmation>());
    }

    [Test]
    public async Task New_preview_supersedes_old_confirmed_intent()
    {
        var w = new TestWorld();
        var (session, preview) = await w.Preview();
        await w.Service.Previews.ApproveAsync(
            w.School,
            preview.PreviewId,
            new(preview.OperationId, preview.ArgumentsFingerprint, true),
            preview.OperationId,
            w.Actor,
            default
        );
        w.Model.Turns.Enqueue(new(null, [new("new", "preview_lesson_booking", w.Booking())]));
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Different preview"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.That(
            w.Database.Rows<ToolInvocation>().Single(i => i.Id == preview.PreviewId).Status,
            Is.EqualTo(InvocationStatus.Cancelled)
        );
        Expect.Single(w.Database.Rows<ToolInvocation>(), i => i.Status == InvocationStatus.AwaitingConfirmation);
    }
}
