using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Waste;

/// <summary>Data pushed for the <c>waste</c> tile, soonest first: the next pickup per waste type.</summary>
public sealed record WastePickups(IReadOnlyList<WastePickup> Upcoming);

public sealed record WastePickup(string Name, string Icon, DateOnly Date, int DaysUntil);

/// <summary>Next collection of each waste type, from the configured <see cref="IWasteScheduleSource"/>.</summary>
internal sealed class WasteProvider(IWasteScheduleSource source, HomeClock clock, IOptions<WasteOptions> options) : IWidgetProvider
{
    public const string WidgetKey = "waste";

    private static readonly (string Match, string Icon)[] DefaultIcons =
    [
        ("mat", "🍎"),
        ("rest", "🗑️"),
        ("fyrfack", "♻️"),
        ("förpack", "♻️"),
        ("trädgård", "🌿"),
        ("slam", "🚽"),
        ("latrin", "🚽"),
    ];

    public string Key => WidgetKey;

    // Schedules change rarely; the interval also rolls "tomorrow" into "today" after midnight.
    public TimeSpan RefreshInterval => TimeSpan.FromHours(1);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var collections = await source.GetCollectionsAsync(today, cancellationToken).ConfigureAwait(false);

        var upcoming = collections
            .Where(c => c.Date >= today)
            .GroupBy(c => c.Type, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.MinBy(c => c.Date)!)
            .OrderBy(c => c.Date)
            .ThenBy(c => c.Type, StringComparer.Ordinal)
            .Select(c => new WastePickup(c.Type, c.Icon ?? IconFor(c.Type), c.Date, c.Date.DayNumber - today.DayNumber))
            .ToList();

        return new WastePickups(upcoming);
    }

    private string IconFor(string type)
    {
        foreach (var (match, icon) in options.Value.Icons.Select(kv => (kv.Key, kv.Value)).Concat(DefaultIcons))
        {
            if (type.Contains(match, StringComparison.OrdinalIgnoreCase))
            {
                return icon;
            }
        }

        return "🗑️";
    }
}
