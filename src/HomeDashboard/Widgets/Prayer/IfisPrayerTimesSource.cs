using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Prayer;

/// <summary>
/// Downloads the IFIS page, which shows the current month, and keeps the parsed month in memory. It re-reads the
/// page at most every <see cref="RefreshAfter"/>, so the widget can ask every minute without loading the site.
/// </summary>
internal sealed class IfisPrayerTimesSource(HttpClient http, HomeClock clock) : IPrayerTimesSource, IDisposable
{
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromHours(6);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyDictionary<DateOnly, PrayerDay> _days = new Dictionary<DateOnly, PrayerDay>();
    private DateTimeOffset _fetchedAt = DateTimeOffset.MinValue;

    public async Task<PrayerDay?> GetDayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var today = clock.Today;
            var stale = clock.UtcNow - _fetchedAt > RefreshAfter || !_days.ContainsKey(today);
            if (stale)
            {
                var html = await http.GetStringAsync(new Uri(string.Empty, UriKind.Relative), cancellationToken).ConfigureAwait(false);
                _days = IfisPrayerTableParser.Parse(html, today.Year, today.Month);
                _fetchedAt = clock.UtcNow;
            }

            return _days.GetValueOrDefault(date);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
