using HomeDashboard.Core;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Waste;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>Bins to put out and overdue reminders.</summary>
internal sealed class HouseholdAlertRule : IAlertRule
{
    public IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock)
    {
        if (store.Find(WasteProvider.WidgetKey)?.DataAs<WastePickups>() is { } waste)
        {
            foreach (var pickup in waste.Upcoming.Where(p => p.DaysUntil <= 1))
            {
                var when = pickup.DaysUntil == 0 ? "today" : "tomorrow";
                yield return new Alert(AlertSeverity.Info, pickup.Icon, $"{pickup.Name} pickup {when}", WasteProvider.WidgetKey);
            }
        }

        if (store.Find(RemindersProvider.WidgetKey)?.DataAs<ReminderList>() is { } reminders
            && reminders.Open.Count(r => r.Overdue) is var overdue and > 0)
        {
            yield return new Alert(AlertSeverity.Warning, "✅",
                overdue == 1 ? "1 reminder is overdue" : $"{overdue} reminders are overdue", RemindersProvider.WidgetKey);
        }
    }
}
