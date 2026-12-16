using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>SMHI open data point forecast (SNOW1gv1). Position comes from <see cref="HomeOptions"/>.</summary>
public sealed class WeatherOptions
{
    public const string SectionName = "Weather";

    [Required]
    public Uri BaseUrl { get; set; } = new("https://opendata-download-metfcst.smhi.se/api/category/snow1g/version/1/");

    [Range(1, 48)]
    public int HourlyCount { get; set; } = 12;

    [Range(1, 9)]
    public int DailyCount { get; set; } = 5;
}
