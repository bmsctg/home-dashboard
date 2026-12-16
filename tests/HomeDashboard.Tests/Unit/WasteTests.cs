using System.Globalization;
using System.Net;
using System.Text.Json;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Waste;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class WasteTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Srv_queries_by_escaped_address_and_upper_case_city()
    {
        var handler = new StubHttpHandler().OnFile("/rest-api/core/sewagePickup/search", "srv-search.json");

        await Srv(handler, "Exempelvägen 10", "Tungelsta").GetCollectionsAsync(Today, _ct);

        Assert.Equal("?query=Exempelv%C3%A4gen%2010&city=TUNGELSTA", handler.Requests[0].Query);
    }

    [Fact]
    public async Task Srv_picks_the_matching_address_and_keeps_only_future_valid_dates()
    {
        var handler = new StubHttpHandler().OnFile("/rest-api/core/sewagePickup/search", "srv-search.json");

        var collections = await Srv(handler, "Exempelvägen 10", "TUNGELSTA").GetCollectionsAsync(Today, _ct);

        Assert.DoesNotContain(collections, c => c.Type == "Restavfall");
        Assert.DoesNotContain(collections, c => c.Date < Today);
        Assert.Equal(6, collections.Count);
    }

    [Fact]
    public void Srv_without_results_names_the_address()
    {
        using var document = JsonDocument.Parse("""{"results":[]}""");

        var ex = Assert.Throws<WidgetSourceException>(() => SrvWasteScheduleSource.Parse(document.RootElement, "Nowhere 1", Today));

        Assert.Contains("Nowhere 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Srv_without_address_is_not_configured()
    {
        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() =>
            Srv(new StubHttpHandler(), "", "").GetCollectionsAsync(Today, _ct));
    }

    [Fact]
    public async Task Srv_http_failure_surfaces_for_the_stale_marker()
    {
        var handler = new StubHttpHandler().OnStatus("/", HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<HttpRequestException>(() => Srv(handler, "Exempelvägen 10", "").GetCollectionsAsync(Today, _ct));
    }

    [Fact]
    public async Task Widget_shows_the_next_pickup_per_type_soonest_first_with_icons()
    {
        var handler = new StubHttpHandler().OnFile("/rest-api/core/sewagePickup/search", "srv-search.json");
        var options = new WasteOptions { Srv = { Address = "Exempelvägen 10", City = "TUNGELSTA" } };
        options.Icons["kärl 2"] = "📦";
        var provider = new WasteProvider(Srv(handler, options), TestClock.Create().Clock, Options.Create(options));

        var result = (WastePickups)await provider.FetchAsync(_ct);

        Assert.Equal(
            [("Matavfall", "🍎", 0), ("Kärl 370 liter fyrfack kärl 1", "♻️", 7), ("Kärl 370 liter fyrfack kärl 2", "📦", 14)],
            result.Upcoming.Select(p => (p.Name, p.Icon, p.DaysUntil)));
    }

    [Theory]
    [InlineData("2026-12-02", 2, "2026-12-15", "2026-12-16")]
    [InlineData("2026-12-16", 2, "2026-12-15", "2026-12-16")]
    [InlineData("2026-12-15", 1, "2026-12-15", "2026-12-15")]
    [InlineData("2027-03-01", 4, "2026-12-15", "2027-01-04")]
    public void Manual_next_pickup_follows_the_series_in_both_directions(string anchor, int weeks, string today, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected, CultureInfo.InvariantCulture),
            ManualWasteScheduleSource.NextPickup(DateOnly.Parse(anchor, CultureInfo.InvariantCulture), weeks, DateOnly.Parse(today, CultureInfo.InvariantCulture)));

    [Fact]
    public async Task Manual_schedules_keep_their_own_icons()
    {
        var options = new WasteOptions
        {
            Schedules =
            [
                new WasteScheduleOptions { Name = "Packaging", Icon = "📦", FirstDate = new DateOnly(2026, 12, 22), IntervalWeeks = 4 },
                new WasteScheduleOptions { Name = "Food", FirstDate = new DateOnly(2026, 12, 2), IntervalWeeks = 2 },
            ],
        };
        var provider = new WasteProvider(new ManualWasteScheduleSource(Options.Create(options)), TestClock.Create().Clock, Options.Create(options));

        var result = (WastePickups)await provider.FetchAsync(_ct);

        Assert.Equal([("Food", "🗑️", 1), ("Packaging", "📦", 7)], result.Upcoming.Select(p => (p.Name, p.Icon, p.DaysUntil)));
    }

    [Fact]
    public async Task Manual_without_schedules_is_not_configured()
    {
        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() =>
            new ManualWasteScheduleSource(Options.Create(new WasteOptions())).GetCollectionsAsync(Today, _ct));
    }

    private static SrvWasteScheduleSource Srv(StubHttpHandler handler, string address, string city) =>
        Srv(handler, new WasteOptions { Srv = { Address = address, City = city } });

    private static SrvWasteScheduleSource Srv(StubHttpHandler handler, WasteOptions options) =>
        new(handler.CreateClient("https://srv.test/rest-api/core/"), Options.Create(options));
}
