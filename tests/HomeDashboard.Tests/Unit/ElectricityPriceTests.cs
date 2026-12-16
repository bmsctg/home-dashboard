using System.Net;
using HomeDashboard.Configuration;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Electricity;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class ElectricityPriceTests
{
    private static ElectricityPriceOptions SpotOnly => new() { IncludeVat = false, MarkupSekPerKwh = 0, CheapWindowHours = 3 };

    private static PricePoint Hour(int hour, decimal price, int day = 0) =>
        new(TestClock.Local(0, 0, day).AddHours(hour), TestClock.Local(0, 0, day).AddHours(hour + 1), price);

    [Theory]
    [InlineData(1.00, 0, false, 1.00)]
    [InlineData(1.00, 0, true, 1.25)]
    [InlineData(1.00, 0.5, true, 1.875)]
    public void Consumer_price_adds_markup_then_vat(decimal spot, decimal markup, bool vat, decimal expected) =>
        Assert.Equal(expected, PriceAnalyzer.ConsumerPrice(spot, new ElectricityPriceOptions { MarkupSekPerKwh = markup, IncludeVat = vat }));

    [Fact]
    public void Quarter_hour_prices_are_averaged_per_hour()
    {
        var start = TestClock.Local(10);
        PricePoint Quarter(int q, decimal p) => new(start.AddMinutes(15 * q), start.AddMinutes(15 * (q + 1)), p);

        var hours = PriceAnalyzer.ToHourly([Quarter(0, 1), Quarter(1, 2), Quarter(2, 3), Quarter(3, 4), Quarter(4, 10)], SpotOnly);

        Assert.Equal([(start, 2.5m), (start.AddHours(1), 10m)], hours);
    }

    [Fact]
    public void Cheapest_window_is_the_lowest_contiguous_average()
    {
        var hours = new[] { 5m, 1m, 9m, 2m, 2m, 2m, 8m }.Select((p, i) => (TestClock.Local(i), p)).ToList();

        var window = PriceAnalyzer.FindCheapestWindow(hours, 3);

        Assert.NotNull(window);
        Assert.Equal(TestClock.Local(3), window.Start);
        Assert.Equal(TestClock.Local(6), window.End);
        Assert.Equal(2m, window.Average);
    }

    [Fact]
    public void Cheapest_window_skips_gaps_and_needs_enough_hours()
    {
        var gappy = new[] { (TestClock.Local(1), 1m), (TestClock.Local(5), 1m), (TestClock.Local(6), 3m), (TestClock.Local(7), 3m) };

        Assert.Equal(TestClock.Local(5), PriceAnalyzer.FindCheapestWindow(gappy, 3)!.Start);
        Assert.Null(PriceAnalyzer.FindCheapestWindow(gappy.Take(2).ToList(), 3));
    }

    [Fact]
    public void Analysis_marks_current_levels_window_and_next_expensive_hour()
    {
        var (clock, _) = TestClock.Create(TestClock.Local(7, 30));
        var prices = Enumerable.Range(0, 24).Select(h => Hour(h, h is >= 17 and < 19 ? 3m : h is >= 1 and < 4 ? 0.2m : 1m)).ToList();

        var result = PriceAnalyzer.Analyze(prices, clock.UtcNow, clock, SpotOnly, tomorrowPublished: false);

        Assert.Equal(1m, result.Current);
        Assert.Equal(PriceLevel.Normal, result.CurrentLevel);
        Assert.True(result.Hours.Single(h => h.IsCurrent).Start == TestClock.Local(7));
        Assert.Equal(PriceLevel.Cheap, result.Hours.Single(h => h.Start == TestClock.Local(2)).Level);
        Assert.Equal(TestClock.Local(17), result.NextExpensiveHour!.Start);
        Assert.Equal(new PriceStats(0.2m, 3m, 1.067m), result.Today);

        // The cheap night is already past, so the window is the cheapest stretch still ahead.
        Assert.NotNull(result.CheapestWindow);
        Assert.True(result.CheapestWindow.Start >= TestClock.Local(7));
        Assert.Equal(3, result.Hours.Count(h => h.InCheapestWindow));
    }

    [Fact]
    public void Expensive_needs_the_absolute_floor_too()
    {
        var (clock, _) = TestClock.Create();
        var cheapDay = Enumerable.Range(0, 24).Select(h => Hour(h, h == 18 ? 0.5m : 0.1m)).ToList();

        var result = PriceAnalyzer.Analyze(cheapDay, clock.UtcNow, clock, SpotOnly, false);

        Assert.DoesNotContain(result.Hours, h => h.Level == PriceLevel.Expensive);
    }

    [Fact]
    public async Task Provider_reads_today_and_tomorrow_from_the_dated_files()
    {
        var handler = new StubHttpHandler()
            .OnFile("/api/v1/prices/2026/12-15_SE3.json", "elpris-2026-12-15_SE3.json")
            .OnFile("/api/v1/prices/2026/12-16_SE3.json", "elpris-2026-12-16_SE3.json");
        var provider = new ElectricityPriceProvider(
            new ElprisClient(handler.CreateClient("https://elpris.test/api/v1/prices/")),
            TestClock.Create().Clock,
            Options.Create(new ElectricityPriceOptions()));

        var result = (ElectricityPrices)await provider.FetchAsync(TestContext.Current.CancellationToken);

        Assert.True(result.TomorrowPublished);
        Assert.Equal(48, result.Hours.Count);
        Assert.NotNull(result.Current);
        Assert.True(result.IncludesVat);
    }

    [Fact]
    public async Task Tomorrow_not_published_yet_is_not_an_error()
    {
        var handler = new StubHttpHandler()
            .OnFile("/api/v1/prices/2026/12-15_SE3.json", "elpris-2026-12-15_SE3.json")
            .OnStatus("/api/v1/prices/2026/12-16", HttpStatusCode.NotFound);
        var provider = new ElectricityPriceProvider(
            new ElprisClient(handler.CreateClient("https://elpris.test/api/v1/prices/")),
            TestClock.Create().Clock,
            Options.Create(new ElectricityPriceOptions()));

        var result = (ElectricityPrices)await provider.FetchAsync(TestContext.Current.CancellationToken);

        Assert.False(result.TomorrowPublished);
        Assert.Equal(24, result.Hours.Count);
    }
}
