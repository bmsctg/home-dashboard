using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>A plug's switch and meter at one moment. Meter values are null when the plug has no meter.</summary>
internal sealed record PlugReading(bool? On, double? PowerWatts, double? CurrentAmps, double? Volts)
{
    public bool HasMeter => PowerWatts is not null || CurrentAmps is not null || Volts is not null;
}

internal interface IPlugClient
{
    Task<PlugReading> ReadAsync(PlugDevice device, CancellationToken cancellationToken);

    Task<PlugReading?> SwitchAsync(PlugDevice device, bool on, CancellationToken cancellationToken);
}

/// <summary>
/// Reads and switches Tuya plugs over the LAN. One connection per plug at a time: a poll and a button press for the
/// same plug wait for each other instead of fighting over the plug's few connection slots.
/// </summary>
internal sealed class TuyaPlugClient(IOptions<PlugOptions> options, ITuyaDiscovery discovery) : IPlugClient, IDisposable
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public int Port { get; init; } = TuyaProtocol.Port;

    public Task<PlugReading> ReadAsync(PlugDevice device, CancellationToken cancellationToken) =>
        WithSessionAsync(device, async session =>
        {
            var o = options.Value;
            var dps = await session.QueryAsync([o.SwitchDp, o.CurrentDp, o.PowerDp, o.VoltageDp], cancellationToken).ConfigureAwait(false);
            return ToReading(dps, o);
        }, cancellationToken);

    public Task<PlugReading?> SwitchAsync(PlugDevice device, bool on, CancellationToken cancellationToken) =>
        WithSessionAsync(device, async session =>
        {
            var o = options.Value;
            var reply = await session.SetAsync(new JsonObject { [o.SwitchDp] = on }, cancellationToken).ConfigureAwait(false);
            return reply is null ? null : ToReading(reply, o);
        }, cancellationToken);

    public void Dispose()
    {
        foreach (var gate in _locks.Values)
        {
            gate.Dispose();
        }
    }

    /// <summary>Turns raw data points into units. Power and voltage come in tenths, current in milliamps.</summary>
    internal static PlugReading ToReading(JsonObject dps, PlugOptions o) => new(
        dps[o.SwitchDp] is JsonValue s && s.TryGetValue<bool>(out var on) ? on : null,
        Number(dps[o.PowerDp]) / 10,
        Number(dps[o.CurrentDp]) / 1000,
        Number(dps[o.VoltageDp]) / 10);

    private static double? Number(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue<double>(out var d))
        {
            return d;
        }

        if (value.TryGetValue<long>(out var l))
        {
            return l;
        }

        if (value.TryGetValue<int>(out var i))
        {
            return i;
        }

        return value.TryGetValue<string>(out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private async Task<T> WithSessionAsync<T>(PlugDevice device, Func<TuyaSession, Task<T>> action, CancellationToken cancellationToken)
    {
        var (address, version) = Locate(device);
        var gate = _locks.GetOrAdd(device.Id, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var session = await TuyaSession.OpenAsync(address, Port, device.Id, device.LocalKey, version, cancellationToken).ConfigureAwait(false);
            await using (session.ConfigureAwait(false))
            {
                return await action(session).ConfigureAwait(false);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private (IPAddress Address, string Version) Locate(PlugDevice device)
    {
        // A fresh announcement wins over the saved address: the router may have handed out a new one.
        var heard = discovery.Find(device.Id);
        var address = heard?.Address ?? (IPAddress.TryParse(device.Ip, out var saved) ? saved : null);
        var version = heard?.Version ?? (string.IsNullOrWhiteSpace(device.Version) ? null : device.Version);
        if (address is null || version is null)
        {
            throw new PlugNotFoundException();
        }

        return (address, version);
    }
}

/// <summary>The plug has not announced itself on the network yet, and no fixed address is set.</summary>
internal sealed class PlugNotFoundException : Exception
{
    public PlugNotFoundException()
        : base("Looking for it on the network…")
    {
    }

    public PlugNotFoundException(string message)
        : base(message)
    {
    }

    public PlugNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
