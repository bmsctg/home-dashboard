using System.Globalization;
using System.Net;
using System.Net.Http.Json;

namespace HomeDashboard.Widgets.Electricity;

/// <summary>GET {base}/YYYY/MM-DD_SE3.json on elprisetjustnu.se.</summary>
internal sealed class ElprisClient(HttpClient http) : IElectricityPriceClient
{
    public async Task<IReadOnlyList<PricePoint>?> GetDayAsync(DateOnly date, string area, CancellationToken cancellationToken)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"{date:yyyy}/{date:MM-dd}_{area}.json");
        using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var entries = await response.Content.ReadFromJsonAsync<List<ElprisEntry>>(cancellationToken).ConfigureAwait(false) ?? [];
        return [.. entries.Select(e => new PricePoint(e.TimeStart, e.TimeEnd, e.SekPerKwh))];
    }
}
