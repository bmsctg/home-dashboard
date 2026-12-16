using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

public enum WasteSourceKind
{
    /// <summary>Repeating schedules typed into <see cref="WasteOptions.Schedules"/>.</summary>
    Manual,

    /// <summary>SRV återvinning's pickup calendar (Haninge, Huddinge, Botkyrka, Nynäshamn, Salem), looked up by address.</summary>
    Srv,
}

/// <summary>Waste collection days, from SRV återvinning by address or from manual schedules.</summary>
public sealed class WasteOptions
{
    public const string SectionName = "Waste";

    public WasteSourceKind Source { get; set; } = WasteSourceKind.Manual;

    public SrvWasteOptions Srv { get; init; } = new();

    public IList<WasteScheduleOptions> Schedules { get; init; } = [];

    /// <summary>Optional icon per waste type name (or part of it), e.g. "Mat" -> "🍎". Overrides the built-in guesses.</summary>
    public IDictionary<string, string> Icons { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public sealed class SrvWasteOptions
{
    [Required]
    public Uri BaseUrl { get; set; } = new("https://www.srvatervinning.se/rest-api/core/");

    /// <summary>Street and number as on srvatervinning.se, without postal code or city, e.g. "Exempelvägen 10".</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>Postal town in capitals, e.g. "TUNGELSTA". Needed when the street exists in several towns.</summary>
    public string City { get; set; } = string.Empty;
}

public sealed class WasteScheduleOptions
{
    /// <summary>e.g. "Mat & restavfall" or "Förpackningar".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    public string Icon { get; set; } = "🗑️";

    /// <summary>Any past or future pickup date.</summary>
    public DateOnly FirstDate { get; set; }

    [Range(1, 52)]
    public int IntervalWeeks { get; set; } = 2;
}
