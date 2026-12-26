namespace Vairas.ChatBackend.Domain.Tests.Entities;

[Category("Unit")]
public sealed class ToolInvocationTests
{
    private const string Code = "RUN_INTERRUPTED";

    private static readonly DateTimeOffset Created = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [TestCase(InvocationStatus.Succeeded)]
    [TestCase(InvocationStatus.Rejected)]
    [TestCase(InvocationStatus.Failed)]
    [TestCase(InvocationStatus.Expired)]
    [TestCase(InvocationStatus.Cancelled)]
    public void A_call_that_ended_is_finished_and_awaits_nothing(InvocationStatus status)
    {
        var call = new ToolInvocation { Status = status };

        Assert.Multiple(() =>
        {
            Assert.That(call.IsFinished, Is.True);
            Assert.That(call.AwaitsDecision, Is.False);
            Assert.That(call.IsUnderway, Is.False);
        });
    }

    [TestCase(InvocationStatus.AwaitingConfirmation)]
    [TestCase(InvocationStatus.Confirmed)]
    public void A_prepared_action_awaits_the_decision_of_a_person(InvocationStatus status)
    {
        var call = new ToolInvocation { Status = status };

        Assert.Multiple(() =>
        {
            Assert.That(call.AwaitsDecision, Is.True);
            Assert.That(call.IsFinished, Is.False);
            Assert.That(call.IsUnderway, Is.False);
        });
    }

    [TestCase(InvocationStatus.Executing)]
    [TestCase(InvocationStatus.Unknown)]
    public void A_call_sent_to_the_owner_is_underway_until_its_outcome_is_stored(InvocationStatus status)
    {
        var call = new ToolInvocation { Status = status };

        Assert.Multiple(() =>
        {
            Assert.That(call.IsUnderway, Is.True);
            Assert.That(call.IsFinished, Is.False);
            Assert.That(call.AwaitsDecision, Is.False);
        });
    }

    [Test]
    public void Starting_a_call_records_the_moment_and_never_before_it_was_created()
    {
        var onTime = Call(ToolEffect.Read, InvocationStatus.AwaitingConfirmation);
        var clockSteppedBack = Call(ToolEffect.Read, InvocationStatus.AwaitingConfirmation);

        onTime.Start(Created.AddSeconds(1));
        clockSteppedBack.Start(Created.AddSeconds(-1));

        Assert.Multiple(() =>
        {
            Assert.That(onTime.Status, Is.EqualTo(InvocationStatus.Executing));
            Assert.That(onTime.StartedAt, Is.EqualTo(Created.AddSeconds(1)));
            Assert.That(onTime.Revision, Is.EqualTo(2));
            Assert.That(clockSteppedBack.StartedAt, Is.EqualTo(Created));
        });
    }

    [Test]
    public void A_call_that_succeeded_is_finished_no_earlier_than_it_started()
    {
        var call = Call(ToolEffect.Read, InvocationStatus.AwaitingConfirmation);
        call.Start(Created.AddSeconds(2));

        call.Succeed(Created.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Succeeded));
            Assert.That(call.FinishedAt, Is.EqualTo(Created.AddSeconds(2)));
            Assert.That(call.ErrorCode, Is.Null);
            Assert.That(call.Revision, Is.EqualTo(3));
        });
    }

    [Test]
    public void A_rejected_call_keeps_the_code_of_the_refusal()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.AwaitingConfirmation);

        call.Reject("RESOURCE_UNAVAILABLE", Created.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Rejected));
            Assert.That(call.ErrorCode, Is.EqualTo("RESOURCE_UNAVAILABLE"));
            Assert.That(call.FinishedAt, Is.EqualTo(Created.AddSeconds(1)));
        });
    }

    [Test]
    public void A_cancelled_call_keeps_the_code_of_the_reason()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.AwaitingConfirmation);

        call.Cancel("SUPERSEDED", Created.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Cancelled));
            Assert.That(call.ErrorCode, Is.EqualTo("SUPERSEDED"));
            Assert.That(call.FinishedAt, Is.EqualTo(Created.AddSeconds(1)));
        });
    }

    [Test]
    public void An_action_nobody_confirmed_in_time_expires_without_an_error_code()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.AwaitingConfirmation);

        call.Expire(Created.AddMinutes(6));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Expired));
            Assert.That(call.ErrorCode, Is.Null);
            Assert.That(call.FinishedAt, Is.EqualTo(Created.AddMinutes(6)));
        });
    }

    [Test]
    public void Confirming_an_action_leaves_it_open()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.AwaitingConfirmation);

        call.Confirm();

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Confirmed));
            Assert.That(call.FinishedAt, Is.Null);
            Assert.That(call.Revision, Is.EqualTo(2));
        });
    }

    // What an interrupted answer does to each of its calls.
    [TestCase(ToolEffect.Write, InvocationStatus.Executing, InvocationStatus.Unknown)]
    [TestCase(ToolEffect.Write, InvocationStatus.AwaitingConfirmation, InvocationStatus.Cancelled)]
    [TestCase(ToolEffect.Write, InvocationStatus.Confirmed, InvocationStatus.Cancelled)]
    [TestCase(ToolEffect.Read, InvocationStatus.Executing, InvocationStatus.Failed)]
    [TestCase(ToolEffect.Read, InvocationStatus.AwaitingConfirmation, InvocationStatus.Failed)]
    public void An_interrupted_answer_closes_its_calls_but_never_an_action_already_sent(
        ToolEffect effect,
        InvocationStatus before,
        InvocationStatus after
    )
    {
        var call = Call(effect, before);

        call.Interrupt(Code, Created.AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(after));
            Assert.That(call.ErrorCode, Is.EqualTo(Code));
            Assert.That(
                call.FinishedAt,
                after == InvocationStatus.Unknown ? Is.Null : Is.EqualTo(Created.AddSeconds(5))
            );
            Assert.That(call.Revision, Is.EqualTo(2));
        });
    }

    // What closing the conversation does to each of its calls.
    [TestCase(ToolEffect.Write, InvocationStatus.Executing, InvocationStatus.Unknown)]
    [TestCase(ToolEffect.Write, InvocationStatus.AwaitingConfirmation, InvocationStatus.Cancelled)]
    [TestCase(ToolEffect.Write, InvocationStatus.Confirmed, InvocationStatus.Cancelled)]
    [TestCase(ToolEffect.Read, InvocationStatus.Executing, InvocationStatus.Failed)]
    [TestCase(ToolEffect.Read, InvocationStatus.AwaitingConfirmation, InvocationStatus.Cancelled)]
    public void A_closed_conversation_cancels_what_was_not_sent_and_keeps_a_sent_action_open(
        ToolEffect effect,
        InvocationStatus before,
        InvocationStatus after
    )
    {
        var call = Call(effect, before);

        call.Abandon(Code, Created.AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(after));
            Assert.That(call.ErrorCode, Is.EqualTo(Code));
            Assert.That(
                call.FinishedAt,
                after == InvocationStatus.Unknown ? Is.Null : Is.EqualTo(Created.AddSeconds(5))
            );
            Assert.That(call.Revision, Is.EqualTo(2));
        });
    }

    [Test]
    public void An_action_whose_outcome_is_unknown_is_not_touched_by_an_interruption_or_a_closed_conversation()
    {
        var interrupted = Call(ToolEffect.Write, InvocationStatus.Unknown);
        var abandoned = Call(ToolEffect.Write, InvocationStatus.Unknown);

        interrupted.Interrupt(Code, Created.AddSeconds(5));
        abandoned.Abandon(Code, Created.AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(interrupted.Status, Is.EqualTo(InvocationStatus.Unknown));
            Assert.That(interrupted.ErrorCode, Is.Null);
            Assert.That(interrupted.Revision, Is.EqualTo(1));
            Assert.That(abandoned.Status, Is.EqualTo(InvocationStatus.Unknown));
            Assert.That(abandoned.ErrorCode, Is.Null);
            Assert.That(abandoned.Revision, Is.EqualTo(1));
        });
    }

    [Test]
    public void The_answer_of_the_owner_is_stored_with_its_reference_and_summary()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.Confirmed);
        call.Start(Created.AddSeconds(1));

        call.RecordOutcome(
            InvocationStatus.Succeeded,
            "COMMITTED",
            "lesson-1",
            "{\"status\":\"Committed\"}",
            Created.AddSeconds(3)
        );

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Succeeded));
            Assert.That(call.ErrorCode, Is.EqualTo("COMMITTED"));
            Assert.That(call.ResultReference, Is.EqualTo("lesson-1"));
            Assert.That(call.ResultSummary, Is.EqualTo("{\"status\":\"Committed\"}"));
            Assert.That(call.FinishedAt, Is.EqualTo(Created.AddSeconds(3)));
            Assert.That(call.Revision, Is.EqualTo(3));
        });
    }

    [Test]
    public void An_outcome_that_is_still_unknown_leaves_the_action_open()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.Confirmed);
        call.Start(Created.AddSeconds(1));

        call.RecordOutcome(InvocationStatus.Unknown, "OUTCOME_UNKNOWN", null, "{}", Created.AddSeconds(3));

        Assert.Multiple(() =>
        {
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Unknown));
            Assert.That(call.FinishedAt, Is.Null);
            Assert.That(call.IsUnderway, Is.True);
        });
    }

    [Test]
    public void A_clock_that_stepped_back_does_not_store_an_outcome_before_the_call_started()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.Confirmed);
        call.Start(Created.AddSeconds(4));

        call.RecordOutcome(InvocationStatus.Rejected, "NOT_EXECUTED", null, "{}", Created.AddSeconds(2));

        Assert.That(call.FinishedAt, Is.EqualTo(Created.AddSeconds(4)));
    }

    [Test]
    public void Postponing_recovery_stores_the_next_moment_to_ask_the_owner()
    {
        var call = Call(ToolEffect.Write, InvocationStatus.Unknown);

        call.PostponeRecovery(Created.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(call.RecoveryAfter, Is.EqualTo(Created.AddMinutes(1)));
            Assert.That(call.Status, Is.EqualTo(InvocationStatus.Unknown));
            Assert.That(call.Revision, Is.EqualTo(2));
        });
    }

    private static ToolInvocation Call(ToolEffect effect, InvocationStatus status)
    {
        return new ToolInvocation
        {
            Id = Guid.NewGuid(),
            Effect = effect,
            Status = status,
            CreatedAt = Created,
        };
    }
}
