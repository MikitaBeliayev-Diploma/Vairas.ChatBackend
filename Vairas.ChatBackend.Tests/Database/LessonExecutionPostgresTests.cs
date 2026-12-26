namespace Vairas.ChatBackend.Tests.Database;

[Category("Integration")]
public sealed class LessonExecutionPostgresTests : IntegrationTestBase
{
    [TestCase("Booking")]
    [TestCase("Rescheduling")]
    public async Task Native_guards_allow_exact_dispatch_after_completed_model_run_and_recover_archived_intent(
        string kind
    )
    {
        var w = new TestWorld();
        w.Settings.Current.ConfirmedLessonActionsEnabled = true;
        var dispatcher = new LessonDispatcherFixture { LoseResponse = true };
        var service = Database.Service(w, dispatcher);
        var session = await service.Conversations.CreateAsync(
            new(w.School, LessonActions.Profile),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var arguments =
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
                        reason = "Перенос занятия",
                    }
                );
        w.Model.Turns.Enqueue(
            new(
                null,
                [
                    new(
                        "preview",
                        kind == "Booking" ? "preview_lesson_booking" : "preview_lesson_rescheduling",
                        arguments
                    ),
                ]
            )
        );
        var reply = await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Prepare"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var preview = await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        dispatcher.Check = async action =>
            Assert.That((await service.Executions.AuthorizeAsync(new(action), default)).Allowed, Is.True);
        Assert.That(
            (
                await service.Executions.ExecuteAsync(
                    w.School,
                    preview.PreviewId,
                    new(preview.OperationId, preview.ArgumentsFingerprint, true),
                    preview.OperationId,
                    w.Actor,
                    default
                )
            ).Status,
            Is.EqualTo("Unknown")
        );
        await using var persistence = Database.Persistence();
        await using var scope = persistence.CreateAsyncScope();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditRepository>();
        Assert.That(
            (await audit.ListPendingExecutionsAsync(w.Clock.GetUtcNow().AddSeconds(-30), 50, default)).Any(x =>
                x.PreviewId == preview.PreviewId
            ),
            Is.True
        );
        await service.Conversations.ArchiveAsync(
            w.School,
            session.SessionId,
            new(session.Revision),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        w.Settings.Current.ConfirmedLessonActionsEnabled = false;
        w.Owners.Active = false;
        await service.Executions.ReconcileAsync(default);
        await using var db = ChatPostgres.Context(Database.Owner);
        await db.Database.OpenConnectionAsync();
        await ((Npgsql.NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var stored = await db.Set<ToolInvocation>().SingleAsync(i => i.Id == preview.PreviewId);
        Assert.That(stored.Status, Is.EqualTo(InvocationStatus.Succeeded));
        Assert.That(stored.RecoveryAfter, Is.Not.Null);
        Assert.That(dispatcher.Dispatches, Is.EqualTo(1));
        Assert.That(dispatcher.Recoveries, Is.EqualTo(1));
        Assert.That(
            (await audit.ListPendingExecutionsAsync(w.Clock.GetUtcNow(), 50, default)).Any(x =>
                x.PreviewId == preview.PreviewId
            ),
            Is.False
        );
    }

    [Test]
    public async Task A_clock_that_steps_back_before_execution_still_records_the_outcome()
    {
        // R.32: right after a container restart the process clock can be behind the stored preview time. The outcome of
        // the confirmed action must still be stored (finish time never before start), not fail the request with 500.
        var w = new TestWorld();
        w.Settings.Current.ConfirmedLessonActionsEnabled = true;
        var dispatcher = new LessonDispatcherFixture();
        var service = Database.Service(w, dispatcher);
        var session = await service.Conversations.CreateAsync(
            new(w.School, LessonActions.Profile),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        w.Model.Turns.Enqueue(new(null, [new("preview", "preview_lesson_booking", w.Booking())]));
        var reply = await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Prepare"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var preview = await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        dispatcher.Check = async action =>
            Assert.That((await service.Executions.AuthorizeAsync(new(action), default)).Allowed, Is.True);
        w.Clock.AdjustTime(w.Clock.GetUtcNow().AddSeconds(-20));
        Assert.That(
            (
                await service.Executions.ExecuteAsync(
                    w.School,
                    preview.PreviewId,
                    new(preview.OperationId, preview.ArgumentsFingerprint, true),
                    preview.OperationId,
                    w.Actor,
                    default
                )
            ).Status,
            Is.EqualTo("Committed")
        );
        await using var db = ChatPostgres.Context(Database.Owner);
        await db.Database.OpenConnectionAsync();
        await ((Npgsql.NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        var stored = await db.Set<ToolInvocation>().SingleAsync(i => i.Id == preview.PreviewId);
        Assert.That(stored.Status, Is.EqualTo(InvocationStatus.Succeeded));
        Assert.That(stored.FinishedAt >= stored.StartedAt, Is.True);
    }
}
