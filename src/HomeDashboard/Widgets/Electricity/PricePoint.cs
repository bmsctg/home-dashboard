using System.Text.Json.Serialization;

namespace HomeDashboard.Widgets.Electricity;

/// <summary>One price period (15 minutes since 2025-10-01, one hour before), price in SEK/kWh.</summary>
internal sealed record PricePoint(DateTimeOffset Start, DateTimeOffset End, decimal SekPerKwh);

/// <summary>Wire model of elprisetjustnu.se: prices exclude VAT and fees.</summary>
internal sealed record ElprisEntry(
    [property: JsonPropertyName("SEK_per_kWh")] decimal SekPerKwh,
    [property: JsonPropertyName("time_start")] DateTimeOffset TimeStart,
    [property: JsonPropertyName("time_end")] DateTimeOffset TimeEnd);
