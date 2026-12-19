using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Prayer;

/// <summary>Data pushed for the <c>prayer</c> strip in the header.</summary>
/// <param name="HasAdhan">True when an adhan recording is in the data folder, so screens can offer to play it.</param>
public sealed record PrayerTimesToday(string City, IReadOnlyList<PrayerEntry> Times, string? Current, PrayerEntry? Next, bool HasAdhan = false);

public sealed record PrayerEntry(string Name, DateTimeOffset Time, bool IsPrayer);

/// <summary>Today's IFIS prayer times with the current prayer and the next one. Refreshed every minute.</summary>
internal sealed class PrayerProvider(IPrayerTimesSource source, HomeClock clock, IOptions<PrayerTimesOptions> options, AdhanFiles adhan) : IWidgetProvider
{
    public const string WidgetKey = "prayer";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(1);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var todays = await source.GetDayAsync(today, cancellationToken).ConfigureAwait(false)
                     ?? throw new WidgetSourceException($"IFIS has no prayer times for {today:yyyy-MM-dd}.");
        var tomorrow = await source.GetDayAsync(today.AddDays(1), cancellationToken).ConfigureAwait(false);

        return Build(today, todays, tomorrow, clock, options.Value.City) with { HasAdhan = adhan.Find(fajr: false) is not null };
    }

    /// <summary>
    /// The current prayer is the last one whose time has passed: Fajr until Shuruk (then none until Dhohr), and
    /// Isha until the next Fajr. Before today's Fajr, last night's Isha is still current.
    /// </summary>
    internal static PrayerTimesToday Build(DateOnly today, PrayerDay todays, PrayerDay? tomorrow, HomeClock clock, string city)
    {
        var now = clock.UtcNow;
        var times = todays.Entries
            .Select(e => new PrayerEntry(e.Name, clock.FromLocal(today.ToDateTime(e.Time)), e.IsPrayer))
            .ToList();

        var last = times.LastOrDefault(t => t.Time <= now);
        var current = last switch
        {
            null => "Isha",
            { IsPrayer: false } => null,
            _ => last.Name,
        };

        var next = times.FirstOrDefault(t => t.Time > now && t.IsPrayer)
                   ?? (tomorrow is null ? null : new PrayerEntry("Fajr", clock.FromLocal(today.AddDays(1).ToDateTime(tomorrow.Fajr)), true));

        return new PrayerTimesToday(city, times, current, next);
    }
}
