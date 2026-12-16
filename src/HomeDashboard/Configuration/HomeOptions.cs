using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>Where the home is. Used for weather, sunrise and sunset, and local time.</summary>
public sealed class HomeOptions
{
    public const string SectionName = "Home";

    public string Name { get; set; } = "Home";

    [Range(-90, 90)]
    public double Latitude { get; set; }

    [Range(-180, 180)]
    public double Longitude { get; set; }

    /// <summary>IANA zone; Windows ids such as "W. Europe Standard Time" also work.</summary>
    [Required]
    public string TimeZone { get; set; } = "Europe/Stockholm";
}
