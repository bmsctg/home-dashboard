namespace HomeDashboard.Configuration;

public enum ConsumptionSourceKind
{
    /// <summary>No meter connected yet; the tile explains the options.</summary>
    None,

    /// <summary>HomeWizard Wi-Fi P1 meter, local API v1 (enable "Local API" in the HomeWizard app).</summary>
    HomeWizard,
}

/// <summary>Household electricity use. Add a new <see cref="ConsumptionSourceKind"/> plus an IConsumptionSource for other meters.</summary>
public sealed class ConsumptionOptions
{
    public const string SectionName = "Consumption";

    public ConsumptionSourceKind Source { get; set; } = ConsumptionSourceKind.None;

    /// <summary>LAN address of the HomeWizard P1 meter, e.g. 192.168.1.60.</summary>
    public string HomeWizardHost { get; set; } = string.Empty;
}
