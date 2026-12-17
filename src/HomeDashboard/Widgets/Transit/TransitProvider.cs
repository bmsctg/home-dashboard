using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Transit;

/// <summary>Next departures from each configured SL stop. One failing stop does not hide the others.</summary>
internal sealed partial class TransitProvider(
    ISlTransportClient client,
    SlSiteResolver resolver,
    VehicleTracker tracker,
    HomeClock clock,
    IOptions<TransitOptions> options,
    ILogger<TransitProvider> logger) : IWidgetProvider
{
    public const string WidgetKey = "transit";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromSeconds(30);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var stops = options.Value.Stops;
        if (stops.Count == 0)
        {
            throw new WidgetNotConfiguredException("Add stops under Transit:Stops.");
        }

        var boards = await Task.WhenAll(stops.Select(stop => FetchStopAsync(stop, cancellationToken))).ConfigureAwait(false);
        if (boards.All(board => board.Error is not null))
        {
            throw new WidgetSourceException(boards[0].Error!);
        }

        return new TransitBoard(boards);
    }

    private async Task<StopBoard> FetchStopAsync(TransitStopOptions stop, CancellationToken cancellationToken)
    {
        try
        {
            var siteId = await resolver.ResolveAsync(stop, cancellationToken).ConfigureAwait(false);
            var response = await client.GetDeparturesAsync(siteId, options.Value.ForecastMinutes, cancellationToken)
                .ConfigureAwait(false);
            var board = SlDepartureMapper.ToBoard(stop, response, clock);
            return await tracker.LocateAsync(stop, board, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or WidgetSourceException or System.Text.Json.JsonException)
        {
            LogStopFailed(ex, stop.Name);
            var message = ex is WidgetSourceException ? ex.Message : "SL departures are unavailable right now.";
            return new StopBoard(stop.DisplayName, [], [], message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Departures for stop {Stop} failed")]
    private partial void LogStopFailed(Exception exception, string stop);
}
