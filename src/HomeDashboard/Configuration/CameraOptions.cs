using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

/// <summary>
/// A camera tile. Browsers cannot play RTSP, so point <see cref="SnapshotUrl"/> at something that serves JPEG
/// frames, e.g. go2rtc's <c>http://127.0.0.1:1984/api/frame.jpeg?src=door</c>. The dashboard proxies it, so the
/// camera never needs to be reachable from the phone.
/// </summary>
public sealed class CameraOptions
{
    public const string SectionName = "Camera";

    public string Name { get; set; } = "Camera";

    /// <summary>Empty shows a placeholder tile. May contain credentials: keep it out of appsettings.json.</summary>
    public string SnapshotUrl { get; set; } = string.Empty;

    /// <summary>Optional page to open full screen (e.g. go2rtc's stream.html) when the tile is tapped.</summary>
    public string? LiveUrl { get; set; }

    [Range(1, 300)]
    public int RefreshSeconds { get; set; } = 5;
}
