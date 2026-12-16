using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Weather;

/// <summary>SMHI forecast for the home position.</summary>
internal sealed class WeatherProvider(ISmhiClient client, HomeClock clock, IOptions<HomeOptions> home, IOptions<WeatherOptions> options)
    : IWidgetProvider
{
    public const string WidgetKey = "weather";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(15);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var location = home.Value;
        if (location is { Latitude: 0, Longitude: 0 })
        {
            throw new WidgetNotConfiguredException("Set Home:Latitude and Home:Longitude.");
        }

        var steps = await client.GetPointForecastAsync(location.Latitude, location.Longitude, cancellationToken).ConfigureAwait(false);
        return WeatherReportBuilder.Build(steps, clock, options.Value.HourlyCount, options.Value.DailyCount);
    }
}
