using System.Text.Json;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Consumption;

/// <summary>The meter's lifetime import counter at the first reading of a local day.</summary>
public sealed record MeterDayStart(DateOnly Date, double Kwh, DateTimeOffset At);

/// <summary>Persists one <see cref="MeterDayStart"/> per day so week and month totals survive restarts.</summary>
internal interface IMeterHistoryStore
{
    Task<IReadOnlyList<MeterDayStart>> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(IReadOnlyList<MeterDayStart> history, CancellationToken cancellationToken);
}

/// <summary>meter-history.json in the data folder; written at most once a day, atomically.</summary>
internal sealed class JsonFileMeterHistoryStore : IMeterHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;

    public JsonFileMeterHistoryStore(IOptions<StorageOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var directory = Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath);
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "meter-history.json");
    }

    public async Task<IReadOnlyList<MeterDayStart>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var stream = File.OpenRead(_path);
        await using (stream.ConfigureAwait(false))
        {
            return await JsonSerializer.DeserializeAsync<List<MeterDayStart>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
        }
    }

    public async Task SaveAsync(IReadOnlyList<MeterDayStart> history, CancellationToken cancellationToken)
    {
        var temp = _path + ".tmp";
        var stream = File.Create(temp);
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, history, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, _path, overwrite: true);
    }
}
