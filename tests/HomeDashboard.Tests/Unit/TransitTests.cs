using System.Net;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Transit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class TransitTests
{
    private static TransitStopOptions Train => new() { Name = "Tungelsta", Label = "Train", TransportModes = ["TRAIN"], MaxDepartures = 6 };

    private static TransitStopOptions Bus => new() { Name = "tungelsta skola", TransportModes = ["BUS"] };

    private static StubHttpHandler Sl() => new StubHttpHandler()
        .OnFile("/v1/sites?", "sl-sites.json")
        .OnFile("/v1/sites/1001/departures", "sl-departures-1001.json")
        .OnFile("/v1/sites/1002/departures", "sl-departures-1002.json");

    private static TransitProvider Provider(StubHttpHandler handler, params TransitStopOptions[] stops)
    {
        var client = new SlTransportClient(handler.CreateClient("https://sl.test/v1/"));
        var options = Options.Create(new TransitOptions { Stops = stops });
        var resolver = new SlSiteResolver(client);
        var clock = TestClock.Create().Clock;
        var tracker = new VehicleTracker(client, resolver, clock, options, NullLogger<VehicleTracker>.Instance);
        return new TransitProvider(client, resolver, tracker, clock, options, NullLogger<TransitProvider>.Instance);
    }

    [Fact]
    public async Task Resolves_stops_by_name_case_insensitively_and_asks_for_the_forecast_window()
    {
        var handler = Sl();

        var board = (TransitBoard)await Provider(handler, Train, Bus).FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Train", "tungelsta skola"], board.Stops.Select(s => s.Name));
        Assert.Contains(handler.Requests, u => u.PathAndQuery == "/v1/sites/1001/departures?forecast=60");
        Assert.Single(handler.Requests, u => u.AbsolutePath == "/v1/sites");
    }

    [Fact]
    public async Task Filters_by_transport_mode_and_orders_by_expected_time()
    {
        var board = (TransitBoard)await Provider(Sl(), Train).FetchAsync(TestContext.Current.CancellationToken);
        var departures = board.Stops[0].Departures;

        Assert.All(departures, d => Assert.Equal("TRAIN", d.Mode));
        Assert.Equal(5, departures.Count);
        Assert.Equal(departures.OrderBy(d => d.Expected), departures);
    }

    [Fact]
    public async Task Maps_delay_cancellation_platform_deviation_and_local_times()
    {
        var board = (TransitBoard)await Provider(Sl(), Train).FetchAsync(TestContext.Current.CancellationToken);
        var stop = board.Stops[0];

        var late = Assert.Single(stop.Departures, d => d.DelayMinutes is not null);
        Assert.Equal(6, late.DelayMinutes);
        Assert.Equal(TestClock.Local(7, 11), late.Scheduled);
        Assert.Equal("2", late.Platform);

        var cancelled = Assert.Single(stop.Departures, d => d.Cancelled);
        Assert.Equal("Inställd på grund av signalfel.", cancelled.Deviation);

        Assert.Equal(["Hissen till plattformen är ur funktion."], stop.Messages);
    }

    [Fact]
    public async Task Applies_line_direction_and_count_filters()
    {
        var stop = new TransitStopOptions { Name = "Tungelsta", Lines = ["43"], DirectionCode = 2, MaxDepartures = 2 };

        var board = (TransitBoard)await Provider(Sl(), stop).FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, board.Stops[0].Departures.Count);
        Assert.All(board.Stops[0].Departures, d => Assert.Equal("Bålsta", d.Destination));
    }

    [Fact]
    public async Task Configured_site_id_skips_the_site_lookup()
    {
        var handler = Sl();
        var stop = new TransitStopOptions { Name = "anything", SiteId = 1002 };

        await Provider(handler, stop).FetchAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(handler.Requests, u => u.AbsolutePath == "/v1/sites");
    }

    [Fact]
    public async Task Unknown_stop_suggests_similar_names_without_hiding_the_other_stop()
    {
        var wrong = new TransitStopOptions { Name = "Tungelsta station" };

        var board = (TransitBoard)await Provider(Sl(), wrong, Bus).FetchAsync(TestContext.Current.CancellationToken);

        Assert.Contains("Tungelsta skola (1002)", board.Stops[0].Error, StringComparison.Ordinal);
        Assert.Null(board.Stops[1].Error);
    }

    [Fact]
    public async Task All_stops_failing_fails_the_widget()
    {
        var handler = new StubHttpHandler().OnStatus("/v1/", HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<WidgetSourceException>(() => Provider(handler, Train).FetchAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task No_stops_is_not_configured()
    {
        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() => Provider(Sl()).FetchAsync(TestContext.Current.CancellationToken));
    }
}
