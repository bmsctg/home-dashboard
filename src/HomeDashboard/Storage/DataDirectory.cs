using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Storage;

/// <summary>Resolves files in <see cref="StorageOptions.DataDirectory"/>, relative to the content root.</summary>
internal static class DataDirectory
{
    public static string FilePath(IOptions<StorageOptions> options, IHostEnvironment environment, string fileName)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        return Path.Combine(Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath), fileName);
    }
}
