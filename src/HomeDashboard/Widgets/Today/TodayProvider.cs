using System.Globalization;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Today;

/// <summary>Data pushed for the <c>today</c> tile: the header strip with date, week, sun and night mode.</summary>
public sealed record TodayInfo(
    string Place,
    DateOnly Date,
    int IsoWeek,
    string TimeZone,
    DateTimeOffset? Sunrise,
    DateTimeOffset? Sunset,
    TimeSpan? DayLength,
    TimeOnly NightStart,
    TimeOnly NightEnd,
    bool IsNight,
    string Locale);

/// <summary>Computed locally; refreshes often enough to flip night mode within a minute.</summary>
internal sealed class TodayProvider(HomeClock clock, IOptions<HomeOptions> home, IOptions<DisplayOptions> display) : IWidgetProvider
{
    public const string WidgetKey = "today";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(1);

    public Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var today = clock.Today;
        var sun = SolarCalculator.Calculate(today, home.Value.Latitude, home.Value.Longitude);
        var settings = display.Value;

        return Task.FromResult<object>(new TodayInfo(
            home.Value.Name,
            today,
            ISOWeek.GetWeekOfYear(now.DateTime),
            clock.TimeZone.Id,
            sun is null ? null : clock.ToLocal(sun.Value.Sunrise),
            sun is null ? null : clock.ToLocal(sun.Value.Sunset),
            sun is null ? null : sun.Value.Sunset - sun.Value.Sunrise,
            settings.NightStart,
            settings.NightEnd,
            IsNight(TimeOnly.FromDateTime(now.DateTime), settings.NightStart, settings.NightEnd),
            settings.Locale));
    }

    /// <summary>True inside [start, end), handling windows that cross midnight.</summary>
    internal static bool IsNight(TimeOnly now, TimeOnly start, TimeOnly end) =>
        start != end && (start < end ? now >= start && now < end : now >= start || now < end);
}
