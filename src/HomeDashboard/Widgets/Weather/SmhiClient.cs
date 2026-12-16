using System.Globalization;

namespace HomeDashboard.Widgets.Weather;

/// <summary>Typed HTTP client for the SMHI point forecast.</summary>
internal sealed class SmhiClient(HttpClient http) : ISmhiClient
{
    public async Task<IReadOnlyList<SmhiForecastStep>> GetPointForecastAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        // SMHI accepts at most 6 decimals.
        var path = string.Create(CultureInfo.InvariantCulture, $"geotype/point/lon/{Math.Round(longitude, 4)}/lat/{Math.Round(latitude, 4)}/data.json");
        using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            return SmhiForecastParser.Parse(stream);
        }
    }
}
