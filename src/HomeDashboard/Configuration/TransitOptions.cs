using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>SL real-time departures (Trafiklab "SL Transport" API, no key needed).</summary>
public sealed class TransitOptions
{
    public const string SectionName = "Transit";

    [Required]
    public Uri BaseUrl { get; set; } = new("https://transport.integration.sl.se/v1/");

    /// <summary>How far ahead to ask for departures.</summary>
    [Range(10, 180)]
    public int ForecastMinutes { get; set; } = 60;

    /// <summary>Show where a vehicle is once it is at least this many minutes late (see <see cref="TransitStopOptions.TrackStops"/>).</summary>
    [Range(1, 60)]
    public int LocateWhenLateMinutes { get; set; } = 2;

    public IList<TransitStopOptions> Stops { get; init; } = [];
}

public sealed class TransitStopOptions
{
    /// <summary>The SL site name, e.g. "Tungelsta". Used to look up <see cref="SiteId"/> when that is not set.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The SL site id. Optional; set it to skip the name lookup.</summary>
    public int? SiteId { get; set; }

    /// <summary>Heading shown on the tile; defaults to <see cref="Name"/>.</summary>
    public string? Label { get; set; }

    /// <summary>SL transport modes to show: TRAIN, BUS, METRO, TRAM, SHIP, FERRY, TAXI. Empty shows all.</summary>
    public IList<string> TransportModes { get; init; } = [];

    /// <summary>Line designations to show, e.g. "43" or "831". Empty shows all.</summary>
    public IList<string> Lines { get; init; } = [];

    /// <summary>1 or 2 to show one direction only. Null shows both.</summary>
    public int? DirectionCode { get; set; }

    /// <summary>
    /// SL site names along the lines, in any order and for both directions. Used to tell where a late vehicle is.
    /// Each one costs about a request a minute while something is late. Empty turns this off.
    /// </summary>
    public IList<string> TrackStops { get; init; } = [];

    [Range(1, 20)]
    public int MaxDepartures { get; set; } = 6;

    public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Name : Label;
}
