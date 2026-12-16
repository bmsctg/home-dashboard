namespace HomeDashboard.Core;

/// <summary>
/// One data source on the dashboard. Implementations only fetch and shape data; scheduling, caching,
/// error handling and pushing to browsers are the job of <see cref="WidgetRefreshService"/>.
/// </summary>
public interface IWidgetProvider
{
    /// <summary>Stable key the browser uses to find the tile, e.g. <c>transit</c>.</summary>
    string Key { get; }

    /// <summary>How often to refresh. The service also refreshes on demand through <see cref="IWidgetRefreshTrigger"/>.</summary>
    TimeSpan RefreshInterval { get; }

    /// <summary>
    /// Fetches fresh data. Throw <see cref="WidgetNotConfiguredException"/> when the source has no configuration;
    /// any other exception keeps the last good data and marks the tile stale.
    /// </summary>
    Task<object> FetchAsync(CancellationToken cancellationToken);
}
