namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class ConversationServiceTests
{
    [Test]
    public async Task Session_cursor_keeps_rows_created_at_the_same_instant()
    {
        var w = new TestWorld();
        var created = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => w.Session()));
        var first = await w.Service.Conversations.ListAsync(w.School, null, 2, w.Actor, default);
        var next = await w.Service.Conversations.ListAsync(
            w.School,
            first[^1].CreatedAt,
            2,
            w.Actor,
            default,
            first[^1].SessionId
        );
        Assert.That(first.Concat(next).Select(s => s.SessionId).Distinct().Count(), Is.EqualTo(3));
        Assert.That(
            first.Concat(next).Select(s => s.SessionId).Order(),
            Is.EqualTo(created.Select(s => s.SessionId).Order())
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Conversations.ListAsync(w.School, w.Clock.GetUtcNow(), 2, w.Actor, default)
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Conversations.ListAsync(w.School, null, 2, w.Actor, default, Guid.NewGuid())
        );
    }

    [Test]
    public async Task A_key_that_opened_a_conversation_in_another_school_is_refused()
    {
        var w = new TestWorld();
        var key = Guid.NewGuid();
        await w.Service.Conversations.CreateAsync(new(w.School), key, w.Actor, default);
        var error = await Expect.ThrowsAsync<ConflictException>(() =>
            w.Service.Conversations.CreateAsync(new(Guid.NewGuid()), key, w.Actor, default)
        );
        Assert.That(error.Reason, Is.EqualTo(FailureReasons.IdempotencyKeyReused));
        Assert.That(w.Database.Rows<Conversation>().Count, Is.EqualTo(1));
    }

    [Test]
    public async Task A_key_that_archived_a_conversation_in_another_school_is_refused()
    {
        var w = new TestWorld();
        var otherSchool = Guid.NewGuid();
        var first = await w.Session();
        var second = await w.Service.Conversations.CreateAsync(new(otherSchool), Guid.NewGuid(), w.Actor, default);
        var key = Guid.NewGuid();
        await w.Service.Conversations.ArchiveAsync(
            w.School,
            first.SessionId,
            new(first.Revision),
            key,
            w.Actor,
            default
        );
        var error = await Expect.ThrowsAsync<ConflictException>(() =>
            w.Service.Conversations.ArchiveAsync(
                otherSchool,
                second.SessionId,
                new(second.Revision),
                key,
                w.Actor,
                default
            )
        );
        Assert.That(error.Reason, Is.EqualTo(FailureReasons.IdempotencyKeyReused));
        Assert.That(w.Database.Rows<Conversation>().Count(c => c.Status == ConversationStatus.Archived), Is.EqualTo(1));
    }

    [Test]
    public async Task Archive_is_terminal_and_cancels_unexecuted_preview()
    {
        var w = new TestWorld();
        var (session, preview) = await w.Preview();
        var operation = Guid.NewGuid();
        var archived = await w.Service.Conversations.ArchiveAsync(
            w.School,
            session.SessionId,
            new(session.Revision),
            operation,
            w.Actor,
            default
        );
        Assert.That(archived.Status, Is.EqualTo("Archived"));
        Assert.That(w.Database.Rows<ToolInvocation>().Single().Status, Is.EqualTo(InvocationStatus.Cancelled));
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Messages.SendAsync(
                w.School,
                session.SessionId,
                new("No reopen"),
                Guid.NewGuid(),
                w.Actor,
                default
            )
        );
        Assert.That(
            await w.Service.Conversations.ArchiveAsync(
                w.School,
                session.SessionId,
                new(session.Revision),
                operation,
                w.Actor,
                default
            ),
            Is.EqualTo(archived)
        );
        await Expect.ThrowsBusinessAsync(() =>
            w.Service.Conversations.ArchiveAsync(
                w.School,
                session.SessionId,
                new(session.Revision),
                Guid.NewGuid(),
                w.Actor,
                default
            )
        );
    }
}
