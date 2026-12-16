using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Alerts;

/// <summary>Runs every <see cref="IAlertRule"/> against the cache. No network of its own.</summary>
internal sealed class AlertsProvider(IEnumerable<IAlertRule> rules, IWidgetStore store, HomeClock clock) : IWidgetProvider
{
    public const string WidgetKey = "alerts";
    private const int MaxAlerts = 5;

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromSeconds(30);

    public Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var alerts = rules
            .SelectMany(rule => rule.Evaluate(store, clock))
            .OrderByDescending(a => a.Severity)
            .Take(MaxAlerts)
            .ToList();

        return Task.FromResult<object>(new AlertList(alerts));
    }
}
