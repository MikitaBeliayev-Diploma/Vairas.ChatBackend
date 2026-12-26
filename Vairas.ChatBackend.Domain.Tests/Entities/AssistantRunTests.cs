namespace Vairas.ChatBackend.Domain.Tests.Entities;

[Category("Unit")]
public sealed class AssistantRunTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [TestCase(RunStatus.Queued, true)]
    [TestCase(RunStatus.Running, true)]
    [TestCase(RunStatus.AwaitingConfirmation, true)]
    [TestCase(RunStatus.Completed, false)]
    [TestCase(RunStatus.Failed, false)]
    [TestCase(RunStatus.Cancelled, false)]
    public void A_run_is_active_until_it_is_closed(RunStatus status, bool active)
    {
        var run = new AssistantRun { Status = status };

        Assert.That(run.IsActive, Is.EqualTo(active));
    }

    [Test]
    public void Starting_a_run_records_the_moment_and_raises_its_revision()
    {
        var run = Queued();

        run.Start(Created.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(RunStatus.Running));
            Assert.That(run.StartedAt, Is.EqualTo(Created.AddSeconds(1)));
            Assert.That(run.Revision, Is.EqualTo(2));
        });
    }

    [Test]
    public void A_clock_that_stepped_back_does_not_start_a_run_before_it_was_created()
    {
        var run = Queued();

        run.Start(Created.AddSeconds(-2));

        Assert.That(run.StartedAt, Is.EqualTo(Created));
    }

    [Test]
    public void Completing_a_run_stores_the_answer_and_the_token_counts()
    {
        var run = Queued();
        var answer = Guid.NewGuid();
        run.Start(Created.AddSeconds(1));

        run.Complete(answer, 120, 45, Created.AddSeconds(4));

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(RunStatus.Completed));
            Assert.That(run.ResponseMessageId, Is.EqualTo(answer));
            Assert.That(run.InputTokens, Is.EqualTo(120));
            Assert.That(run.OutputTokens, Is.EqualTo(45));
            Assert.That(run.FinishedAt, Is.EqualTo(Created.AddSeconds(4)));
            Assert.That(run.ErrorCode, Is.Null);
            Assert.That(run.Revision, Is.EqualTo(3));
        });
    }

    [Test]
    public void A_run_completed_without_token_counts_stores_none()
    {
        var run = Queued();
        run.Start(Created);

        run.Complete(Guid.NewGuid(), null, null, Created.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(run.InputTokens, Is.Null);
            Assert.That(run.OutputTokens, Is.Null);
        });
    }

    [Test]
    public void A_clock_that_stepped_back_does_not_finish_a_run_before_it_started()
    {
        var run = Queued();
        run.Start(Created.AddSeconds(3));

        run.Complete(Guid.NewGuid(), 1, 1, Created.AddSeconds(1));

        Assert.That(run.FinishedAt, Is.EqualTo(Created.AddSeconds(3)));
    }

    [Test]
    public void A_failed_run_keeps_the_code_of_the_failure()
    {
        var run = Queued();
        run.Start(Created);

        run.Fail("MODEL_UNAVAILABLE", Created.AddSeconds(2));

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(RunStatus.Failed));
            Assert.That(run.ErrorCode, Is.EqualTo("MODEL_UNAVAILABLE"));
            Assert.That(run.FinishedAt, Is.EqualTo(Created.AddSeconds(2)));
            Assert.That(run.IsActive, Is.False);
            Assert.That(run.Revision, Is.EqualTo(3));
        });
    }

    [Test]
    public void A_run_cancelled_before_it_started_is_not_finished_before_it_was_created()
    {
        var run = Queued();

        run.Cancel("SESSION_ARCHIVED", Created.AddSeconds(-1));

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(RunStatus.Cancelled));
            Assert.That(run.ErrorCode, Is.EqualTo("SESSION_ARCHIVED"));
            Assert.That(run.StartedAt, Is.Null);
            Assert.That(run.FinishedAt, Is.EqualTo(Created));
            Assert.That(run.Revision, Is.EqualTo(2));
        });
    }

    private static AssistantRun Queued()
    {
        return new AssistantRun
        {
            Id = Guid.NewGuid(),
            Status = RunStatus.Queued,
            CreatedAt = Created,
        };
    }
}
