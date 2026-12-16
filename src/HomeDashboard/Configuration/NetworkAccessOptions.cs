namespace HomeDashboard.Configuration;

/// <summary>
/// Which client addresses may use the dashboard. The default is this machine, private LANs and the Tailscale
/// range, so the dashboard is never public even if a port is forwarded by mistake.
/// </summary>
public sealed class NetworkAccessOptions
{
    public const string SectionName = "NetworkAccess";

    /// <summary>CIDR ranges, e.g. "192.168.1.0/24". Configuration replaces this list, it does not merge.</summary>
    public IList<string> AllowedNetworks { get; init; } = [];

    public static IReadOnlyList<string> Defaults { get; } =
    [
        "127.0.0.0/8",
        "::1/128",
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "fe80::/10",
        "100.64.0.0/10",       // Tailscale IPv4
        "fd7a:115c:a1e0::/48", // Tailscale IPv6
    ];
}
