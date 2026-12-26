namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class AuditServiceTests
{
    [Test]
    public async Task Audit_does_not_grant_history_and_contains_no_arguments_or_text()
    {
        var w = new TestWorld();
        var (session, _) = await w.Preview();
        var admin = w.Actor with { UserId = Guid.NewGuid() };
        var audit = await w.Service.Audit.ListAsync(w.School, 50, admin, default);
        var entry = Expect.Single(audit);
        // US-020: the requesting user, the channel and the exact request fingerprint are named; nothing was confirmed yet.
        Assert.That(entry.ActorUserId, Is.EqualTo(w.Actor.UserId));
        Assert.That(entry.Channel, Is.EqualTo("MCP"));
        Assert.That(entry.RequestDigest!.Length, Is.EqualTo(64));
        Assert.That(entry.ConfirmedByUserId, Is.Null);
        Assert.That(entry.ConfirmedAt, Is.Null);
        Assert.That(entry.Outcome, Is.EqualTo("AwaitingConfirmation"));
        // AC-052: the audit narrows to one outcome, one tool, one attempt, or the page before a moment.
        Expect.Single(
            await w.Service.Audit.ListAsync(
                w.School,
                50,
                admin,
                default,
                new(Outcome: "AwaitingConfirmation", Tool: entry.Tool, OperationId: entry.OperationId)
            )
        );
        Assert.That(await w.Service.Audit.ListAsync(w.School, 50, admin, default, new(Outcome: "Rejected")), Is.Empty);
        Assert.That(
            await w.Service.Audit.ListAsync(w.School, 50, admin, default, new(OperationId: Guid.NewGuid())),
            Is.Empty
        );
        Assert.That(
            await w.Service.Audit.ListAsync(w.School, 50, admin, default, new(Before: entry.RequestedAt)),
            Is.Empty
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Audit.ListAsync(w.School, 50, admin, default, new(Outcome: "anything"))
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Conversations.HistoryAsync(w.School, session.SessionId, 0, 50, admin, default)
        );
        w.Owners.CanAudit = false;
        await Expect.ThrowsBusinessAsync(() => w.Service.Audit.ListAsync(w.School, 50, admin, default));
    }
}
