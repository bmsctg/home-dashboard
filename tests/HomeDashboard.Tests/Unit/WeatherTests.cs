using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Weather;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class WeatherTests
{
    [Fact]
    public void Parser_reads_snow1g_fields_and_treats_9999_as_missing()
    {
        using var json = TestData.Open("smhi.json");

        var steps = SmhiForecastParser.Parse(json);

        Assert.True(steps.Count > 48);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 6, 0, 0, TimeSpan.Zero), steps[0].Time);
        Assert.Equal(6, steps[0].Symbol);
        Assert.NotNull(steps[0].Temperature);
        Assert.Equal(7.1, steps[0].WindGust);
        Assert.Equal(88, steps[0].RelativeHumidity);
    }

    [Fact]
    public void Parser_rejects_a_response_without_time_series()
    {
        using var json = new MemoryStream("{\"foo\":1}"u8.ToArray());

        Assert.Throws<System.Text.Json.JsonException>(() => SmhiForecastParser.Parse(json));
    }

    [Fact]
    public void Report_starts_at_the_current_hour_and_has_the_requested_counts()
    {
        using var json = TestData.Open("smhi.json");
        var (clock, _) = TestClock.Create();

        var report = WeatherReportBuilder.Build(SmhiForecastParser.Parse(json), clock, hourlyCount: 12, dailyCount: 5);

        Assert.Equal(12, report.Hourly.Count);
        Assert.Equal(TestClock.Local(7), report.Hourly[0].Time);
        Assert.Equal(5, report.Daily.Count);
        Assert.Equal(new DateOnly(2026, 12, 15), report.Daily[0].Date);
        Assert.All(report.Daily, d => Assert.True(d.Min <= d.Max));
        Assert.Equal(WeatherSymbols.Describe(report.Now.Symbol), report.Now.Description);
        Assert.True(report.Now.FeelsLike <= report.Now.Temperature);
        Assert.All(report.Hourly, h => Assert.NotNull(h.FeelsLike));
    }

    [Fact]
    public void Daily_precipitation_weights_rates_by_step_length()
    {
        var (clock, _) = TestClock.Create();
        var start = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
        SmhiForecastStep Step(int hours, double rate) => new(start.AddHours(hours), 1, 2, 3, rate, 80, 18);

        var report = WeatherReportBuilder.Build([Step(0, 1), Step(1, 1), Step(7, 0.5)], clock, 3, 2);

        Assert.Equal(1 + 1 + 3, report.Daily.Single(d => d.Date == new DateOnly(2026, 12, 16)).Precipitation);
    }

    [Theory]
    [InlineData(1, "Clear sky")]
    [InlineData(27, "Heavy snowfall")]
    [InlineData(0, "Unknown")]
    [InlineData(null, "Unknown")]
    public void Symbols_cover_codes_1_to_27(int? code, string expected) =>
        Assert.Equal(expected, WeatherSymbols.Describe(code));

    [Fact]
    public async Task Provider_requires_a_position()
    {
        var (clock, _) = TestClock.Create();
        var provider = new WeatherProvider(new SmhiClient(new HttpClient()), clock,
            Options.Create(new HomeOptions()), Options.Create(new WeatherOptions()));

        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() => provider.FetchAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Client_builds_the_point_path_with_invariant_decimals()
    {
        var handler = new StubHttpHandler().OnFile("/api/", "smhi.json");
        var client = new SmhiClient(handler.CreateClient("https://smhi.test/api/category/snow1g/version/1/"));

        await client.GetPointForecastAsync(59.10274, 18.04651, TestContext.Current.CancellationToken);

        Assert.Equal("/api/category/snow1g/version/1/geotype/point/lon/18.0465/lat/59.1027/data.json", handler.Requests[0].AbsolutePath);
    }

    [Theory]
    [InlineData(-5, 5, 80, -11.2)]   // Cold and windy: wind chill (18 km/h).
    [InlineData(0, 10, 80, -7.1)]    // 36 km/h.
    [InlineData(10, 3, 80, 8.5)]     // Mild: barely any chill.
    [InlineData(-5, 1, 80, -5.0)]    // Calm (under 4.8 km/h): no chill.
    [InlineData(15, 8, 80, 15.0)]    // Above 10 °C: no chill.
    [InlineData(32, 2, 70, 40.4)]    // Hot and humid: heat index.
    [InlineData(32, 2, 30, 32.0)]    // Hot but dry: no heat index.
    public void Feels_like_uses_wind_chill_in_the_cold_and_heat_index_when_hot_and_humid(double t, double wind, double rh, double expected)
    {
        Assert.Equal(expected, ApparentTemperature.FeelsLike(t, wind, rh)!.Value, precision: 1);
    }

    [Fact]
    public void Feels_like_needs_a_temperature_and_copes_with_missing_wind_or_humidity()
    {
        Assert.Null(ApparentTemperature.FeelsLike(null, 5, 80));
        Assert.Equal(-5, ApparentTemperature.FeelsLike(-5, null, null));
        Assert.Equal(30, ApparentTemperature.FeelsLike(30, 2, null));
    }
}
