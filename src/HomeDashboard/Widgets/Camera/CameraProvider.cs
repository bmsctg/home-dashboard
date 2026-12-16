using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Camera;

/// <summary>Data pushed for the <c>camera</c> tile. The image itself comes from GET /api/camera/snapshot.</summary>
public sealed record CameraTile(string Name, string SnapshotPath, string? LiveUrl, int RefreshSeconds);

internal sealed class CameraProvider(IOptions<CameraOptions> options) : IWidgetProvider
{
    public const string WidgetKey = "camera";
    public const string SnapshotPath = "/api/camera/snapshot";

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromHours(1);

    public Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.SnapshotUrl))
        {
            throw new WidgetNotConfiguredException("Set Camera:SnapshotUrl (README: \"Camera\").");
        }

        return Task.FromResult<object>(new CameraTile(settings.Name, SnapshotPath, settings.LiveUrl, settings.RefreshSeconds));
    }
}
