using System.Text.Json.Serialization;

namespace HomeDashboard.Widgets.Electricity;

[JsonConverter(typeof(JsonStringEnumConverter<PriceLevel>))]
public enum PriceLevel
{
    Cheap,
    Normal,
    Expensive,
}

/// <summary>Data pushed for the <c>electricity-price</c> tile. Prices in SEK/kWh as configured (spot, markup, VAT).</summary>
public sealed record ElectricityPrices(
    string Area,
    bool IncludesVat,
    decimal? Current,
    PriceLevel? CurrentLevel,
    PriceStats Today,
    IReadOnlyList<HourPrice> Hours,
    PriceWindow? CheapestWindow,
    HourPrice? NextExpensiveHour,
    bool TomorrowPublished);

public sealed record PriceStats(decimal Min, decimal Max, decimal Average);

public sealed record HourPrice(DateTimeOffset Start, decimal Price, PriceLevel Level, bool InCheapestWindow, bool IsCurrent);

public sealed record PriceWindow(DateTimeOffset Start, DateTimeOffset End, decimal Average);
