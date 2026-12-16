using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>Private iCal (ICS) feeds: Outlook "Publish calendar" and Google "Secret address in iCal format".</summary>
public sealed class CalendarOptions
{
    public const string SectionName = "Calendar";

    [Range(1, 31)]
    public int DaysAhead { get; set; } = 7;

    [Range(1, 100)]
    public int MaxEvents { get; set; } = 20;

    /// <summary>Feeds keyed by a short name, e.g. "Work". URLs are secrets: keep them out of appsettings.json.</summary>
    public IDictionary<string, CalendarFeedOptions> Feeds { get; init; } =
        new Dictionary<string, CalendarFeedOptions>(StringComparer.OrdinalIgnoreCase);
}

public sealed class CalendarFeedOptions
{
    /// <summary>https:// or webcal:// ICS URL. Empty disables the feed.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>CSS colour for the feed's dot, e.g. "#4285f4".</summary>
    [RegularExpression("^#[0-9a-fA-F]{6}$")]
    public string Color { get; set; } = "#7aa2f7";
}
