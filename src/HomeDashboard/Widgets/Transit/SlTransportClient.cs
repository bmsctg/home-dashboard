using System.Globalization;
using System.Net.Http.Json;

namespace HomeDashboard.Widgets.Transit;

/// <summary>Typed HTTP client; base address, timeouts and retries come from DI registration.</summary>
internal sealed class SlTransportClient(HttpClient http) : ISlTransportClient
{
    public async Task<IReadOnlyList<SlSite>> GetSitesAsync(CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<SlSite>>("sites?expand=false", cancellationToken).ConfigureAwait(false) ?? [];

    public async Task<SlDeparturesResponse> GetDeparturesAsync(int siteId, int forecastMinutes, CancellationToken cancellationToken)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"sites/{siteId}/departures?forecast={forecastMinutes}");
        return await http.GetFromJsonAsync<SlDeparturesResponse>(path, cancellationToken).ConfigureAwait(false)
               ?? new SlDeparturesResponse([], []);
    }
}
