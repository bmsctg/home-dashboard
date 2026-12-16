using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace HomeDashboard.Widgets.Consumption;

/// <summary>
/// HomeWizard Wi-Fi P1 meter, local API v1: <c>GET http://{host}/api/v1/data</c> (no authentication, LAN only;
/// <c>/api</c> itself only returns device info). Some firmware omits <c>total_power_import_kwh</c>; the tariff
/// counters T1-T4 are summed instead.
/// </summary>
internal sealed class HomeWizardP1Source(HttpClient http) : IConsumptionSource
{
    public async Task<MeterReading> ReadAsync(CancellationToken cancellationToken)
    {
        var data = await http.GetFromJsonAsync<HomeWizardData>("api/v1/data", cancellationToken).ConfigureAwait(false)
                   ?? throw new Core.WidgetSourceException("HomeWizard meter sent no data.");

        return new MeterReading(data.ActivePowerW, data.TotalImport, data.TotalPowerExportKwh);
    }

    private sealed record HomeWizardData(
        [property: JsonPropertyName("active_power_w")] double? ActivePowerW,
        [property: JsonPropertyName("total_power_import_kwh")] double? TotalPowerImportKwh,
        [property: JsonPropertyName("total_power_import_t1_kwh")] double? T1,
        [property: JsonPropertyName("total_power_import_t2_kwh")] double? T2,
        [property: JsonPropertyName("total_power_import_t3_kwh")] double? T3,
        [property: JsonPropertyName("total_power_import_t4_kwh")] double? T4,
        [property: JsonPropertyName("total_power_export_kwh")] double? TotalPowerExportKwh)
    {
        public double? TotalImport => TotalPowerImportKwh
            ?? (T1 is null && T2 is null ? null : (T1 ?? 0) + (T2 ?? 0) + (T3 ?? 0) + (T4 ?? 0));
    }
}
