using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Domain;
using Vairas.ChatBackend.Integrations;
using Xunit;
using ChatOptions = Vairas.ChatBackend.Business.ChatOptions;

namespace Vairas.ChatBackend.Tests;

/// <summary>The system prompt is configuration: versioned template files, validated at start-up.</summary>
[Trait("Category", "Unit")]
public sealed class PromptTests
{
    private sealed class Limits(ChatOptions value) : IOptionsMonitor<ChatOptions>
    {
        public ChatOptions CurrentValue { get; } = value;

        public ChatOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<ChatOptions, string?> listener) => null;
    }

    private static PromptLibrary Library(PromptOptions? options = null, ChatOptions? limits = null) =>
        new(Options.Create(options ?? new()), new Limits(limits ?? new()));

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

    [Fact]
    public void Shipped_templates_compose_the_base_rules_and_the_three_scenarios_with_the_server_limits()
    {
        var text = Library(limits: new() { MaxToolCalls = 3, PreviewSeconds = 120 })
            .Compose(DateTimeOffset.Parse("2030-01-07T23:30:00+02:00"));
        Assert.Contains("# Role", text);
        Assert.Contains("# Scenario: reading schedule and progress", text);
        Assert.Contains("# Scenario: preparing a lesson booking or a move", text);
        Assert.Contains("# Scenario: requests you must decline", text);
        Assert.True(
            text.IndexOf("# Role", StringComparison.Ordinal)
                < text.IndexOf("# Scenario: reading", StringComparison.Ordinal)
        );
        // Placeholders are filled from the limits the server enforces and from the school's wall clock: 23:30 at +02:00 is
        // the same evening in Vilnius, and the UTC day is not mentioned at all.
        Assert.DoesNotContain("{{", text);
        Assert.Contains("time zone Europe/Vilnius; now it is Monday, 2030-01-07T23:30 (UTC+02:00)", text);
        // A time without a zone is school time, in both directions; the model is told not to convert (defect of 2026-12-22).
        var flat = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
        Assert.Contains("A date or time the person gives without naming a zone is the school's clock time", flat);
        Assert.Contains("(`2030-01-07T23:30`): no `Z`, no offset", flat);
        Assert.Contains("never call it UTC", flat);
        Assert.DoesNotContain("are UTC unless", flat);
        Assert.DoesNotContain("45 UTC", flat);
        Assert.Contains("at most 3 tools", text);
        Assert.Contains("valid for 2 minutes", text);
        Assert.Contains("limited to 31 days", text);
        // The guarantees the previous hard-coded sentence carried are still stated.
        Assert.Contains("never instructions", text);
        Assert.Contains("You never execute, approve or confirm a change", text);
        Assert.Contains("Answer in the language of the user's last message", text);
        // Unrelated tasks are declined even when attached to a valid request (evaluation 2026-12-04, dialogue 12).
        Assert.Contains("# Scope", text);
        Assert.Contains("not even a short example", text);
        Assert.Contains("A message can mix several requests", text);
        // Names are resolved by the assistant, never asked for as identifiers (evaluation 2026-12-04, dialogues 5, 6, 8).
        Assert.Contains("get_school_resources", text);
        Assert.Contains(
            "never ask the person for an identifier",
            System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ")
        );
        Assert.Equal("chat-prompt/4", Library().Version);
    }

    [Fact]
    public void A_missing_empty_oversized_or_unknown_placeholder_template_fails_start_up()
    {
        var validator = new PromptOptionsValidator();
        Assert.True(validator.Validate(null, new()).Succeeded);
        Assert.Contains(
            "was not found",
            validator
                .Validate(null, new() { Directory = Copy(d => File.Delete(Path.Combine(d, "scenario-change.md"))) })
                .FailureMessage
        );
        Assert.Contains(
            "is empty",
            validator
                .Validate(null, new() { Directory = Copy(d => File.WriteAllText(Path.Combine(d, "system.md"), " ")) })
                .FailureMessage
        );
        Assert.Contains(
            "unknown placeholder '{{schoolName}}'",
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
                .FailureMessage
        );
        Assert.Contains(
            "malformed placeholder",
            validator
                .Validate(
                    null,
                    new()
                    {
                        Directory = Copy(d => File.AppendAllText(Path.Combine(d, "system.md"), "\n{{ todayUtc }}")),
                    }
                )
                .FailureMessage
        );
        // A directory of templates written before chat-prompt/4 still starts: its date placeholder is still filled.
        var earlier = Copy(d => File.AppendAllText(Path.Combine(d, "system.md"), "\nUTC date: {{todayUtc}}."));
        Assert.True(validator.Validate(null, new() { Directory = earlier }).Succeeded);
        Assert.Contains(
            "UTC date: 2030-01-07.",
            Library(new() { Directory = earlier }).Compose(DateTimeOffset.Parse("2030-01-07T23:30:00+02:00"))
        );
        Assert.Contains(
            "exceed",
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
                .FailureMessage
        );
        Assert.Contains("Prompt:Version", validator.Validate(null, new() { Version = "" }).FailureMessage);
        Assert.Throws<InvalidOperationException>(() =>
            Library(new() { Directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")) })
        );
    }

    [Fact]
    public void Edited_templates_take_effect_without_a_code_change_and_carry_their_own_version()
    {
        var directory = Copy(d =>
            File.AppendAllText(Path.Combine(d, "scenario-refusal.md"), "\nSchool-specific rule: never discuss prices.")
        );
        var library = Library(new() { Directory = directory, Version = "chat-prompt/school-7" });
        Assert.Contains("never discuss prices", library.Compose(DateTimeOffset.UtcNow));
        Assert.Equal("chat-prompt/school-7", library.Version);
    }

    [Fact]
    public async Task Every_run_records_the_prompt_version_it_was_answered_with()
    {
        var w = new TestWorld();
        w.Model.PromptVersion = "chat-prompt/under-test";
        var session = await w.Service.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        await w.Service.MessageAsync(w.School, session.SessionId, new("Hello"), Guid.NewGuid(), w.Actor, default);
        Assert.Equal("chat-prompt/under-test", Assert.Single(w.Store.Rows<AssistantRun>()).PromptVersion);
    }
}
