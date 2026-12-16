using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>
/// Derives banner alerts from other widgets' cached data. Add a rule by implementing this and registering it;
/// nothing else changes (open/closed).
/// </summary>
public interface IAlertRule
{
    IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock);
}
