using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Camera;

internal sealed record CameraFrame(byte[] Bytes, string ContentType);

internal interface ICameraSnapshotSource
{
    /// <summary>Null when no camera is configured.</summary>
    Task<CameraFrame?> GetFrameAsync(CancellationToken cancellationToken);
}

internal sealed class HttpCameraSnapshotSource(HttpClient http, IOptions<CameraOptions> options) : ICameraSnapshotSource
{
    private const int MaxFrameBytes = 5 * 1024 * 1024;

    public async Task<CameraFrame?> GetFrameAsync(CancellationToken cancellationToken)
    {
        var url = options.Value.SnapshotUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        using var response = await http.GetAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var contentType = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
        if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new HttpRequestException($"Camera answered {contentType}, not an image.");
        }

        if (response.Content.Headers.ContentLength > MaxFrameBytes)
        {
            throw new HttpRequestException("Camera frame is too large.");
        }

        return new CameraFrame(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false), contentType);
    }
}
