namespace Vairas.ChatBackend.Business.Services;

/// <summary>
/// The database keeps a moment to the microsecond, .NET to a tenth of that. Every moment the service stores or
/// compares is cut to the microsecond first, so a value read back equals the value that was written.
/// </summary>
public static class StoredTime
{
    private const long TicksPerMicrosecond = 10;

    public static DateTimeOffset Now(TimeProvider clock)
    {
        return Truncate(clock.GetUtcNow());
    }

    public static DateTimeOffset Truncate(DateTimeOffset value)
    {
        return new(value.UtcTicks - value.UtcTicks % TicksPerMicrosecond, TimeSpan.Zero);
    }
}
