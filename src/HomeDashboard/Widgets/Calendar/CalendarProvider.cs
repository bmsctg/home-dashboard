using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Calendar;

/// <summary>Merges all configured ICS feeds (Outlook, Google, ...) into one agenda. A broken feed is reported, not fatal.</summary>
internal sealed partial class CalendarProvider(
    ICalendarFeedSource source,
    HomeClock clock,
    IOptions<CalendarOptions> options,
    ILogger<CalendarProvider> logger) : IWidgetProvider
{
    public const string WidgetKey = "calendar";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(10);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var feeds = settings.Feeds.Where(f => !string.IsNullOrWhiteSpace(f.Value.Url)).ToList();
        if (feeds.Count == 0)
        {
            throw new WidgetNotConfiguredException("Add an iCal URL under Calendar:Feeds (see README).");
        }

        var from = clock.StartOfDay(clock.Today);
        var to = clock.StartOfDay(clock.Today.AddDays(settings.DaysAhead));

        var results = await Task.WhenAll(feeds.Select(async feed =>
        {
            try
            {
                var ics = await source.GetAsync(ToHttps(feed.Value.Url), cancellationToken).ConfigureAwait(false);
                return (feed.Key, Events: IcsAgendaReader.Read(ics, feed.Key, feed.Value.Color, from, to, clock), Failed: false);
            }
            catch (Exception ex) when (ex is HttpRequestException or WidgetSourceException or FormatException or UriFormatException
                                           or InvalidOperationException or ArgumentException)
            {
                // Never log the URL: it is the feed's only secret.
                LogFeedFailed(ex, feed.Key);
                return (feed.Key, Events: (IReadOnlyList<AgendaEvent>)[], Failed: true);
            }
        })).ConfigureAwait(false);

        if (results.All(r => r.Failed))
        {
            throw new WidgetSourceException("No calendar feed could be read.");
        }

        var events = results
            .SelectMany(r => r.Events)
            .OrderBy(e => e.Start)
            .ThenBy(e => e.AllDay ? 0 : 1)
            .Take(settings.MaxEvents)
            .ToList();

        return new CalendarAgenda(events, [.. results.Where(r => r.Failed).Select(r => r.Key)]);
    }

    /// <summary>Outlook hands out webcal:// links; they are plain HTTPS underneath.</summary>
    internal static Uri ToHttps(string url) =>
        url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)
            ? new Uri("https://" + url["webcal://".Length..])
            : new Uri(url);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Calendar feed {Feed} failed")]
    private partial void LogFeedFailed(Exception exception, string feed);
}
