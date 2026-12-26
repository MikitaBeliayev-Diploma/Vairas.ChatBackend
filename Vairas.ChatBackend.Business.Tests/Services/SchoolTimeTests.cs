namespace Vairas.ChatBackend.Business.Tests.Services;

/// <summary>
/// A time a person gives without naming a zone is the clock time of the school (defect of 2026-12-22: "09:00" was
/// booked as 09:00 UTC, 11:00 in Vilnius). The model reads and writes school time; the server converts in both
/// directions with the rules of the zone, so the days the clocks change are covered by code and not by wording.
/// In Europe/Vilnius the clocks go back on 2026-10-25 at 04:00 (01:00 UTC) and forward on 2027-03-28 at 03:00 (01:00 UTC).
/// </summary>
[Category("Unit")]
public sealed class SchoolTimeTests
{
    private static readonly TimeZoneInfo Vilnius = SchoolTime.Zone("Europe/Vilnius");

    private static readonly TimeZoneInfo NewYork = SchoolTime.Zone("America/New_York");

    private static readonly Guid School = Guid.NewGuid();

    private static DateTimeOffset Utc(string text)
    {
        return DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static JsonElement Lessons(string from, string to)
    {
        return ToolCatalog.Normalize("get_my_lessons", Wire.Element(new { from, to }), School, Vilnius);
    }

    private static JsonElement Booking(string startsAt, string endsAt, TimeZoneInfo? zone)
    {
        return ToolCatalog.Normalize(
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
    }

    private static DateTimeOffset Time(JsonElement arguments, string name)
    {
        return arguments.GetProperty(name).GetDateTimeOffset();
    }

    [Test]
    public void A_clock_time_without_a_zone_is_the_school_clock_in_winter_and_in_summer()
    {
        // The reported request: 29 December 2026 from 09:00 to 09:45 is 07:00–07:45 UTC, not 09:00 UTC.
        var winter = Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", Vilnius);
        Assert.That(Time(winter, "startsAt"), Is.EqualTo(Utc("2026-12-29T07:00:00Z")));
        Assert.That(Time(winter, "endsAt"), Is.EqualTo(Utc("2026-12-29T07:45:00Z")));
        // Owners take instants at offset zero, written in one exact form.
        Assert.That(winter.GetProperty("startsAt").GetString(), Is.EqualTo("2026-12-29T07:00:00.0000000+00:00"));
        var summer = Booking("2027-06-15T09:00", "2027-06-15 09:45", Vilnius);
        Assert.That(Time(summer, "startsAt"), Is.EqualTo(Utc("2027-06-15T06:00:00Z")));
        Assert.That(Time(summer, "endsAt"), Is.EqualTo(Utc("2027-06-15T06:45:00Z")));
        // The same clock time at a school in another zone is another instant.
        Assert.That(
            Time(Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", NewYork), "startsAt"),
            Is.EqualTo(Utc("2026-12-29T14:00:00Z"))
        );
    }

    [Test]
    public void A_time_that_names_its_zone_is_taken_as_written()
    {
        // "09:00 UTC" stays 09:00 UTC, and an offset is honoured whatever the school's zone is.
        var utc = Booking("2026-12-29T09:00:00Z", "2026-12-29T09:45:00Z", Vilnius);
        Assert.That(Time(utc, "startsAt"), Is.EqualTo(Utc("2026-12-29T09:00:00Z")));
        var riga = Booking("2026-12-29T09:00:00+02:00", "2026-12-29T09:45:00.5+0200", NewYork);
        Assert.That(Time(riga, "startsAt"), Is.EqualTo(Utc("2026-12-29T07:00:00Z")));
        Assert.That(Time(riga, "endsAt"), Is.EqualTo(Utc("2026-12-29T07:45:00.5Z")));
        // Normalized arguments are normalized again on the way to the MCP server, without a zone: nothing moves.
        var again = ToolCatalog.Normalize(
            "preview_lesson_booking",
            Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", Vilnius),
            School
        );
        Assert.That(Time(again, "startsAt"), Is.EqualTo(Utc("2026-12-29T07:00:00Z")));
        // Without a zone a bare clock time is UTC on every machine, whatever the machine's own time zone is.
        Assert.That(
            Time(Booking("2026-12-29T09:00:00", "2026-12-29T09:45:00", null), "startsAt"),
            Is.EqualTo(Utc("2026-12-29T09:00:00Z"))
        );
    }

    [TestCase("29 December 2026 09:00")]
    [TestCase("12/29/2026 09:00")]
    [TestCase("2026-12-29T25:00:00")]
    [TestCase("2026-12-29T09:00:00 UTC")]
    [TestCase("09:00")]
    [TestCase("tomorrow")]
    [TestCase("")]
    [TestCase("2026-12-29T09:00:00+2")]
    public void A_date_time_in_any_other_form_is_refused_and_never_guessed(string value)
    {
        Assert.That(
            Expect.ThrowsBusiness(() => Booking(value, "2026-12-29T09:45:00", Vilnius)).Reason.Code,
            Is.EqualTo("INVALID_TOOL_ARGUMENTS")
        );
        Assert.That(
            Expect.ThrowsBusiness(() => Lessons(value, "2026-12-30")).Reason.Code,
            Is.EqualTo("INVALID_TOOL_ARGUMENTS")
        );
    }

    [Test]
    public void A_lesson_cannot_start_at_a_clock_time_the_change_of_clocks_skips_or_repeats()
    {
        // 2027-03-28: 03:00–03:59 does not exist; the minute before and the first minute after do.
        Assert.That(
            Expect.ThrowsBusiness(() => Booking("2027-03-28T03:00:00", "2027-03-28T04:30:00", Vilnius)).Reason.Code,
            Is.EqualTo("SCHOOL_TIME_DOES_NOT_EXIST")
        );
        Assert.That(
            Expect.ThrowsBusiness(() => Booking("2027-03-28T02:15:00", "2027-03-28T03:59:00", Vilnius)).Reason.Code,
            Is.EqualTo("SCHOOL_TIME_DOES_NOT_EXIST")
        );
        var around = Booking("2027-03-28T02:59:00", "2027-03-28T04:00:00", Vilnius);
        Assert.That(Time(around, "startsAt"), Is.EqualTo(Utc("2027-03-28T00:59:00Z")));
        Assert.That(Time(around, "endsAt"), Is.EqualTo(Utc("2027-03-28T01:00:00Z")));
        // 2026-10-25: 03:00–03:59 happens twice; 02:59 and 04:00 happen once.
        Assert.That(
            Expect.ThrowsBusiness(() => Booking("2026-10-25T03:00:00", "2026-10-25T04:30:00", Vilnius)).Reason.Code,
            Is.EqualTo("SCHOOL_TIME_AMBIGUOUS")
        );
        Assert.That(
            Expect.ThrowsBusiness(() => Booking("2026-10-25T02:15:00", "2026-10-25T03:59:00", Vilnius)).Reason.Code,
            Is.EqualTo("SCHOOL_TIME_AMBIGUOUS")
        );
        var across = Booking("2026-10-25T02:59:00", "2026-10-25T04:00:00", Vilnius);
        Assert.That(Time(across, "startsAt"), Is.EqualTo(Utc("2026-10-24T23:59:00Z")));
        Assert.That(Time(across, "endsAt"), Is.EqualTo(Utc("2026-10-25T02:00:00Z")));
        // With an offset the repeated hour is not ambiguous.
        var first = Booking("2026-10-25T03:15:00+03:00", "2026-10-25T03:15:00+02:00", Vilnius);
        Assert.That(Time(first, "startsAt"), Is.EqualTo(Utc("2026-10-25T00:15:00Z")));
        Assert.That(Time(first, "endsAt"), Is.EqualTo(Utc("2026-10-25T01:15:00Z")));
        // Ordinary lessons on both days, before and after the change.
        Assert.That(
            Time(Booking("2026-10-25T09:00:00", "2026-10-25T09:45:00", Vilnius), "startsAt"),
            Is.EqualTo(Utc("2026-10-25T07:00:00Z"))
        );
        Assert.That(
            Time(Booking("2026-10-24T09:00:00", "2026-10-24T09:45:00", Vilnius), "startsAt"),
            Is.EqualTo(Utc("2026-10-24T06:00:00Z"))
        );
        Assert.That(
            Time(Booking("2027-03-28T09:00:00", "2027-03-28T09:45:00", Vilnius), "startsAt"),
            Is.EqualTo(Utc("2027-03-28T06:00:00Z"))
        );
        Assert.That(
            Time(Booking("2027-03-27T09:00:00", "2027-03-27T09:45:00", Vilnius), "startsAt"),
            Is.EqualTo(Utc("2027-03-27T07:00:00Z"))
        );
    }

    [Test]
    public void A_reading_window_covers_the_school_day_also_when_the_day_has_23_or_25_hours()
    {
        // "Tomorrow" asked on 22 December: the school's 23 December, a date alone meaning 00:00.
        var day = Lessons("2026-12-23", "2026-12-24T00:00:00");
        Assert.That(Time(day, "from"), Is.EqualTo(Utc("2026-12-22T22:00:00Z")));
        Assert.That(Time(day, "to"), Is.EqualTo(Utc("2026-12-23T22:00:00Z")));
        var longDay = Lessons("2026-10-25T00:00:00", "2026-10-26T00:00:00");
        Assert.That(Time(longDay, "from"), Is.EqualTo(Utc("2026-10-24T21:00:00Z")));
        Assert.That(Time(longDay, "to"), Is.EqualTo(Utc("2026-10-25T22:00:00Z")));
        Assert.That(Time(longDay, "to") - Time(longDay, "from"), Is.EqualTo(TimeSpan.FromHours(25)));
        var shortDay = Lessons("2027-03-28T00:00:00", "2027-03-29T00:00:00");
        Assert.That(Time(shortDay, "to") - Time(shortDay, "from"), Is.EqualTo(TimeSpan.FromHours(23)));
        // A window is not refused for a bound the clocks skip or repeat: it is read as standard time.
        Assert.That(
            Time(Lessons("2027-03-28T03:30:00", "2027-03-29"), "from"),
            Is.EqualTo(Utc("2027-03-28T01:30:00Z"))
        );
        Assert.That(
            Time(Lessons("2026-10-25T03:30:00", "2026-10-26"), "from"),
            Is.EqualTo(Utc("2026-10-25T01:30:00Z"))
        );
        // The limit of 31 days still applies to the converted window.
        Assert.That(
            Expect.ThrowsBusiness(() => Lessons("2026-12-01", "2027-01-02")).Reason.Code,
            Is.EqualTo("QUERY_WINDOW_EXCEEDED")
        );
    }

    [Test]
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
        Assert.That(lessons[0].GetProperty("startsAt").GetString(), Is.EqualTo("2026-12-29T09:00:00"));
        Assert.That(lessons[0].GetProperty("endsAt").GetString(), Is.EqualTo("2026-12-29T09:45:00"));
        Assert.That(lessons[1].GetProperty("startsAt").GetString(), Is.EqualTo("2027-06-15T09:00:00"));
        Assert.That(lessons[1].GetProperty("endsAt").GetString(), Is.EqualTo("2027-06-15T09:45:00.25"));
        // After midnight at the school it is the next day; inside the repeated hour the offset tells the two 03:15 apart.
        Assert.That(
            shown.GetProperty("slots").EnumerateArray().Select(s => s.GetString()!).ToArray(),
            Is.EqualTo(new[] { "2026-12-30T00:30:00", "2026-10-25T03:15:00+03:00", "2026-10-25T03:15:00+02:00" })
        );
        Assert.That(shown.GetProperty("startsOn").GetString(), Is.EqualTo("2026-12-29"));
        Assert.That(shown.GetProperty("local").GetString(), Is.EqualTo("2026-12-29T07:00:00"));
        Assert.That(shown.GetProperty("text").GetString(), Is.EqualTo("Moved from 2026-12-29T07:00:00Z"));
        Assert.That(shown.GetProperty("fingerprint").GetString(), Is.EqualTo(new string('a', 64)));
        Assert.That(shown.GetProperty("schoolId").GetGuid(), Is.EqualTo(School));
        Assert.That(lessons[0].GetProperty("lessonId").GetGuid(), Is.EqualTo(lesson));
        Assert.That(shown.GetProperty("count").GetInt32(), Is.EqualTo(2));
        Assert.That(shown.GetProperty("complete").GetBoolean(), Is.True);
        Assert.That(shown.GetProperty("note").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(lessons[0].GetProperty("version").GetInt32(), Is.EqualTo(3));
        // What the model writes back is the instant it was shown.
        Assert.That(
            SchoolTime.Instant(Vilnius, lessons[0].GetProperty("startsAt").GetString()!, exact: true),
            Is.EqualTo(Utc("2026-12-29T07:00:00Z"))
        );
        Assert.That(
            SchoolTime.Instant(Vilnius, shown.GetProperty("slots")[1].GetString()!, exact: true),
            Is.EqualTo(Utc("2026-10-25T00:15:00Z"))
        );
        // The result itself is untouched, and another school reads the same instants on its own clock.
        Assert.That(
            result.GetProperty("lessons")[0].GetProperty("startsAt").GetString(),
            Is.EqualTo("2026-12-29T07:00:00+00:00")
        );
        Assert.That(
            SchoolTime.ForModel(NewYork, result).GetProperty("lessons")[0].GetProperty("startsAt").GetString(),
            Is.EqualTo("2026-12-29T02:00:00")
        );
    }

    [Test]
    public async Task A_booking_asked_for_at_nine_reaches_the_owner_and_the_confirmation_as_nine_at_the_school()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Utc("2026-12-22T12:00:00Z"));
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
        var reply = await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Book a lesson on 29 December 2026 from 09:00 to 09:45."),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        // The owner and the stored preview (what the confirmation card shows and the person approves) hold the instant.
        var owner = Expect.Single(w.Owners.Received);
        Assert.That(
            owner.Arguments.GetProperty("startsAt").GetString(),
            Is.EqualTo("2026-12-29T07:00:00.0000000+00:00")
        );
        Assert.That(owner.Arguments.GetProperty("endsAt").GetString(), Is.EqualTo("2026-12-29T07:45:00.0000000+00:00"));
        var preview = await w.Service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        Assert.That(Time(preview.Arguments, "startsAt"), Is.EqualTo(Utc("2026-12-29T07:00:00Z")));
        Assert.That(Time(preview.Arguments, "endsAt"), Is.EqualTo(Utc("2026-12-29T07:45:00Z")));
        Assert.That(
            Expect.Single(w.Database.Rows<ToolInvocation>()).CanonicalArguments,
            Does.Contain("\"startsAt\":\"2026-12-29T07:00:00.0000000+00:00\"")
        );
        // The model is shown the prepared lesson on the school's clock, so its answer cannot quote a UTC hour.
        var shown = Expect.Single(w.Model.Prompts.Last(), m => m.Role == "tool").Text!;
        Assert.That(shown, Does.Contain("\"startsAt\":\"2026-12-29T09:00:00\""));
        Assert.That(shown, Does.Contain("\"endsAt\":\"2026-12-29T09:45:00\""));
        Assert.That(shown, Does.Not.Contain("T07:"));
        // Exact confirmation still works on the stored instants: the digest is not affected by what the model was shown.
        var approval = await w.Service.Previews.ApproveAsync(
            w.School,
            preview.PreviewId,
            new(preview.OperationId, preview.ArgumentsFingerprint, true),
            preview.OperationId,
            w.Actor,
            default
        );
        Assert.That(approval.PreviewId, Is.EqualTo(preview.PreviewId));
        Assert.That(Expect.Single(w.Database.Rows<ToolInvocation>()).Status, Is.EqualTo(InvocationStatus.Confirmed));
        Assert.That(
            w.Owners.Received.Last().Arguments.GetProperty("startsAt").GetString(),
            Is.EqualTo("2026-12-29T07:00:00.0000000+00:00")
        );
    }

    [Test]
    public async Task Lessons_are_read_for_the_school_day_and_answered_on_the_school_clock()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Utc("2026-12-22T12:00:00Z"));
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
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("What lessons do I have tomorrow?"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var owner = Expect.Single(w.Owners.Received);
        Assert.That(Time(owner.Arguments, "from"), Is.EqualTo(Utc("2026-12-22T22:00:00Z")));
        Assert.That(Time(owner.Arguments, "to"), Is.EqualTo(Utc("2026-12-23T22:00:00Z")));
        var shown = Expect.Single(w.Model.Prompts.Last(), m => m.Role == "tool").Text!;
        Assert.That(shown, Does.Contain("\"startsAt\":\"2026-12-23T09:00:00\""));
        Assert.That(shown, Does.Contain("\"endsAt\":\"2026-12-23T09:45:00\""));
    }

    [Test]
    public async Task A_move_to_a_clock_time_the_school_clock_skips_is_explained_and_recorded_as_a_refused_attempt()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Utc("2027-03-10T12:00:00Z"));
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
        var reply = await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Move the lesson."),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.That(w.Model.Prompts[1].Single(m => m.Role == "tool").Text, Does.Contain("SCHOOL_TIME_DOES_NOT_EXIST"));
        var refused = Expect.Single(w.Database.Rows<ToolInvocation>(), t => t.Status == InvocationStatus.Rejected);
        Assert.That(refused.ErrorCode, Is.EqualTo("SCHOOL_TIME_DOES_NOT_EXIST"));
        // The second attempt is the school's 15:00 in summer time: 19:00 UTC.
        var owner = Expect.Single(w.Owners.Received);
        Assert.That(Time(owner.Arguments, "startsAt"), Is.EqualTo(Utc("2027-03-14T19:00:00Z")));
        Assert.That(
            Time(
                (await w.Service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default)).Arguments,
                "startsAt"
            ),
            Is.EqualTo(Utc("2027-03-14T19:00:00Z"))
        );
        Assert.That(
            w.Model.Prompts.Last().Last(m => m.Role == "tool").Text,
            Does.Contain("\"startsAt\":\"2027-03-14T15:00:00\"")
        );
    }
}
