using HomeDashboard.Core;
using HomeDashboard.Widgets.Electricity;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>Expensive now, expensive soon, or the cheapest window about to start.</summary>
internal sealed class ElectricityAlertRule : IAlertRule
{
    private static readonly TimeSpan Soon = TimeSpan.FromHours(2);
    private static readonly TimeSpan CheapLeadTime = TimeSpan.FromHours(1);

    public IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock)
    {
        if (store.Find(ElectricityPriceProvider.WidgetKey)?.DataAs<ElectricityPrices>() is not { } prices)
        {
            yield break;
        }

        var now = clock.UtcNow;
        if (prices.CurrentLevel == PriceLevel.Expensive && prices.Current is { } current)
        {
            yield return new Alert(AlertSeverity.Warning, "⚡",
                $"Electricity is expensive now ({AlertText.Price(current)})", ElectricityPriceProvider.WidgetKey);
        }
        else if (prices.NextExpensiveHour is { } next && next.Start - now <= Soon)
        {
            yield return new Alert(AlertSeverity.Info, "⚡",
                $"Expensive electricity from {AlertText.Time(clock.ToLocal(next.Start))} ({AlertText.Price(next.Price)})",
                ElectricityPriceProvider.WidgetKey);
        }

        if (prices.CheapestWindow is { } window && window.Start > now && window.Start - now <= CheapLeadTime)
        {
            yield return new Alert(AlertSeverity.Info, "💰",
                $"Cheapest hours start at {AlertText.Time(clock.ToLocal(window.Start))} ({AlertText.Price(window.Average)})",
                ElectricityPriceProvider.WidgetKey);
        }
    }
}
