namespace HomeDashboard.Widgets.Prayer;

/// <summary>Prayer times for a date, or null when the source has none for it (e.g. next month not published).</summary>
internal interface IPrayerTimesSource
{
    Task<PrayerDay?> GetDayAsync(DateOnly date, CancellationToken cancellationToken);
}
