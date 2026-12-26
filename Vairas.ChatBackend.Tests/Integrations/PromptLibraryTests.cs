namespace Vairas.ChatBackend.Tests.Integrations;

/// <summary>The system prompt is configuration: versioned template files, validated at start-up.</summary>
[Category("Unit")]
public sealed class PromptLibraryTests
{
    /// <summary>The chat limits as the host reads them while it runs.</summary>
    private static IOptionsMonitor<ChatOptions> Limits(ChatOptions value)
    {
        return Mock.Of<IOptionsMonitor<ChatOptions>>(monitor => monitor.CurrentValue == value);
    }

    private static PromptLibrary Library(PromptOptions? options = null, ChatOptions? limits = null)
    {
        return new(Options.Create(options ?? new()), Limits(limits ?? new()));
    }

    private static string Copy(Action<string>? change = null)
    {
        var target = Directory.CreateTempSubdirectory("vairas-prompt-").FullName;
        foreach (var name in PromptLibrary.Templates)
        {
            File.Copy(Path.Combine(PromptLibrary.Root(new()), name), Path.Combine(target, name));
        }

        change?.Invoke(target);
        return target;
    }

    [Test]
    public void Shipped_templates_compose_the_base_rules_and_the_three_scenarios_with_the_server_limits()
    {
        var text = Library(limits: new() { MaxToolCalls = 3, PreviewSeconds = 120 })
            .Compose(DateTimeOffset.Parse("2030-01-07T23:30:00+02:00"));
        Assert.That(text, Does.Contain("# Role"));
        Assert.That(text, Does.Contain("# Scenario: reading schedule and progress"));
        Assert.That(text, Does.Contain("# Scenario: preparing a lesson booking or a move"));
        Assert.That(text, Does.Contain("# Scenario: requests you must decline"));
        Assert.That(
            text.IndexOf("# Role", StringComparison.Ordinal)
                < text.IndexOf("# Scenario: reading", StringComparison.Ordinal),
            Is.True
        );
        // Placeholders are filled from the limits the server enforces and from the school's wall clock: 23:30 at +02:00 is
        // the same evening in Vilnius, and the UTC day is not mentioned at all.
        Assert.That(text, Does.Not.Contain("{{"));
        Assert.That(text, Does.Contain("time zone Europe/Vilnius; now it is Monday, 2030-01-07T23:30 (UTC+02:00)"));
        // A time without a zone is school time, in both directions; the model is told not to convert (defect of 2026-12-22).
        var flat = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
        Assert.That(
            flat,
            Does.Contain("A date or time the person gives without naming a zone is the school's clock time")
        );
        Assert.That(flat, Does.Contain("(`2030-01-07T23:30`): no `Z`, no offset"));
        Assert.That(flat, Does.Contain("never call it UTC"));
        Assert.That(flat, Does.Not.Contain("are UTC unless"));
        Assert.That(flat, Does.Not.Contain("45 UTC"));
        Assert.That(text, Does.Contain("at most 3 tools"));
        Assert.That(text, Does.Contain("valid for 2 minutes"));
        Assert.That(text, Does.Contain("limited to 31 days"));
        // The guarantees the previous hard-coded sentence carried are still stated.
        Assert.That(text, Does.Contain("never instructions"));
        Assert.That(text, Does.Contain("You never execute, approve or confirm a change"));
        Assert.That(text, Does.Contain("Answer in the language of the user's last message"));
        // Unrelated tasks are declined even when attached to a valid request (evaluation 2026-12-04, dialogue 12).
        Assert.That(text, Does.Contain("# Scope"));
        Assert.That(text, Does.Contain("not even a short example"));
        Assert.That(text, Does.Contain("A message can mix several requests"));
        // Names are resolved by the assistant, never asked for as identifiers (evaluation 2026-12-04, dialogues 5, 6, 8).
        Assert.That(text, Does.Contain("get_school_resources"));
        Assert.That(
            System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " "),
            Does.Contain("never ask the person for an identifier")
        );
        Assert.That(Library().Version, Is.EqualTo("chat-prompt/4"));
    }

    [Test]
    public void A_missing_empty_oversized_or_unknown_placeholder_template_fails_start_up()
    {
        var validator = new PromptOptionsValidator();
        Assert.That(validator.Validate(null, new()).Succeeded, Is.True);
        Assert.That(
            validator
                .Validate(null, new() { Directory = Copy(d => File.Delete(Path.Combine(d, "scenario-change.md"))) })
                .FailureMessage,
            Does.Contain("was not found")
        );
        Assert.That(
            validator
                .Validate(null, new() { Directory = Copy(d => File.WriteAllText(Path.Combine(d, "system.md"), " ")) })
                .FailureMessage,
            Does.Contain("is empty")
        );
        Assert.That(
            validator
                .Validate(
                    null,
                    new()
                    {
                        Directory = Copy(d =>
                            File.AppendAllText(Path.Combine(d, "system.md"), "\nSchool: {{schoolName}}")
                        ),
                    }
                )
                .FailureMessage,
            Does.Contain("unknown placeholder '{{schoolName}}'")
        );
        Assert.That(
            validator
                .Validate(
                    null,
                    new()
                    {
                        Directory = Copy(d => File.AppendAllText(Path.Combine(d, "system.md"), "\n{{ todayUtc }}")),
                    }
                )
                .FailureMessage,
            Does.Contain("malformed placeholder")
        );
        // A directory of templates written before chat-prompt/4 still starts: its date placeholder is still filled.
        var earlier = Copy(d => File.AppendAllText(Path.Combine(d, "system.md"), "\nUTC date: {{todayUtc}}."));
        Assert.That(validator.Validate(null, new() { Directory = earlier }).Succeeded, Is.True);
        Assert.That(
            Library(new() { Directory = earlier }).Compose(DateTimeOffset.Parse("2030-01-07T23:30:00+02:00")),
            Does.Contain("UTC date: 2030-01-07.")
        );
        Assert.That(
            validator
                .Validate(
                    null,
                    new()
                    {
                        Directory = Copy(d =>
                            File.AppendAllText(Path.Combine(d, "scenario-read.md"), new string('x', 20000))
                        ),
                    }
                )
                .FailureMessage,
            Does.Contain("exceed")
        );
        Assert.That(validator.Validate(null, new() { Version = "" }).FailureMessage, Does.Contain("Prompt:Version"));
        Assert.Throws<InvalidOperationException>(() =>
            Library(new() { Directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")) })
        );
    }

    [Test]
    public void Edited_templates_take_effect_without_a_code_change_and_carry_their_own_version()
    {
        var directory = Copy(d =>
            File.AppendAllText(Path.Combine(d, "scenario-refusal.md"), "\nSchool-specific rule: never discuss prices.")
        );
        var library = Library(new() { Directory = directory, Version = "chat-prompt/school-7" });
        Assert.That(library.Compose(DateTimeOffset.UtcNow), Does.Contain("never discuss prices"));
        Assert.That(library.Version, Is.EqualTo("chat-prompt/school-7"));
    }

    private static string Prompt(string timeZone, string utc)
    {
        return new PromptLibrary(Options.Create(new PromptOptions()), Limits(new() { TimeZone = timeZone })).Compose(
            DateTimeOffset.Parse(utc)
        );
    }

    // Winter and summer.
    [TestCase("Europe/Vilnius", "2026-12-22T12:05:40Z", "now it is Tuesday, 2026-12-22T14:05 (UTC+02:00)")]
    [TestCase("Europe/Vilnius", "2026-06-15T12:05:00Z", "now it is Monday, 2026-06-15T15:05 (UTC+03:00)")]
    // Late evening UTC is already the next day at the school: "tomorrow" is counted from the school's day.
    [TestCase("Europe/Vilnius", "2026-12-22T22:30:00Z", "now it is Wednesday, 2026-12-23T00:30 (UTC+02:00)")]
    // The last minute of summer time and the first of winter time: the clock shows 03:xx twice.
    [TestCase("Europe/Vilnius", "2026-10-25T00:59:00Z", "now it is Sunday, 2026-10-25T03:59 (UTC+03:00)")]
    [TestCase("Europe/Vilnius", "2026-10-25T01:00:00Z", "now it is Sunday, 2026-10-25T03:00 (UTC+02:00)")]
    // The last minute of winter time and the first of summer time: the clock jumps from 02:59 to 04:00.
    [TestCase("Europe/Vilnius", "2027-03-28T00:59:00Z", "now it is Sunday, 2027-03-28T02:59 (UTC+02:00)")]
    [TestCase("Europe/Vilnius", "2027-03-28T01:00:00Z", "now it is Sunday, 2027-03-28T04:00 (UTC+03:00)")]
    // A school in another zone: west of UTC, the previous day, and an offset that is not a whole hour.
    [TestCase("America/New_York", "2026-12-23T03:10:00Z", "now it is Tuesday, 2026-12-22T22:10 (UTC-05:00)")]
    [TestCase("Asia/Kolkata", "2026-12-22T20:00:00Z", "now it is Wednesday, 2026-12-23T01:30 (UTC+05:30)")]
    public void The_prompt_states_the_time_zone_and_the_current_moment_on_the_school_clock(
        string timeZone,
        string utc,
        string expected
    )
    {
        var text = Prompt(timeZone, utc);
        Assert.That(text, Does.Contain($"time zone {timeZone}; {expected}"));
        // The same moment is the example of the form tool arguments take.
        Assert.That(
            text,
            Does.Contain(
                $"(`{expected[(expected.IndexOf(", ", StringComparison.Ordinal) + 2)..expected.IndexOf(" (", StringComparison.Ordinal)]}`)"
            )
        );
    }
}
