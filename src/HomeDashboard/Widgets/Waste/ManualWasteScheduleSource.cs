using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Waste;

/// <summary>Repeating schedules from configuration: one anchor date plus an interval in weeks.</summary>
internal sealed class ManualWasteScheduleSource(IOptions<WasteOptions> options) : IWasteScheduleSource
{
    public Task<IReadOnlyList<WasteCollection>> GetCollectionsAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var schedules = options.Value.Schedules;
        if (schedules.Count == 0)
        {
            throw new WidgetNotConfiguredException("Set Waste:Source to Srv with your address, or add Waste:Schedules.");
        }

        IReadOnlyList<WasteCollection> collections =
            [.. schedules.Select(s => new WasteCollection(s.Name, NextPickup(s.FirstDate, s.IntervalWeeks, today), s.Icon))];
        return Task.FromResult(collections);
    }

    /// <summary>The first date on or after <paramref name="today"/> in the series anchored at <paramref name="anchor"/>.</summary>
    internal static DateOnly NextPickup(DateOnly anchor, int intervalWeeks, DateOnly today)
    {
        var period = intervalWeeks * 7;
        var offset = today.DayNumber - anchor.DayNumber;
        var remainder = ((offset % period) + period) % period;
        return remainder == 0 ? today : today.AddDays(period - remainder);
    }
}
