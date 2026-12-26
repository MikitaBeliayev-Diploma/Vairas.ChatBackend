namespace Vairas.ChatBackend.Business.Services;

/// <summary>
/// The school's wall clock. A person who writes "09:00" means the clock of the school, while the owning services take
/// and return UTC instants. The model is never asked to convert between the two: it reads and writes school time, and
/// the conversion is done here, in both directions, with the rules of the school's time zone (daylight saving included).
/// </summary>
public static partial class SchoolTime
{
    /// <summary>The forms in which the model may write a clock time of the school: no "Z", no offset.</summary>
    private static readonly string[] WallClock =
    [
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd",
    ];

    /// <summary>True for an IANA identifier, for example <c>Europe/Vilnius</c>, that this host has rules for.</summary>
    public static bool Known(string? id)
    {
        return !string.IsNullOrWhiteSpace(id)
            && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            && zone.HasIanaId;
    }

    public static TimeZoneInfo Zone(string id)
    {
        return Known(id)
            ? TimeZoneInfo.FindSystemTimeZoneById(id)
            : throw new ServiceUnavailableException(FailureReasons.SchoolTimeZoneInvalid);
    }

    /// <summary>The UTC offset in force in the zone at <paramref name="instant"/>, written as <c>+02:00</c>.</summary>
    public static string Offset(TimeZoneInfo zone, DateTimeOffset instant)
    {
        var offset = zone.GetUtcOffset(instant);
        return (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The clock time of the school at an instant: <c>2026-12-29T09:00:00</c>. The offset is added only inside the hour
    /// the clocks repeat when daylight saving ends, where the bare clock time would name two instants.
    /// </summary>
    public static string Local(TimeZoneInfo zone, DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        var text = local.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
        return zone.IsAmbiguousTime(local.DateTime) ? text + Offset(zone, instant) : text;
    }

    /// <summary>
    /// The instant a date-time argument of the model names. A value without "Z" or an offset is the clock of the school;
    /// a value that carries one is taken as written, because the person named that zone.
    /// A lesson must start and end at one certain instant, so with <paramref name="exact"/> a clock time that the change
    /// to or from daylight saving skips or repeats is refused, as the web form refuses it. A reading window only has to
    /// cover the days asked for: there such a clock time is read as standard time.
    /// </summary>
    public static DateTimeOffset Instant(TimeZoneInfo zone, string text, bool exact)
    {
        if (!DateTime.TryParseExact(text, WallClock, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return
                Zoned().IsMatch(text)
                && DateTimeOffset.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var instant
                )
                ? instant
                : throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (exact && zone.IsInvalidTime(local))
        {
            throw new BadRequestException(FailureReasons.SchoolTimeDoesNotExist);
        }

        if (exact && zone.IsAmbiguousTime(local))
        {
            throw new BadRequestException(FailureReasons.SchoolTimeAmbiguous);
        }

        return new DateTimeOffset(
            local,
            zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local) ? zone.BaseUtcOffset : zone.GetUtcOffset(local)
        );
    }

    /// <summary>
    /// The copy of a tool result that the model reads: every instant in it is rewritten as the clock time of the school.
    /// Only the model sees this copy. What is stored, hashed for the confirmation or shown on the confirmation card
    /// keeps the instants of the owning service.
    /// </summary>
    public static JsonElement ForModel(TimeZoneInfo zone, JsonElement result)
    {
        var copy = JsonNode.Parse(result.GetRawText());
        Rewrite(zone, copy);
        return JsonSerializer.SerializeToElement(copy);
    }

    private static void Rewrite(TimeZoneInfo zone, JsonNode? node)
    {
        if (node is JsonObject fields)
        {
            foreach (var (name, value) in fields.ToArray())
            {
                if (SchoolClock(zone, value) is string local)
                {
                    fields[name] = local;
                }
                else
                {
                    Rewrite(zone, value);
                }
            }
        }
        else if (node is JsonArray items)
        {
            for (var index = 0; index < items.Count; index++)
            {
                if (SchoolClock(zone, items[index]) is string local)
                {
                    items[index] = local;
                }
                else
                {
                    Rewrite(zone, items[index]);
                }
            }
        }
    }

    private static string? SchoolClock(TimeZoneInfo zone, JsonNode? node)
    {
        return
            node is JsonValue value
            && value.TryGetValue<string>(out var text)
            && Zoned().IsMatch(text)
            && DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var instant
            )
            ? Local(zone, instant)
            : null;
    }

    /// <summary>A complete ISO 8601 date-time that says which instant it is: it ends with "Z" or an offset.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d{1,7})?)?(?:Z|[+-]\d{2}:?\d{2})\z")]
    private static partial Regex Zoned();
}
