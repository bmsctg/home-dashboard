using HomeDashboard.Configuration;
using HomeDashboard.Storage;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Prayer;

/// <summary>
/// The adhan recordings, kept in the data folder rather than the repository: <c>adhan.mp3</c> for every prayer and,
/// optionally, <c>adhan-fajr.mp3</c> for Fajr. .m4a, .ogg and .wav work too.
/// </summary>
internal sealed class AdhanFiles(IOptions<StorageOptions> options, IHostEnvironment environment)
{
    private static readonly string[] Extensions = [".mp3", ".m4a", ".ogg", ".wav"];
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    /// <summary>The Fajr recording when asked for and present, otherwise the regular one; null when there is none.</summary>
    public AdhanFile? Find(bool fajr) => (fajr ? Lookup("adhan-fajr") : null) ?? Lookup("adhan");

    private AdhanFile? Lookup(string name) => Extensions
        .Select(extension => DataDirectory.FilePath(options, environment, name + extension))
        .Where(File.Exists)
        .Select(path => new AdhanFile(path, ContentTypes.TryGetContentType(path, out var type) ? type : "application/octet-stream"))
        .FirstOrDefault();
}

internal sealed record AdhanFile(string Path, string ContentType);
