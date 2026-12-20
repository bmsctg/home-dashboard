using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using HomeDashboard.Widgets.Plugs;

namespace HomeDashboard.Tests.Fakes;

/// <summary>
/// The device side of the Tuya LAN protocol (3.3 or 3.4) on a loopback port, with an in-memory set of data points.
/// Like a real plug, it drops the connection when a message cannot be verified with its key.
/// </summary>
internal sealed class FakeTuyaPlug : IAsyncDisposable
{
    public const string DeviceId = "bf0123456789abcdefgh01";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly byte[] _localKey;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;

    public FakeTuyaPlug(string version, string localKey, bool device22 = false)
    {
        Version = version;
        Device22 = device22;
        _localKey = Encoding.UTF8.GetBytes(localKey);
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public string Version { get; }

    public bool Device22 { get; }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public JsonObject Dps { get; } = new() { ["1"] = true, ["9"] = 0, ["18"] = 512, ["19"] = 1180, ["20"] = 2312 };

    public int Connections { get; private set; }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _accepting;
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var tcp = await _listener.AcceptTcpClientAsync(_stop.Token);
            Connections++;
            _ = ServeAsync(tcp);
        }
    }

    private async Task ServeAsync(TcpClient tcp)
    {
        using (tcp)
        {
            var stream = tcp.GetStream();
            var buffer = new List<byte>();
            var chunk = new byte[1024];
            var key = _localKey;
            byte[]? clientNonce = null;
            byte[]? remoteNonce = null;
            var is34 = Version == "3.4";

            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var read = await stream.ReadAsync(chunk, _stop.Token);
                    if (read == 0)
                    {
                        return;
                    }

                    buffer.AddRange(chunk.AsSpan(0, read));
                    while (TuyaProtocol.TryDecode([.. buffer], is34 ? key : null, out var frame, out var consumed))
                    {
                        buffer.RemoveRange(0, consumed);
                        var plain = Open(frame!.Payload, key);

                        switch (frame.Command)
                        {
                            case TuyaCommand.SessionKeyStart:
                                clientNonce = plain;
                                remoteNonce = RandomNumberGenerator.GetBytes(16);
                                await ReplyAsync(stream, frame, TuyaCommand.SessionKeyResponse, [.. remoteNonce, .. HMACSHA256.HashData(key, clientNonce)], key, retcode: true);
                                break;

                            case TuyaCommand.SessionKeyFinish:
                                if (!plain.AsSpan().SequenceEqual(HMACSHA256.HashData(key, remoteNonce!)))
                                {
                                    return;
                                }

                                var mixed = clientNonce!.Zip(remoteNonce!, (a, b) => (byte)(a ^ b)).ToArray();
                                key = TuyaProtocol.Encrypt(_localKey, mixed, pad: false);
                                break;

                            case TuyaCommand.DpQuery:
                                await ReplyAsync(stream, frame, TuyaCommand.DpQuery,
                                    Encoding.UTF8.GetBytes(Device22 ? "json obj data unvalid" : Status()), key, retcode: true);
                                break;

                            case TuyaCommand.DpQueryNew:
                                await ReplyAsync(stream, frame, TuyaCommand.DpQueryNew, Encoding.UTF8.GetBytes(Status()), key, retcode: true);
                                break;

                            case TuyaCommand.Control or TuyaCommand.ControlNew:
                                var json = JsonNode.Parse(Encoding.UTF8.GetString(SkipVersion(plain)))!;
                                var dps = (JsonObject)(json["dps"] ?? json["data"]!["dps"])!;
                                var changed = new JsonObject();
                                foreach (var (dp, value) in dps)
                                {
                                    if (value is not null)
                                    {
                                        Dps[dp] = value.DeepClone();
                                    }

                                    changed[dp] = Dps[dp]?.DeepClone();
                                }

                                await ReplyAsync(stream, frame, frame.Command, [], key, retcode: true);
                                var push = is34
                                    ? new JsonObject { ["protocol"] = 4, ["t"] = 1, ["data"] = new JsonObject { ["dps"] = changed } }
                                    : new JsonObject { ["devId"] = DeviceId, ["dps"] = changed };
                                await ReplyAsync(stream, frame, TuyaCommand.Status, Encoding.UTF8.GetBytes(push.ToJsonString()), key, retcode: !is34, versionHeader: true);
                                break;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is TuyaKeyException or InvalidDataException or IOException or OperationCanceledException)
            {
                // Unverifiable message or client gone: hang up, like a real plug.
            }
        }
    }

    private string Status() => new JsonObject { ["devId"] = DeviceId, ["dps"] = Dps.DeepClone() }.ToJsonString();

    /// <summary>Decrypts a client message, after its optional plain "3.3" header (3.4 encrypts the header).</summary>
    private static byte[] Open(byte[] payload, byte[] key)
    {
        var data = payload.Length % 16 == 15 ? payload[15..] : payload;
        return data.Length == 0 ? [] : TuyaProtocol.Decrypt(key, data);
    }

    private static byte[] SkipVersion(byte[] plain) => plain.Length > 15 && plain[0] == (byte)'3' && plain[1] == (byte)'.' ? plain[15..] : plain;

    private async Task ReplyAsync(NetworkStream stream, TuyaFrame request, TuyaCommand command, byte[] body, byte[] key, bool retcode, bool versionHeader = false)
    {
        var is34 = Version == "3.4";
        byte[] payload;
        if (body.Length == 0 && !is34)
        {
            payload = [];
        }
        else if (is34)
        {
            payload = TuyaProtocol.Encrypt(key, versionHeader ? [.. TuyaProtocol.VersionHeader(Version), .. body] : body);
        }
        else
        {
            var encrypted = TuyaProtocol.Encrypt(key, body);
            payload = versionHeader ? [.. TuyaProtocol.VersionHeader(Version), .. encrypted] : encrypted;
        }

        if (retcode)
        {
            payload = [0, 0, 0, 0, .. payload];
        }

        await stream.WriteAsync(TuyaProtocol.Encode(request.Sequence, command, payload, is34 ? key : null), _stop.Token);
    }
}
