using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>Nord Pool day-ahead spot prices from elprisetjustnu.se (free, no key).</summary>
public sealed class ElectricityPriceOptions
{
    public const string SectionName = "ElectricityPrice";

    [Required]
    public Uri BaseUrl { get; set; } = new("https://www.elprisetjustnu.se/api/v1/prices/");

    /// <summary>Bidding zone: SE1, SE2, SE3 or SE4.</summary>
    [RegularExpression("^SE[1-4]$")]
    public string Area { get; set; } = "SE3";

    /// <summary>Your per-kWh add-ons in SEK (supplier markup, energy tax, grid transfer) to show the real price. 0 shows spot only.</summary>
    [Range(0, 10)]
    public decimal MarkupSekPerKwh { get; set; }

    /// <summary>Apply VAT on top of spot plus markup.</summary>
    public bool IncludeVat { get; set; } = true;

    [Range(0, 100)]
    public decimal VatPercent { get; set; } = 25;

    /// <summary>Length of the "cheapest window" to look for, e.g. 3 h for a dishwasher plus a wash.</summary>
    [Range(1, 12)]
    public int CheapWindowHours { get; set; } = 3;

    /// <summary>An hour is cheap below this share of the day's average, and expensive above <see cref="ExpensiveRatio"/>.</summary>
    [Range(0.1, 1)]
    public double CheapRatio { get; set; } = 0.8;

    [Range(1, 5)]
    public double ExpensiveRatio { get; set; } = 1.25;

    /// <summary>Prices below this (SEK/kWh, after markup and VAT) never count as expensive, so a flat cheap day stays calm.</summary>
    [Range(0, 10)]
    public decimal ExpensiveFloorSekPerKwh { get; set; } = 1.0m;
}
