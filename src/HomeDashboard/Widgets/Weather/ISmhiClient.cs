namespace HomeDashboard.Widgets.Weather;

internal interface ISmhiClient
{
    Task<IReadOnlyList<SmhiForecastStep>> GetPointForecastAsync(double latitude, double longitude, CancellationToken cancellationToken);
}
