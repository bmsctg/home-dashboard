using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>Where a Tuya device was last heard from, and which protocol it speaks.</summary>
internal sealed record TuyaAnnouncement(IPAddress Address, string Version, DateTimeOffset SeenAt);

internal interface ITuyaDiscovery
{
    TuyaAnnouncement? Find(string deviceId);
}

/// <summary>
/// Tuya devices broadcast their id, address and protocol version every few seconds on UDP 6666 and 6667. Listening
/// means plugs keep working when the router hands them a new address. Sockets share the ports, so other Tuya tools
/// on the same PC still work.
/// </summary>
internal sealed partial class TuyaDiscovery(IOptions<PlugOptions> options, TimeProvider time, ILogger<TuyaDiscovery> logger)
    : BackgroundService, ITuyaDiscovery
{
    private static readonly int[] Ports = [6666, 6667];
    private readonly ConcurrentDictionary<string, TuyaAnnouncement> _seen = new(StringComparer.Ordinal);

    public TuyaAnnouncement? Find(string deviceId) => _seen.TryGetValue(deviceId, out var found) ? found : null;

    /// <summary>Records one broadcast; internal for tests.</summary>
    internal void Observe(ReadOnlySpan<byte> datagram, IPAddress sender)
    {
        if (TuyaProtocol.ReadBroadcast(datagram) is not { } json)
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("gwId", out var id) || id.GetString() is not { Length: > 0 } deviceId)
            {
                return;
            }

            var address = root.TryGetProperty("ip", out var ip) && IPAddress.TryParse(ip.GetString(), out var parsed) ? parsed : sender;
            var version = root.TryGetProperty("version", out var v) ? v.GetString() ?? "3.3" : "3.3";
            _seen[deviceId] = new TuyaAnnouncement(address, version, time.GetUtcNow());
        }
        catch (JsonException)
        {
            // Not a Tuya announcement.
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.Devices.Count == 0)
        {
            return Task.CompletedTask;
        }

        return Task.WhenAll(Ports.Select(port => ListenAsync(port, stoppingToken)));
    }

    private async Task ListenAsync(int port, CancellationToken stoppingToken)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork) { ExclusiveAddressUse = false };
        try
        {
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
        }
        catch (SocketException ex)
        {
            LogCannotListen(port, ex.Message);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var received = await udp.ReceiveAsync(stoppingToken).ConfigureAwait(false);
                Observe(received.Buffer, received.RemoteEndPoint.Address);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex)
            {
                LogReceiveFailed(port, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot listen for Tuya plugs on UDP {Port}: {Reason}. The saved Plugs:Devices:N:Ip is used instead.")]
    private partial void LogCannotListen(int port, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listening for Tuya plugs on UDP {Port} failed: {Reason}")]
    private partial void LogReceiveFailed(int port, string reason);
}
