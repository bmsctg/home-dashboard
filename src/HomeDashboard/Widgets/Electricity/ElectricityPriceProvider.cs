using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Electricity;

/// <summary>Today's and (after about 13:00) tomorrow's spot prices with the cheapest hours highlighted.</summary>
internal sealed class ElectricityPriceProvider(
    IElectricityPriceClient client,
    HomeClock clock,
    IOptions<ElectricityPriceOptions> options) : IWidgetProvider
{
    public const string WidgetKey = "electricity-price";

    public string Key => WidgetKey;

    // Prices change every 15 minutes; the fetch is two small files.
    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(5);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var today = clock.Today;

        var todayTask = client.GetDayAsync(today, settings.Area, cancellationToken);
        var tomorrowTask = client.GetDayAsync(today.AddDays(1), settings.Area, cancellationToken);
        await Task.WhenAll(todayTask, tomorrowTask).ConfigureAwait(false);

        var todays = await todayTask.ConfigureAwait(false) ?? [];
        var tomorrows = await tomorrowTask.ConfigureAwait(false);

        return PriceAnalyzer.Analyze([.. todays, .. tomorrows ?? []], clock.UtcNow, clock, settings, tomorrows is { Count: > 0 });
    }
}
