using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>Prayer times from Islamiska Förbundet i Sverige (IFIS).</summary>
public sealed class PrayerTimesOptions
{
    public const string SectionName = "PrayerTimes";

    /// <summary>The IFIS monthly table page. Without a city choice it shows Stockholm, the closest city to Haninge.</summary>
    [Required]
    public Uri Url { get; set; } = new("https://www.islamiskaforbundet.se/bonetider/");

    /// <summary>Shown next to the times so it is clear which city's table is used.</summary>
    public string City { get; set; } = "Stockholm";
}
