namespace Vairas.ChatBackend.Domain.Tests.Constants;

/// <summary>
/// The codes of the reasons are stored with runs and tool calls and shown in the audit of the school, so the
/// vocabulary as a whole has rules of its own.
/// </summary>
[Category("Unit")]
public sealed partial class FailureReasonsTests
{
    private static readonly FailureReason[] Reasons = typeof(FailureReasons)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => field.GetValue(null))
        .OfType<FailureReason>()
        .ToArray();

    [Test]
    public void Every_field_of_the_vocabulary_is_a_reason()
    {
        var fields = typeof(FailureReasons).GetFields(BindingFlags.Public | BindingFlags.Static);

        Assert.Multiple(() =>
        {
            Assert.That(Reasons, Is.Not.Empty);
            Assert.That(fields, Has.Length.EqualTo(Reasons.Length));
        });
    }

    [Test]
    public void A_refusal_of_an_owner_keeps_the_code_of_the_owner()
    {
        var reason = FailureReasons.OfOwner("LESSON_SLOT_TAKEN");

        Assert.Multiple(() =>
        {
            Assert.That(reason.Code, Is.EqualTo("LESSON_SLOT_TAKEN"));
            Assert.That(reason.Message, Is.EqualTo("The service that owns the data refused the action."));
        });
    }

    [Test]
    public void A_failure_of_the_tool_server_keeps_its_code_and_reads_as_a_rejected_tool()
    {
        var reason = FailureReasons.OfToolServer("TOOL_TIMEOUT");

        Assert.Multiple(() =>
        {
            Assert.That(reason.Code, Is.EqualTo("TOOL_TIMEOUT"));
            Assert.That(reason.Message, Is.EqualTo(FailureReasons.McpToolRejected.Message));
        });
    }

    [Test]
    public void The_reason_of_a_closed_run_keeps_its_stored_code_and_reads_as_a_failed_run()
    {
        var reason = FailureReasons.OfClosedRun("RUN_TIMEOUT");

        Assert.Multiple(() =>
        {
            Assert.That(reason.Code, Is.EqualTo("RUN_TIMEOUT"));
            Assert.That(reason.Message, Is.EqualTo(FailureReasons.RunFailed.Message));
        });
    }

    [Test]
    public void No_two_reasons_share_a_code()
    {
        var repeated = Reasons
            .GroupBy(reason => reason.Code)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        Assert.That(repeated, Is.Empty);
    }

    [Test]
    public void Every_code_is_written_in_capitals_with_underscores()
    {
        var malformed = Reasons.Select(reason => reason.Code).Where(code => !CodeForm().IsMatch(code));

        Assert.That(malformed, Is.Empty);
    }

    [Test]
    public void Every_reason_has_a_sentence_a_person_can_read()
    {
        var unfinished = Reasons
            .Where(reason => string.IsNullOrWhiteSpace(reason.Message) || !reason.Message.EndsWith('.'))
            .Select(reason => reason.Code);

        Assert.That(unfinished, Is.Empty);
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]*$")]
    private static partial Regex CodeForm();
}
