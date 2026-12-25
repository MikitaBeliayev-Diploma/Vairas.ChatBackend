using System.Text.Json;
using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Domain;
using Vairas.ChatBackend.Integrations;
using Xunit;
using ChatOptions = Vairas.ChatBackend.Business.ChatOptions;

namespace Vairas.ChatBackend.Tests;

/// <summary>
/// A time a person gives without naming a zone is the clock time of the school (defect of 2026-12-22: "09:00" was
/// booked as 09:00 UTC, 11:00 in Vilnius). The model reads and writes school time; the server converts in both
/// directions with the rules of the zone, so the days the clocks change are covered by code and not by wording.
/// In Europe/Vilnius the clocks go back on 2026-10-25 at 04:00 (01:00 UTC) and forward on 2027-03-28 at 03:00 (01:00 UTC).
/// </summary>
[Trait("Category", "Unit")]
public sealed class SchoolTimeTests
{
    private static readonly TimeZoneInfo Vilnius = SchoolTime.Zone("Europe/Vilnius");
    private static readonly TimeZoneInfo NewYork = SchoolTime.Zone("America/New_York");
    private static readonly Guid School = Guid.NewGuid();

    private sealed class Limits(ChatOptions value) : IOptionsMonitor<ChatOptions>
    {
        public ChatOptions CurrentValue { get; } = value;

        public ChatOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<ChatOptions, string?> listener) => null;
    }

    private static string Prompt(string timeZone, string utc) =>
        new PromptLibrary(Options.Create(new PromptOptions()), new Limits(new() { TimeZone = timeZone })).Compose(
            DateTimeOffset.Parse(utc)
        );

    private static DateTimeOffset Utc(string text) =>
        DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static JsonElement Lessons(string from, string to) =>
        ToolCatalog.Normalize("get_my_lessons", Wire.Element(new { from, to }), School, Vilnius);

    private static JsonElement Booking(string startsAt, string endsAt, TimeZoneInfo? zone) =>
        ToolCatalog.Normalize(
            "preview_lesson_booking",
            Wire.Element(
                new
                {
                    branchId = Guid.NewGuid(),
                    enrollmentId = Guid.NewGuid(),
                    studentId = Guid.NewGuid(),
                    teacherId = Guid.NewGuid(),
                    vehicleId = Guid.NewGuid(),
                    category = "B",
                    startsAt,
                    endsAt,
                }
            ),
            School,
            zone
        );

    private static DateTimeOffset Time(JsonElement arguments, string name) =>
        arguments.GetProperty(name).GetDateTimeOffset();

    [Theory]
    // Winter and summer.
    [InlineData("Europe/Vilnius", "2026-12-22T12:05:40Z", "now it is Tuesday, 2026-12-22T14:05 (UTC+02:00)")]
    [InlineData("Europe/Vilnius", "2026-06-15T12:05:00Z", "now it is Monday, 2026-06-15T15:05 (UTC+03:00)")]
    // Late evening UTC is already the next day at the school: "tomorrow" is counted from the school's day.
    [InlineData("Europe/Vilnius", "2026-12-22T22:30:00Z", "now it is Wednesday, 2026-12-23T00:30 (UTC+02:00)")]
    // The last minute of summer time and the first of winter time: the clock shows 03:xx twice.
    [InlineData("Europe/Vilnius", "2026-10-25T00:59:00Z", "now it is Sunday, 2026-10-25T03:59 (UTC+03:00)")]
    [InlineData("Europe/Vilnius", "2026-10-25T01:00:00Z", "now it is Sunday, 2026-10-25T03:00 (UTC+02:00)")]
    // The last minute of winter time and the first of summer time: the clock jumps from 02:59 to 04:00.
    [InlineData("Europe/Vilnius", "2027-03-28T00:59:00Z", "now it is Sunday, 2027-03-28T02:59 (UTC+02:00)")]
    [InlineData("Europe/Vilnius", "2027-03-28T01:00:00Z", "now it is Sunday, 2027-03-28T04:00 (UTC+03:00)")]
    // A school in another zone: west of UTC, the previous day, and an offset that is not a whole hour.
    [InlineData("America/New_York", "2026-12-23T03:10:00Z", "now it is Tuesday, 2026-12-22T22:10 (UTC-05:00)")]
    [InlineData("Asia/Kolkata", "2026-12-22T20:00:00Z", "now it is Wednesday, 2026-12-23T01:30 (UTC+05:30)")]
    public void The_prompt_states_the_time_zone_and_the_current_moment_on_the_school_clock(
        string timeZone,
        string utc,
        string expected
    )
    {
        var text = Prompt(timeZone, utc);
        Assert.Contains($"time zone {timeZone}; {expected}", text);
        // The same moment is the example of the form tool arguments take.
        Assert.Contains(
            $"(`{expected[(expected.IndexOf(", ", StringComparison.Ordinal) + 2)..expected.IndexOf(" (", StringComparison.Ordinal)]}`)",
            text
        );
    }

    [Fact]
    public void A_time_zone_the_host_does_not_know_stops_start_up_instead_of_guessing()
    {
        var validator = new ChatOptionsValidator();
        Assert.True(validator.Validate(null, new()).Succeeded);
        Assert.Equal("Europe/Vilnius", new ChatOptions().TimeZone);
        Assert.True(validator.Validate(null, new() { TimeZone = "America/New_York" }).Succeeded);
        foreach (var unknown in new[] { "", " ", "Europe/Atlantis", "FLE Standard Time", "+02:00" })
        {
            Assert.Contains("Chat:TimeZone", validator.Validate(null, new() { TimeZone = unknown }).FailureMessage);
        }

        Assert.Contains("Chat limits", validator.Validate(null, new() { MaxToolCalls = 5 }).FailureMessage);
        Assert.Equal(
            "SCHOOL_TIME_ZONE_INVALID",
            Business.ThrowsBusiness(() => SchoolTime.Zone("Europe/Atlantis")).Reason.Code
        );
    }

    [Fact]
    public void A_clock_time_without_a_zone_is_the_school_clock_in_winter_and_in_summer()
    {
        // The reported request: 29 December 2026 from 09:00 to 09:45 is 07:00–07:45 UTC, not 09:00 UTC.
        var winter = Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", Vilnius);
        Assert.Equal(Utc("2026-12-29T07:00:00Z"), Time(winter, "startsAt"));
        Assert.Equal(Utc("2026-12-29T07:45:00Z"), Time(winter, "endsAt"));
        // Owners take instants at offset zero, written in one exact form.
        Assert.Equal("2026-12-29T07:00:00.0000000+00:00", winter.GetProperty("startsAt").GetString());
        var summer = Booking("2027-06-15T09:00", "2027-06-15 09:45", Vilnius);
        Assert.Equal(Utc("2027-06-15T06:00:00Z"), Time(summer, "startsAt"));
        Assert.Equal(Utc("2027-06-15T06:45:00Z"), Time(summer, "endsAt"));
        // The same clock time at a school in another zone is another instant.
        Assert.Equal(
            Utc("2026-12-29T14:00:00Z"),
            Time(Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", NewYork), "startsAt")
        );
    }

    [Fact]
    public void A_time_that_names_its_zone_is_taken_as_written()
    {
        // "09:00 UTC" stays 09:00 UTC, and an offset is honoured whatever the school's zone is.
        var utc = Booking("2026-12-29T09:00:00Z", "2026-12-29T09:45:00Z", Vilnius);
        Assert.Equal(Utc("2026-12-29T09:00:00Z"), Time(utc, "startsAt"));
        var riga = Booking("2026-12-29T09:00:00+02:00", "2026-12-29T09:45:00.5+0200", NewYork);
        Assert.Equal(Utc("2026-12-29T07:00:00Z"), Time(riga, "startsAt"));
        Assert.Equal(Utc("2026-12-29T07:45:00.5Z"), Time(riga, "endsAt"));
        // Normalized arguments are normalized again on the way to the MCP server, without a zone: nothing moves.
        var again = ToolCatalog.Normalize(
            "preview_lesson_booking",
            Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", Vilnius),
            School
        );
        Assert.Equal(Utc("2026-12-29T07:00:00Z"), Time(again, "startsAt"));
        // Without a zone a bare clock time is UTC on every machine, whatever the machine's own time zone is.
        Assert.Equal(
            Utc("2026-12-29T09:00:00Z"),
            Time(Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", null), "startsAt")
        );
    }

    [Theory]
    [InlineData("29 December 2026 09:00")]
    [InlineData("12/29/2026 09:00")]
    [InlineData("2026-12-29T25:00:00")]
    [InlineData("2026-12-29T09:00:00 UTC")]
    [InlineData("09:00")]
    [InlineData("tomorrow")]
    [InlineData("")]
    [InlineData("2026-12-29T09:00:00+2")]
    public void A_date_time_in_any_other_form_is_refused_and_never_guessed(string value)
    {
        Assert.Equal(
            "INVALID_TOOL_ARGUMENTS",
            Business.ThrowsBusiness(() => Booking(value, "2026-12-29T09:45:00", Vilnius)).Reason.Code
        );
        Assert.Equal("INVALID_TOOL_ARGUMENTS", Business.ThrowsBusiness(() => Lessons(value, "2026-12-30")).Reason.Code);
    }

    [Fact]
    public void A_lesson_cannot_start_at_a_clock_time_the_change_of_clocks_skips_or_repeats()
    {
        // 2027-03-28: 03:00–03:59 does not exist; the minute before and the first minute after do.
        Assert.Equal(
            "SCHOOL_TIME_DOES_NOT_EXIST",
            Business.ThrowsBusiness(() => Booking("2027-03-28T03:00:00", "2027-03-28T04:30:00", Vilnius)).Reason.Code
        );
        Assert.Equal(
            "SCHOOL_TIME_DOES_NOT_EXIST",
            Business.ThrowsBusiness(() => Booking("2027-03-28T02:15:00", "2027-03-28T03:59:00", Vilnius)).Reason.Code
        );
        var around = Booking("2027-03-28T02:59:00", "2027-03-28T04:00:00", Vilnius);
        Assert.Equal(Utc("2027-03-28T00:59:00Z"), Time(around, "startsAt"));
        Assert.Equal(Utc("2027-03-28T01:00:00Z"), Time(around, "endsAt"));
        // 2026-10-25: 03:00–03:59 happens twice; 02:59 and 04:00 happen once.
        Assert.Equal(
            "SCHOOL_TIME_AMBIGUOUS",
            Business.ThrowsBusiness(() => Booking("2026-10-25T03:00:00", "2026-10-25T04:30:00", Vilnius)).Reason.Code
        );
        Assert.Equal(
            "SCHOOL_TIME_AMBIGUOUS",
            Business.ThrowsBusiness(() => Booking("2026-10-25T02:15:00", "2026-10-25T03:59:00", Vilnius)).Reason.Code
        );
        var across = Booking("2026-10-25T02:59:00", "2026-10-25T04:00:00", Vilnius);
        Assert.Equal(Utc("2026-10-24T23:59:00Z"), Time(across, "startsAt"));
        Assert.Equal(Utc("2026-10-25T02:00:00Z"), Time(across, "endsAt"));
        // With an offset the repeated hour is not ambiguous.
        var first = Booking("2026-10-25T03:15:00+03:00", "2026-10-25T03:15:00+02:00", Vilnius);
        Assert.Equal(Utc("2026-10-25T00:15:00Z"), Time(first, "startsAt"));
        Assert.Equal(Utc("2026-10-25T01:15:00Z"), Time(first, "endsAt"));
        // Ordinary lessons on both days, before and after the change.
        Assert.Equal(
            Utc("2026-10-25T07:00:00Z"),
            Time(Booking("2026-10-25T09:00:00", "2026-10-25T09:45:00", Vilnius), "startsAt")
        );
        Assert.Equal(
            Utc("2026-10-24T06:00:00Z"),
            Time(Booking("2026-10-24T09:00:00", "2026-10-24T09:45:00", Vilnius), "startsAt")
        );
        Assert.Equal(
            Utc("2027-03-28T06:00:00Z"),
            Time(Booking("2027-03-28T09:00:00", "2027-03-28T09:45:00", Vilnius), "startsAt")
        );
        Assert.Equal(
            Utc("2027-03-27T07:00:00Z"),
            Time(Booking("2027-03-27T09:00:00", "2027-03-27T09:45:00", Vilnius), "startsAt")
        );
    }

    [Fact]
    public void A_reading_window_covers_the_school_day_also_when_the_day_has_23_or_25_hours()
    {
        // "Tomorrow" asked on 22 December: the school's 23 December, a date alone meaning 00:00.
        var day = Lessons("2026-12-23", "2026-12-24T00:00:00");
        Assert.Equal(Utc("2026-12-22T22:00:00Z"), Time(day, "from"));
        Assert.Equal(Utc("2026-12-23T22:00:00Z"), Time(day, "to"));
        var longDay = Lessons("2026-10-25T00:00:00", "2026-10-26T00:00:00");
        Assert.Equal(Utc("2026-10-24T21:00:00Z"), Time(longDay, "from"));
        Assert.Equal(Utc("2026-10-25T22:00:00Z"), Time(longDay, "to"));
        Assert.Equal(TimeSpan.FromHours(25), Time(longDay, "to") - Time(longDay, "from"));
        var shortDay = Lessons("2027-03-28T00:00:00", "2027-03-29T00:00:00");
        Assert.Equal(TimeSpan.FromHours(23), Time(shortDay, "to") - Time(shortDay, "from"));
        // A window is not refused for a bound the clocks skip or repeat: it is read as standard time.
        Assert.Equal(Utc("2027-03-28T01:30:00Z"), Time(Lessons("2027-03-28T03:30:00", "2027-03-29"), "from"));
        Assert.Equal(Utc("2026-10-25T01:30:00Z"), Time(Lessons("2026-10-25T03:30:00", "2026-10-26"), "from"));
        // The limit of 31 days still applies to the converted window.
        Assert.Equal(
            "QUERY_WINDOW_EXCEEDED",
            Business.ThrowsBusiness(() => Lessons("2026-12-01", "2027-01-02")).Reason.Code
        );
    }

    [Fact]
    public void Instants_in_a_tool_result_are_shown_to_the_model_as_school_clock_time()
    {
        var lesson = Guid.NewGuid();
        var result = Wire.Element(
            new
            {
                schoolId = School,
                count = 2,
                complete = true,
                note = (string?)null,
                lessons = new object[]
                {
                    new
                    {
                        lessonId = lesson,
                        startsAt = "2026-12-29T07:00:00+00:00",
                        endsAt = "2026-12-29T07:45:00Z",
                        version = 3,
                        status = "Scheduled",
                    },
                    new
                    {
                        lessonId = lesson,
                        startsAt = "2027-06-15T06:00:00.0000000+00:00",
                        endsAt = "2027-06-15T09:45:00.25+03:00",
                        version = 1,
                        status = "Scheduled",
                    },
                },
                slots = new[] { "2026-12-29T22:30:00Z", "2026-10-25T00:15:00Z", "2026-10-25T01:15:00Z" },
                // Not instants: a calendar date, a clock time without a zone, an identifier, free text that mentions a time.
                startsOn = "2026-12-29",
                local = "2026-12-29T07:00:00",
                text = "Moved from 2026-12-29T07:00:00Z",
                fingerprint = new string('a', 64),
            }
        );
        var shown = SchoolTime.ForModel(Vilnius, result);
        var lessons = shown.GetProperty("lessons");
        Assert.Equal("2026-12-29T09:00:00", lessons[0].GetProperty("startsAt").GetString());
        Assert.Equal("2026-12-29T09:45:00", lessons[0].GetProperty("endsAt").GetString());
        Assert.Equal("2027-06-15T09:00:00", lessons[1].GetProperty("startsAt").GetString());
        Assert.Equal("2027-06-15T09:45:00.25", lessons[1].GetProperty("endsAt").GetString());
        // After midnight at the school it is the next day; inside the repeated hour the offset tells the two 03:15 apart.
        Assert.Equal(
            new[] { "2026-12-30T00:30:00", "2026-10-25T03:15:00+03:00", "2026-10-25T03:15:00+02:00" },
            shown.GetProperty("slots").EnumerateArray().Select(s => s.GetString()!).ToArray()
        );
        Assert.Equal("2026-12-29", shown.GetProperty("startsOn").GetString());
        Assert.Equal("2026-12-29T07:00:00", shown.GetProperty("local").GetString());
        Assert.Equal("Moved from 2026-12-29T07:00:00Z", shown.GetProperty("text").GetString());
        Assert.Equal(new string('a', 64), shown.GetProperty("fingerprint").GetString());
        Assert.Equal(School, shown.GetProperty("schoolId").GetGuid());
        Assert.Equal(lesson, lessons[0].GetProperty("lessonId").GetGuid());
        Assert.Equal(2, shown.GetProperty("count").GetInt32());
        Assert.True(shown.GetProperty("complete").GetBoolean());
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("note").ValueKind);
        Assert.Equal(3, lessons[0].GetProperty("version").GetInt32());
        // What the model writes back is the instant it was shown.
        Assert.Equal(
            Utc("2026-12-29T07:00:00Z"),
            SchoolTime.Instant(Vilnius, lessons[0].GetProperty("startsAt").GetString()!, exact: true)
        );
        Assert.Equal(
            Utc("2026-10-25T00:15:00Z"),
            SchoolTime.Instant(Vilnius, shown.GetProperty("slots")[1].GetString()!, exact: true)
        );
        // The result itself is untouched, and another school reads the same instants on its own clock.
        Assert.Equal("2026-12-29T07:00:00+00:00", result.GetProperty("lessons")[0].GetProperty("startsAt").GetString());
        Assert.Equal(
            "2026-12-29T02:00:00",
            SchoolTime.ForModel(NewYork, result).GetProperty("lessons")[0].GetProperty("startsAt").GetString()
        );
    }

    [Fact]
    public async Task A_booking_asked_for_at_nine_reaches_the_owner_and_the_confirmation_as_nine_at_the_school()
    {
        var w = new TestWorld();
        w.Clock.Now = Utc("2026-12-22T12:00:00Z");
        var session = await w.Session();
        var asked = new
        {
            branchId = Guid.NewGuid(),
            enrollmentId = Guid.NewGuid(),
            studentId = Guid.NewGuid(),
            teacherId = Guid.NewGuid(),
            vehicleId = Guid.NewGuid(),
            category = "B",
            startsAt = "2026-12-29T09:00:00",
            endsAt = "2026-12-29T09:45:00",
        };
        w.Model.Turns.Enqueue(new(null, [new("call", "preview_lesson_booking", Wire.Element(asked))]));
        w.Model.Turns.Enqueue(new("I prepared the lesson on 29 December, 09:00–09:45.", []));
        var reply = await w.Service.MessageAsync(
            w.School,
            session.SessionId,
            new("Book a lesson on 29 December 2026 from 09:00 to 09:45."),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        // The owner and the stored preview (what the confirmation card shows and the person approves) hold the instant.
        var owner = Assert.Single(w.Owners.Received);
        Assert.Equal("2026-12-29T07:00:00.0000000+00:00", owner.Arguments.GetProperty("startsAt").GetString());
        Assert.Equal("2026-12-29T07:45:00.0000000+00:00", owner.Arguments.GetProperty("endsAt").GetString());
        var preview = await w.Service.PreviewAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        Assert.Equal(Utc("2026-12-29T07:00:00Z"), Time(preview.Arguments, "startsAt"));
        Assert.Equal(Utc("2026-12-29T07:45:00Z"), Time(preview.Arguments, "endsAt"));
        Assert.Contains(
            "\"startsAt\":\"2026-12-29T07:00:00.0000000+00:00\"",
            Assert.Single(w.Store.Rows<ToolInvocation>()).CanonicalArguments
        );
        // The model is shown the prepared lesson on the school's clock, so its answer cannot quote a UTC hour.
        var shown = Assert.Single(w.Model.Prompts.Last(), m => m.Role == "tool").Text!;
        Assert.Contains("\"startsAt\":\"2026-12-29T09:00:00\"", shown);
        Assert.Contains("\"endsAt\":\"2026-12-29T09:45:00\"", shown);
        Assert.DoesNotContain("T07:", shown);
        // Exact confirmation still works on the stored instants: the digest is not affected by what the model was shown.
        var approval = await w.Service.ApproveAsync(
            w.School,
            preview.PreviewId,
            new(preview.OperationId, preview.ArgumentsFingerprint, true),
            preview.OperationId,
            w.Actor,
            default
        );
        Assert.Equal(preview.PreviewId, approval.PreviewId);
        Assert.Equal(InvocationStatus.Confirmed, Assert.Single(w.Store.Rows<ToolInvocation>()).Status);
        Assert.Equal(
            "2026-12-29T07:00:00.0000000+00:00",
            w.Owners.Received.Last().Arguments.GetProperty("startsAt").GetString()
        );
    }

    [Fact]
    public async Task Lessons_are_read_for_the_school_day_and_answered_on_the_school_clock()
    {
        var w = new TestWorld();
        w.Clock.Now = Utc("2026-12-22T12:00:00Z");
        var session = await w.Session();
        w.Owners.ReadResult = Wire.Element(
            new
            {
                lessons = new[]
                {
                    new
                    {
                        lessonId = Guid.NewGuid(),
                        version = 1,
                        startsAt = "2026-12-23T07:00:00+00:00",
                        endsAt = "2026-12-23T07:45:00+00:00",
                        status = "Scheduled",
                    },
                },
            }
        );
        w.Model.Turns.Enqueue(
            new(
                null,
                [
                    new(
                        "call",
                        "get_my_lessons",
                        Wire.Element(new { from = "2026-12-23T00:00:00", to = "2026-12-24T00:00:00" })
                    ),
                ]
            )
        );
        w.Model.Turns.Enqueue(new("Tomorrow you have one lesson, 09:00–09:45.", []));
        await w.Service.MessageAsync(
            w.School,
            session.SessionId,
            new("What lessons do I have tomorrow?"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var owner = Assert.Single(w.Owners.Received);
        Assert.Equal(Utc("2026-12-22T22:00:00Z"), Time(owner.Arguments, "from"));
        Assert.Equal(Utc("2026-12-23T22:00:00Z"), Time(owner.Arguments, "to"));
        var shown = Assert.Single(w.Model.Prompts.Last(), m => m.Role == "tool").Text!;
        Assert.Contains("\"startsAt\":\"2026-12-23T09:00:00\"", shown);
        Assert.Contains("\"endsAt\":\"2026-12-23T09:45:00\"", shown);
    }

    [Fact]
    public async Task A_move_to_a_clock_time_the_school_clock_skips_is_explained_and_recorded_as_a_refused_attempt()
    {
        var w = new TestWorld();
        w.Clock.Now = Utc("2027-03-10T12:00:00Z");
        w.Settings.Current.TimeZone = "America/New_York";
        var session = await w.Session();
        // New York: on 2027-03-14 the clock jumps from 02:00 to 03:00.
        var move = new
        {
            lessonId = Guid.NewGuid(),
            enrollmentId = Guid.NewGuid(),
            expectedVersion = 1,
            startsAt = "2027-03-14T02:30:00",
            endsAt = "2027-03-14T03:15:00",
            reason = "Asked for a later time",
        };
        w.Model.Turns.Enqueue(new(null, [new("skipped", "preview_lesson_rescheduling", Wire.Element(move))]));
        w.Model.Turns.Enqueue(
            new(
                null,
                [
                    new(
                        "valid",
                        "preview_lesson_rescheduling",
                        Wire.Element(move with { startsAt = "2027-03-14T15:00:00", endsAt = "2027-03-14T15:45:00" })
                    ),
                ]
            )
        );
        w.Model.Turns.Enqueue(new("I prepared the move to 15:00–15:45.", []));
        var reply = await w.Service.MessageAsync(
            w.School,
            session.SessionId,
            new("Move the lesson."),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.Contains("SCHOOL_TIME_DOES_NOT_EXIST", w.Model.Prompts[1].Single(m => m.Role == "tool").Text);
        var refused = Assert.Single(w.Store.Rows<ToolInvocation>(), t => t.Status == InvocationStatus.Rejected);
        Assert.Equal("SCHOOL_TIME_DOES_NOT_EXIST", refused.ErrorCode);
        // The second attempt is the school's 15:00 in summer time: 19:00 UTC.
        var owner = Assert.Single(w.Owners.Received);
        Assert.Equal(Utc("2027-03-14T19:00:00Z"), Time(owner.Arguments, "startsAt"));
        Assert.Equal(
            Utc("2027-03-14T19:00:00Z"),
            Time(
                (await w.Service.PreviewAsync(w.School, reply.PreviewId!.Value, w.Actor, default)).Arguments,
                "startsAt"
            )
        );
        Assert.Contains(
            "\"startsAt\":\"2027-03-14T15:00:00\"",
            w.Model.Prompts.Last().Last(m => m.Role == "tool").Text
        );
    }
}
