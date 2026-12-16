namespace HomeDashboard.Widgets.Calendar;

/// <summary>Downloads the raw ICS text of a feed.</summary>
internal interface ICalendarFeedSource
{
    Task<string> GetAsync(Uri url, CancellationToken cancellationToken);
}

internal sealed class HttpCalendarFeedSource(HttpClient http) : ICalendarFeedSource
{
    public Task<string> GetAsync(Uri url, CancellationToken cancellationToken) => http.GetStringAsync(url, cancellationToken);
}
