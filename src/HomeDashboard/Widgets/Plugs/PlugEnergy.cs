using System.Text.Json;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>Energy one plug used on one local day.</summary>
public sealed record PlugEnergyDay(string PlugId, DateOnly Date, double Kwh);

/// <summary>
/// Adds up energy per plug and day from power readings. Tuya plugs keep no usable history, so energy is power times
/// time between readings (trapezoid rule). Gaps longer than <see cref="MaxGap"/> (plug offline, dashboard stopped)
/// count as unknown instead of guessing. Not thread-safe; the provider serializes access.
/// </summary>
internal sealed class PlugEnergyLedger
{
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

    private readonly Dictionary<(string PlugId, DateOnly Date), double> _days = [];
    private readonly Dictionary<string, (DateTimeOffset At, double Watts)> _last = new(StringComparer.Ordinal);

    public PlugEnergyLedger(IEnumerable<PlugEnergyDay> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        foreach (var day in days)
        {
            _days[(day.PlugId, day.Date)] = day.Kwh;
        }
    }

    /// <summary>First day with any recorded energy, or null before the first reading.</summary>
    public DateOnly? FirstDay => _days.Count == 0 ? null : _days.Keys.Min(k => k.Date);

    /// <summary>Records a reading taken at <paramref name="at"/> on local day <paramref name="date"/>.</summary>
    public void Add(string plugId, DateTimeOffset at, DateOnly date, double watts)
    {
        watts = Math.Max(0, watts);
        if (_last.TryGetValue(plugId, out var previous))
        {
            var elapsed = at - previous.At;
            if (elapsed > TimeSpan.Zero && elapsed <= MaxGap)
            {
                var kwh = (previous.Watts + watts) / 2 * elapsed.TotalHours / 1000;
                _days[(plugId, date)] = Day(plugId, date) + kwh;
            }
        }
        else if (!_days.ContainsKey((plugId, date)))
        {
            _days[(plugId, date)] = 0; // Mark the day as tracked from now on.
        }

        _last[plugId] = (at, watts);
    }

    public double Day(string plugId, DateOnly date) => _days.TryGetValue((plugId, date), out var kwh) ? kwh : 0;

    public double Month(string plugId, DateOnly anyDay) =>
        _days.Where(d => d.Key.PlugId == plugId && d.Key.Date.Year == anyDay.Year && d.Key.Date.Month == anyDay.Month).Sum(d => d.Value);

    /// <summary>Everything from <paramref name="keepFrom"/> on, for saving.</summary>
    public IReadOnlyList<PlugEnergyDay> Days(DateOnly keepFrom) =>
        [.. _days.Where(d => d.Key.Date >= keepFrom).OrderBy(d => d.Key.Date).ThenBy(d => d.Key.PlugId, StringComparer.Ordinal)
            .Select(d => new PlugEnergyDay(d.Key.PlugId, d.Key.Date, Math.Round(d.Value, 5)))];
}

internal interface IPlugEnergyStore
{
    Task<IReadOnlyList<PlugEnergyDay>> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(IReadOnlyList<PlugEnergyDay> days, CancellationToken cancellationToken);
}

/// <summary>plug-energy.json in the data folder, replaced atomically.</summary>
internal sealed class JsonFilePlugEnergyStore : IPlugEnergyStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;

    public JsonFilePlugEnergyStore(IOptions<StorageOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var directory = Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath);
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "plug-energy.json");
    }

    public async Task<IReadOnlyList<PlugEnergyDay>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var stream = File.OpenRead(_path);
        await using (stream.ConfigureAwait(false))
        {
            return await JsonSerializer.DeserializeAsync<List<PlugEnergyDay>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
        }
    }

    public async Task SaveAsync(IReadOnlyList<PlugEnergyDay> days, CancellationToken cancellationToken)
    {
        var temp = _path + ".tmp";
        var stream = File.Create(temp);
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, days, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, _path, overwrite: true);
    }
}
