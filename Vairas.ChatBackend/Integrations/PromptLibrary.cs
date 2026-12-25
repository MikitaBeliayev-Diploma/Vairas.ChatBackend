using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using ChatOptions = Vairas.ChatBackend.Business.Options.ChatOptions;

namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Loads the system prompt from template files: one base template and one template per scenario
/// (reading, preparing a change, declining). Placeholders are filled from the limits the server enforces,
/// so the text can never promise more than the server allows, and from the school's wall clock, so the model
/// knows which day and which time zone "tomorrow at nine" refers to.
/// </summary>
public sealed partial class PromptLibrary : ISystemPrompt
{
    /// <summary>Order matters: the base rules come first, the scenarios follow.</summary>
    public static readonly string[] Templates =
    [
        "system.md",
        "scenario-read.md",
        "scenario-change.md",
        "scenario-refusal.md",
    ];

    /// <summary><c>todayUtc</c> is no longer used by the shipped templates; it stays for templates written before chat-prompt/4.</summary>
    public static readonly string[] Placeholders =
    [
        "schoolTimeZone",
        "schoolWeekday",
        "schoolNow",
        "schoolUtcOffset",
        "todayUtc",
        "maxToolCalls",
        "previewMinutes",
        "windowDays",
    ];
    private const int MaximumBytes = 16 * 1024;
    private readonly string text;
    private readonly IOptionsMonitor<ChatOptions> limits;

    public PromptLibrary(IOptions<PromptOptions> options, IOptionsMonitor<ChatOptions> limits)
    {
        Version = options.Value.Version;
        this.limits = limits;
        text = Load(options.Value) ?? throw new InvalidOperationException(Problem(options.Value));
    }

    public string Version { get; }

    public string Compose(DateTimeOffset now)
    {
        var chat = limits.CurrentValue;
        var zone = SchoolTime.Zone(chat.TimeZone);
        var school = TimeZoneInfo.ConvertTime(now, zone);
        var values = new Dictionary<string, string>
        {
            ["schoolTimeZone"] = chat.TimeZone,
            ["schoolWeekday"] = school.ToString("dddd", CultureInfo.InvariantCulture),
            // To the minute: the text stays the same for the model calls of one run, and it is the form tool arguments take.
            ["schoolNow"] = school.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
            ["schoolUtcOffset"] = SchoolTime.Offset(zone, now),
            ["todayUtc"] = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["maxToolCalls"] = chat.MaxToolCalls.ToString(CultureInfo.InvariantCulture),
            ["previewMinutes"] = Math.Max(1, chat.PreviewSeconds / 60).ToString(CultureInfo.InvariantCulture),
            ["windowDays"] = "31",
        };
        return Placeholder().Replace(text, match => values[match.Groups[1].Value]);
    }

    public static string Root(PromptOptions options) =>
        Path.IsPathRooted(options.Directory)
            ? options.Directory
            : Path.Combine(AppContext.BaseDirectory, options.Directory);

    /// <summary>Null when every template is present and well formed; otherwise the reason start-up must fail.</summary>
    public static string? Problem(PromptOptions options)
    {
        var root = Root(options);
        var total = 0L;
        foreach (var name in Templates)
        {
            var file = Path.Combine(root, name);
            if (!File.Exists(file))
            {
                return $"Prompt template '{name}' was not found in '{root}'.";
            }

            var content = File.ReadAllText(file);
            if (string.IsNullOrWhiteSpace(content))
            {
                return $"Prompt template '{name}' is empty.";
            }

            var unknown = Placeholder()
                .Matches(content)
                .Select(m => m.Groups[1].Value)
                .FirstOrDefault(p => !Placeholders.Contains(p));
            if (unknown is not null)
            {
                return $"Prompt template '{name}' uses the unknown placeholder '{{{{{unknown}}}}}'.";
            }

            if (
                content.Contains("{{", StringComparison.Ordinal)
                && Placeholder().Replace(content, "").Contains("{{", StringComparison.Ordinal)
            )
            {
                return $"Prompt template '{name}' has a malformed placeholder.";
            }

            total += System.Text.Encoding.UTF8.GetByteCount(content);
        }
        return total > MaximumBytes ? $"Prompt templates exceed {MaximumBytes} bytes." : null;
    }

    private static string? Load(PromptOptions options) =>
        Problem(options) is null
            ? string.Join("\n\n", Templates.Select(name => File.ReadAllText(Path.Combine(Root(options), name)).Trim()))
            : null;

    [GeneratedRegex(@"\{\{([A-Za-z]+)\}\}")]
    private static partial Regex Placeholder();
}
