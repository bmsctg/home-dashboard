namespace HomeDashboard.Configuration;

/// <summary>
/// Tuya Wi-Fi smart plugs on the home network, controlled locally (no cloud). Keep the local keys out of
/// appsettings.json: <c>scripts/set-plug-keys.ps1</c> stores them in the service's environment or user secrets.
/// </summary>
public sealed class PlugOptions
{
    public const string SectionName = "Plugs";

    public IList<PlugDevice> Devices { get; } = [];

    /// <summary>How often each plug is read. Energy is power added up over time, so keep this short.</summary>
    public int PollSeconds { get; set; } = 10;

    /// <summary>Data points of the common Tuya plug schema. Change them only for a plug that uses other numbers.</summary>
    public string SwitchDp { get; set; } = "1";

    public string CurrentDp { get; set; } = "18";

    public string PowerDp { get; set; } = "19";

    public string VoltageDp { get; set; } = "20";
}

public sealed class PlugDevice
{
    /// <summary>Shown on the dashboard, e.g. "Washing machine".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Tuya device id (gwId / devId), about 20 characters.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The 16-character local key. A secret: anyone with it can switch the plug.</summary>
    public string LocalKey { get; set; } = string.Empty;

    /// <summary>Address to use until the plug's own network announcement is heard (announcements win: addresses change).</summary>
    public string? Ip { get; set; }

    /// <summary>Protocol version (3.3 or 3.4) to use until an announcement is heard.</summary>
    public string? Version { get; set; }
}
