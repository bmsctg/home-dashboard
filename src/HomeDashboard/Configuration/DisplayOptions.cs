namespace HomeDashboard.Configuration;

/// <summary>Presentation settings sent to the browser with the <c>today</c> tile.</summary>
public sealed class DisplayOptions
{
    public const string SectionName = "Display";

    /// <summary>Dim the screen between these local times. Equal values disable night mode.</summary>
    public TimeOnly NightStart { get; set; } = new(22, 30);

    public TimeOnly NightEnd { get; set; } = new(6, 30);

    /// <summary>BCP 47 locale for dates and numbers in the browser, e.g. "sv-SE" or "en-GB".</summary>
    public string Locale { get; set; } = "sv-SE";
}
