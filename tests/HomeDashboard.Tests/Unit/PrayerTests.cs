using System.Net;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Prayer;

namespace HomeDashboard.Tests.Unit;

public sealed class PrayerTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);

    private static readonly PrayerDay Fixture15 = new(
        new TimeOnly(5, 58), new TimeOnly(8, 38), new TimeOnly(11, 50), new TimeOnly(12, 52), new TimeOnly(14, 46), new TimeOnly(16, 58));

    private static readonly PrayerDay Tomorrow = Fixture15 with { Fajr = new TimeOnly(5, 59) };

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public void Parser_finds_the_table_by_its_column_names_and_reads_every_day()
    {
        var days = IfisPrayerTableParser.Parse(TestData.Text("ifis-bonetider.html"), 2026, 12);

        Assert.Equal(31, days.Count);
        Assert.Equal(Fixture15, days[Today]);
    }

    [Fact]
    public void Parser_accepts_dotted_times_and_extra_columns()
    {
        var rows = string.Concat(Enumerable.Range(1, 28).Select(d =>
            $"<tr><td>{d} feb</td><td>Lör</td><td>05.10</td><td>07.30</td><td>12.00</td><td>13.40</td><td>16.20</td><td>18.30</td></tr>"));
        var html = $"<table><tr><th>Datum</th><th>Dag</th><th>Fajr</th><th>Shuruk</th><th>Dhohr</th><th>Asr</th><th>Magrib</th><th>Isha</th></tr>{rows}</table>";

        var days = IfisPrayerTableParser.Parse(html, 2027, 2);

        Assert.Equal(28, days.Count);
        Assert.Equal(new TimeOnly(5, 10), days[new DateOnly(2027, 2, 1)].Fajr);
        Assert.Equal(new TimeOnly(18, 30), days[new DateOnly(2027, 2, 28)].Isha);
    }

    [Fact]
    public void Parser_rejects_a_page_without_the_table()
    {
        Assert.Throws<WidgetSourceException>(() =>
            IfisPrayerTableParser.Parse("<html><body><table><tr><td>Stockholm</td></tr></table></body></html>", 2026, 12));
    }

    [Theory]
    [InlineData(4, 30, "Isha", "Fajr")]    // before Fajr: last night's Isha is still current
    [InlineData(5, 58, "Fajr", "Dhohr")]   // exactly at Fajr
    [InlineData(9, 0, null, "Dhohr")]      // after sunrise there is no prayer until Dhohr
    [InlineData(12, 0, "Dhohr", "Asr")]
    [InlineData(13, 30, "Asr", "Magrib")]
    [InlineData(15, 0, "Magrib", "Isha")]
    public void Build_highlights_the_prayer_whose_time_has_started(int hour, int minute, string? current, string next)
    {
        var (clock, _) = TestClock.Create(TestClock.Local(hour, minute).ToUniversalTime());

        var result = PrayerProvider.Build(Today, Fixture15, Tomorrow, clock, "Stockholm");

        Assert.Equal(current, result.Current);
        Assert.Equal(next, result.Next?.Name);
        Assert.Equal(["Fajr", "Shuruk", "Dhohr", "Asr", "Magrib", "Isha"], result.Times.Select(t => t.Name));
        Assert.False(result.Times.Single(t => t.Name == "Shuruk").IsPrayer);
    }

    [Fact]
    public void Build_after_Isha_points_to_tomorrows_Fajr()
    {
        var (clock, _) = TestClock.Create(TestClock.Local(21, 0).ToUniversalTime());

        var result = PrayerProvider.Build(Today, Fixture15, Tomorrow, clock, "Stockholm");

        Assert.Equal("Isha", result.Current);
        Assert.Equal(TestClock.Local(5, 59, dayOffset: 1), result.Next!.Time);
    }

    [Fact]
    public void Build_after_Isha_without_tomorrow_has_no_next()
    {
        var (clock, _) = TestClock.Create(TestClock.Local(21, 0).ToUniversalTime());

        Assert.Null(PrayerProvider.Build(Today, Fixture15, null, clock, "Stockholm").Next);
    }

    [Fact]
    public void Build_converts_local_times_to_offsets()
    {
        var (clock, _) = TestClock.Create();

        var dhohr = PrayerProvider.Build(Today, Fixture15, Tomorrow, clock, "Stockholm").Times.Single(t => t.Name == "Dhohr");

        Assert.Equal(TestClock.Local(11, 50), dhohr.Time);
    }

    [Fact]
    public async Task Source_downloads_the_page_once_and_serves_later_reads_from_memory()
    {
        var handler = new StubHttpHandler().OnFile("/bonetider/", "ifis-bonetider.html", "text/html");
        var (clock, time) = TestClock.Create();
        using var http = handler.CreateClient("https://ifis.test/bonetider/");
        using var source = new IfisPrayerTimesSource(http, clock);

        var first = await source.GetDayAsync(Today, _ct);
        time.Advance(TimeSpan.FromHours(1));
        var second = await source.GetDayAsync(Today.AddDays(1), _ct);

        Assert.Equal(Fixture15, first);
        Assert.NotNull(second);
        Assert.Single(handler.Requests);
        Assert.Equal("/bonetider/", handler.Requests[0].AbsolutePath);
    }

    [Fact]
    public async Task Source_downloads_again_after_six_hours()
    {
        var handler = new StubHttpHandler().OnFile("/", "ifis-bonetider.html", "text/html");
        var (clock, time) = TestClock.Create();
        using var http = handler.CreateClient("https://ifis.test/bonetider/");
        using var source = new IfisPrayerTimesSource(http, clock);

        await source.GetDayAsync(Today, _ct);
        time.Advance(TimeSpan.FromHours(7));
        await source.GetDayAsync(Today, _ct);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Source_returns_null_for_a_day_outside_the_published_month()
    {
        var handler = new StubHttpHandler().OnFile("/", "ifis-bonetider.html", "text/html");
        var (clock, _) = TestClock.Create();
        using var http = handler.CreateClient("https://ifis.test/bonetider/");
        using var source = new IfisPrayerTimesSource(http, clock);

        Assert.Null(await source.GetDayAsync(new DateOnly(2027, 1, 1), _ct));
    }

    [Fact]
    public async Task Source_http_failure_surfaces_for_the_stale_marker()
    {
        var handler = new StubHttpHandler().OnStatus("/", HttpStatusCode.ServiceUnavailable);
        var (clock, _) = TestClock.Create();
        using var http = handler.CreateClient("https://ifis.test/bonetider/");
        using var source = new IfisPrayerTimesSource(http, clock);

        await Assert.ThrowsAsync<HttpRequestException>(() => source.GetDayAsync(Today, _ct));
    }
}
