using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Core;

/// <summary>Local time at home, independent of the server's own time zone setting.</summary>
public sealed class HomeClock
{
    private readonly TimeProvider _time;

    public HomeClock(TimeProvider time, IOptions<HomeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _time = time;
        TimeZone = ResolveTimeZone(options.Value.TimeZone);
    }

    public TimeZoneInfo TimeZone { get; }

    public DateTimeOffset UtcNow => _time.GetUtcNow();

    public DateTimeOffset Now => ToLocal(UtcNow);

    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    public DateTimeOffset ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, TimeZone);

    /// <summary>Interprets a wall-clock time at home (e.g. an SL timetable time without offset).</summary>
    public DateTimeOffset FromLocal(DateTime wallClock)
    {
        var unspecified = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, TimeZone.GetUtcOffset(unspecified));
    }

    /// <summary>Local midnight at the start of <paramref name="date"/>.</summary>
    public DateTimeOffset StartOfDay(DateOnly date) => FromLocal(date.ToDateTime(TimeOnly.MinValue));

    private static TimeZoneInfo ResolveTimeZone(string id)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return zone;
        }

        // Windows without ICU cannot resolve IANA ids; try the Windows equivalent.
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out zone))
        {
            return zone;
        }

        throw new InvalidOperationException($"Unknown time zone '{id}' in Home:TimeZone.");
    }
}
