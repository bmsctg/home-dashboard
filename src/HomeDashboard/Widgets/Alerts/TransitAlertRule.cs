using HomeDashboard.Core;
using HomeDashboard.Widgets.Transit;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>Cancelled or clearly late departures in the next 45 minutes, and the top disruption message per stop.</summary>
internal sealed class TransitAlertRule : IAlertRule
{
    private const int LateMinutes = 5;
    private static readonly TimeSpan Horizon = TimeSpan.FromMinutes(45);

    public IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock)
    {
        if (store.Find(TransitProvider.WidgetKey)?.DataAs<TransitBoard>() is not { } board)
        {
            yield break;
        }

        var until = clock.UtcNow + Horizon;
        foreach (var stop in board.Stops)
        {
            foreach (var departure in stop.Departures.Where(d => (d.Expected ?? d.Scheduled) <= until))
            {
                var when = departure.Scheduled is { } scheduled ? AlertText.Time(clock.ToLocal(scheduled)) : departure.Display;
                if (departure.Cancelled)
                {
                    yield return new Alert(AlertSeverity.Warning, "🚫",
                        $"{departure.Line} to {departure.Destination} at {when} is cancelled", TransitProvider.WidgetKey);
                }
                else if (departure.DelayMinutes >= LateMinutes)
                {
                    yield return new Alert(AlertSeverity.Info, "⏱️",
                        $"{departure.Line} to {departure.Destination} at {when} is {departure.DelayMinutes} min late", TransitProvider.WidgetKey);
                }
            }

            if (stop.Messages.Count > 0)
            {
                yield return new Alert(AlertSeverity.Info, "🚆", $"{stop.Name}: {stop.Messages[0]}", TransitProvider.WidgetKey);
            }
        }
    }
}
