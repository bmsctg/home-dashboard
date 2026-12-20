using System.Net.Sockets;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>
/// One plug on the tile. Energy totals count only while the dashboard was reading the plug. <see cref="HasMeter"/> is
/// false for plugs that only switch (they report no power, current or voltage).
/// </summary>
public sealed record PlugView(
    string Id,
    string Name,
    bool Online,
    bool? On,
    bool HasMeter,
    double? PowerWatts,
    double? CurrentAmps,
    double? Volts,
    double TodayKwh,
    double MonthKwh,
    string? Problem);

/// <summary>Data pushed for the <c>plugs</c> tile. <see cref="TrackedSince"/> is the first day with recorded energy.</summary>
public sealed record PlugsView(IReadOnlyList<PlugView> Plugs, double? PowerWatts, double TodayKwh, double MonthKwh, DateOnly? TrackedSince);

/// <summary>
/// Reads every plug in parallel, adds the power readings up into energy per day, and saves the totals every few
/// minutes and when the service stops.
/// </summary>
internal sealed partial class PlugsProvider : IWidgetProvider, IDisposable
{
    public const string WidgetKey = "plugs";
    private const int KeepDays = 400;
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(5);

    private readonly IOptions<PlugOptions> _options;
    private readonly IPlugClient _client;
    private readonly IPlugEnergyStore _store;
    private readonly HomeClock _clock;
    private readonly ILogger<PlugsProvider> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenRegistration _onStopping;
    private PlugEnergyLedger? _ledger;
    private DateTimeOffset _savedAt;

    public PlugsProvider(
        IOptions<PlugOptions> options,
        IPlugClient client,
        IPlugEnergyStore store,
        HomeClock clock,
        IHostApplicationLifetime lifetime,
        ILogger<PlugsProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(lifetime);

        _options = options;
        _client = client;
        _store = store;
        _clock = clock;
        _logger = logger;
        _onStopping = lifetime.ApplicationStopping.Register(() => SaveAsync(CancellationToken.None).GetAwaiter().GetResult());
    }

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromSeconds(Math.Clamp(_options.Value.PollSeconds, 5, 60));

    /// <summary>The configured plugs that have an id and a key.</summary>
    public IReadOnlyList<PlugDevice> Devices =>
        [.. _options.Value.Devices.Where(d => !string.IsNullOrWhiteSpace(d.Id) && !string.IsNullOrWhiteSpace(d.LocalKey))];

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var devices = Devices;
        if (devices.Count == 0)
        {
            throw new WidgetNotConfiguredException("No smart plugs set up. Run scripts\\set-plug-keys.ps1 to add your Tuya plugs.");
        }

        var results = await Task.WhenAll(devices.Select(d => ReadAsync(d, cancellationToken))).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var ledger = await LedgerAsync(cancellationToken).ConfigureAwait(false);
            var now = _clock.Now;
            var today = _clock.Today;

            foreach (var (device, reading, _) in results)
            {
                if (reading?.PowerWatts is { } watts)
                {
                    ledger.Add(device.Id, now, today, watts);
                }
            }

            if (now - _savedAt >= SaveEvery)
            {
                await SaveCoreAsync(ledger, cancellationToken).ConfigureAwait(false);
            }

            var plugs = results.Select(r => new PlugView(
                r.Device.Id,
                string.IsNullOrWhiteSpace(r.Device.Name) ? r.Device.Id : r.Device.Name,
                r.Reading is not null,
                r.Reading?.On,
                r.Reading is { HasMeter: true } || ledger.Month(r.Device.Id, today) > 0,
                r.Reading?.PowerWatts,
                r.Reading?.CurrentAmps,
                r.Reading?.Volts,
                ledger.Day(r.Device.Id, today),
                ledger.Month(r.Device.Id, today),
                r.Problem)).ToList();

            var online = plugs.Where(p => p.PowerWatts is not null).ToList();
            return new PlugsView(
                plugs,
                online.Count == 0 ? null : online.Sum(p => p.PowerWatts),
                plugs.Sum(p => p.TodayKwh),
                plugs.Sum(p => p.MonthKwh),
                ledger.FirstDay);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _onStopping.Dispose();
        _gate.Dispose();
    }

    /// <summary>Short reason for the tile when a plug cannot be read.</summary>
    internal static string Describe(Exception ex) => ex switch
    {
        TuyaKeyException k => k.Message,
        PlugNotFoundException n => n.Message,
        NotSupportedException s => s.Message,
        SocketException or TimeoutException or OperationCanceledException => "Not reachable",
        IOException io => io.Message,
        _ => "Could not read the plug",
    };

    private async Task<(PlugDevice Device, PlugReading? Reading, string? Problem)> ReadAsync(PlugDevice device, CancellationToken cancellationToken)
    {
        try
        {
            return (device, await _client.ReadAsync(device, cancellationToken).ConfigureAwait(false), null);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogReadFailed(device.Name, ex.Message);
            return (device, null, Describe(ex));
        }
    }

    private async Task<PlugEnergyLedger> LedgerAsync(CancellationToken cancellationToken)
    {
        if (_ledger is null)
        {
            _ledger = new PlugEnergyLedger(await _store.LoadAsync(cancellationToken).ConfigureAwait(false));
            _savedAt = _clock.Now;
        }

        return _ledger;
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (_ledger is null)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(_ledger, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveCoreAsync(PlugEnergyLedger ledger, CancellationToken cancellationToken)
    {
        await _store.SaveAsync(ledger.Days(_clock.Today.AddDays(-KeepDays)), cancellationToken).ConfigureAwait(false);
        _savedAt = _clock.Now;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Plug {Name} could not be read: {Reason}")]
    private partial void LogReadFailed(string name, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving plug energy failed: {Reason}")]
    private partial void LogSaveFailed(string reason);
}
