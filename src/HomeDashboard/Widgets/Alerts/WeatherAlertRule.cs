using HomeDashboard.Core;
using HomeDashboard.Widgets.Weather;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>Severe weather in the coming hours, and frost after a mild spell (slippery roads, "halka").</summary>
internal sealed class WeatherAlertRule : IAlertRule
{
    public IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock)
    {
        if (store.Find(WeatherProvider.WidgetKey)?.DataAs<WeatherReport>() is not { } report)
        {
            yield break;
        }

        if (report.Hourly.FirstOrDefault(h => WeatherSymbols.IsSevere(h.Symbol)) is { } severe)
        {
            yield return new Alert(AlertSeverity.Warning, severe.Icon,
                $"{WeatherSymbols.Describe(severe.Symbol)} from {AlertText.Time(severe.Time)}", WeatherProvider.WidgetKey);
        }

        if (report.Now.Temperature > 0 && report.Hourly.FirstOrDefault(h => h.Temperature <= 0) is { } frost)
        {
            yield return new Alert(AlertSeverity.Info, "🧊",
                $"Below zero from {AlertText.Time(frost.Time)}: risk of ice", WeatherProvider.WidgetKey);
        }
    }
}
