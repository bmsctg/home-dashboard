using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>
/// One TCP connection to a Tuya device (port 6668), protocol 3.3 or 3.4. Open it, read or set data points, dispose.
/// Plugs accept only a few connections at once, so keep sessions short and never open two to the same plug.
/// </summary>
internal sealed class TuyaSession : IAsyncDisposable
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(4);

    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly string _id;
    private readonly string _version;
    private readonly byte[] _localKey;
    private readonly List<byte> _buffer = [];
    private byte[] _key;
    private uint _sequence;

    private TuyaSession(TcpClient tcp, string id, string version, byte[] localKey)
    {
        _tcp = tcp;
        _stream = tcp.GetStream();
        _id = id;
        _version = version;
        _localKey = localKey;
        _key = localKey;
    }

    private bool Is34 => _version == "3.4";

    /// <summary>Connects and, for 3.4, agrees on a session key.</summary>
    public static async Task<TuyaSession> OpenAsync(IPAddress address, int port, string id, string localKey, string version, CancellationToken cancellationToken)
    {
        if (version is not ("3.3" or "3.4"))
        {
            throw new NotSupportedException($"Tuya protocol {version} is not supported (only 3.3 and 3.4).");
        }

        var key = Encoding.UTF8.GetBytes(localKey);
        if (key.Length != 16)
        {
            throw new TuyaKeyException("The local key must be 16 characters");
        }

        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                await tcp.ConnectAsync(address, port, timeout.Token).ConfigureAwait(false);
            }

            var session = new TuyaSession(tcp, id, version, key);
            if (session.Is34)
            {
                await session.NegotiateSessionKeyAsync(cancellationToken).ConfigureAwait(false);
            }

            return session;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    /// <summary>All data points the device reports, e.g. {"1": true, "19": 1234}.</summary>
    public async Task<JsonObject> QueryAsync(IReadOnlyCollection<string> dps, CancellationToken cancellationToken)
    {
        if (Is34)
        {
            await SendAsync(TuyaCommand.DpQueryNew, Encoding.UTF8.GetBytes("{}"), withVersionHeader: false, cancellationToken).ConfigureAwait(false);
            return await ReadDpsAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("The plug did not report its status.");
        }

        var query = new JsonObject { ["gwId"] = _id, ["devId"] = _id, ["uid"] = _id, ["t"] = Timestamp() };
        await SendAsync(TuyaCommand.DpQuery, Serialize(query), withVersionHeader: false, cancellationToken).ConfigureAwait(false);
        var dpsReply = await ReadDpsAsync(cancellationToken).ConfigureAwait(false);
        if (dpsReply is not null)
        {
            return dpsReply;
        }

        // Some 3.3 devices ("device22") reject DP_QUERY and only answer a control request naming the data points.
        var requested = new JsonObject();
        foreach (var dp in dps)
        {
            requested[dp] = null;
        }

        await SendAsync(TuyaCommand.ControlNew, Serialize(ControlBody(requested)), withVersionHeader: true, cancellationToken).ConfigureAwait(false);
        return await ReadDpsAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The plug did not report its status.");
    }

    /// <summary>Sets data points, e.g. {"1": false} to switch off. Returns what the device reports back, if anything.</summary>
    public async Task<JsonObject?> SetAsync(JsonObject dps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dps);

        if (Is34)
        {
            var body = new JsonObject
            {
                ["protocol"] = 5,
                ["t"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                ["data"] = new JsonObject { ["dps"] = dps },
            };
            await SendAsync(TuyaCommand.ControlNew, Serialize(body), withVersionHeader: true, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await SendAsync(TuyaCommand.Control, Serialize(ControlBody(dps)), withVersionHeader: true, cancellationToken).ConfigureAwait(false);
        }

        return await ReadDpsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await _stream.DisposeAsync().ConfigureAwait(false);
        _tcp.Dispose();
    }

    private JsonObject ControlBody(JsonObject dps) =>
        new() { ["devId"] = _id, ["uid"] = _id, ["t"] = Timestamp(), ["dps"] = dps };

    /// <summary>
    /// 3.4 handshake: send a random nonce, check the device's proof that it knows the local key, prove it back, and
    /// derive the session key from both nonces.
    /// </summary>
    private async Task NegotiateSessionKeyAsync(CancellationToken cancellationToken)
    {
        var localNonce = Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant());
        await SendAsync(TuyaCommand.SessionKeyStart, localNonce, withVersionHeader: false, cancellationToken).ConfigureAwait(false);

        var reply = await ReadFrameAsync(f => f.Command == TuyaCommand.SessionKeyResponse, cancellationToken).ConfigureAwait(false)
            ?? throw new TimeoutException("The plug did not answer the key exchange.");
        var content = TuyaProtocol.ReadPayloadBytes(reply.Payload, _localKey);
        if (content.Length < 48)
        {
            throw new TuyaKeyException("Wrong local key (unexpected key exchange reply)");
        }

        var remoteNonce = content[..16];
        if (!CryptographicOperations.FixedTimeEquals(content.AsSpan(16, 32), HMACSHA256.HashData(_localKey, localNonce)))
        {
            throw new TuyaKeyException();
        }

        await SendAsync(TuyaCommand.SessionKeyFinish, HMACSHA256.HashData(_localKey, remoteNonce), withVersionHeader: false, cancellationToken).ConfigureAwait(false);

        var mixed = new byte[16];
        for (var i = 0; i < mixed.Length; i++)
        {
            mixed[i] = (byte)(localNonce[i] ^ remoteNonce[i]);
        }

        _key = TuyaProtocol.Encrypt(_localKey, mixed, pad: false);
    }

    private async Task SendAsync(TuyaCommand command, byte[] plain, bool withVersionHeader, CancellationToken cancellationToken)
    {
        byte[] payload;
        if (Is34)
        {
            // 3.4 encrypts the version header together with the body.
            var body = withVersionHeader ? [.. TuyaProtocol.VersionHeader(_version), .. plain] : plain;
            payload = TuyaProtocol.Encrypt(_key, body);
        }
        else
        {
            var encrypted = TuyaProtocol.Encrypt(_key, plain);
            payload = withVersionHeader ? [.. TuyaProtocol.VersionHeader(_version), .. encrypted] : encrypted;
        }

        var frame = TuyaProtocol.Encode(++_sequence, command, payload, Is34 ? _key : null);
        await _stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads replies until one carries data points. Null when the device only acknowledged.</summary>
    private async Task<JsonObject?> ReadDpsAsync(CancellationToken cancellationToken)
    {
        while (await ReadFrameAsync(static f => f.Command != TuyaCommand.HeartBeat, cancellationToken).ConfigureAwait(false) is { } frame)
        {
            var text = TuyaProtocol.ReadPayload(frame.Payload, _key);
            if (text.Length == 0)
            {
                continue; // Bare acknowledgement; the data usually follows as a status message.
            }

            if (text.Contains("data unvalid", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            JsonNode? json;
            try
            {
                json = JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                throw new TuyaKeyException("Wrong local key (the reply was not readable)");
            }

            if ((json?["dps"] ?? json?["data"]?["dps"]) is JsonObject dps)
            {
                return dps;
            }
        }

        return null;
    }

    /// <summary>Next frame that matches, or null when the device stays quiet for <see cref="ReplyTimeout"/>.</summary>
    private async Task<TuyaFrame?> ReadFrameAsync(Func<TuyaFrame, bool> wanted, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReplyTimeout);
        var chunk = new byte[1024];

        try
        {
            while (true)
            {
                while (TryTakeFrame(out var frame))
                {
                    if (wanted(frame!))
                    {
                        return frame;
                    }
                }

                var read = await _stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    // Plugs close the connection when another client is already connected or the key is wrong.
                    throw new IOException("The plug closed the connection (wrong key, or another app is connected to it).");
                }

                _buffer.AddRange(chunk.AsSpan(0, read));
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private bool TryTakeFrame(out TuyaFrame? frame)
    {
        var data = _buffer.ToArray();
        var found = TuyaProtocol.TryDecode(data, Is34 ? _key : null, out frame, out var consumed);
        _buffer.RemoveRange(0, Math.Min(consumed, _buffer.Count));
        return found;
    }

    private static string Timestamp() => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static byte[] Serialize(JsonObject json) => Encoding.UTF8.GetBytes(json.ToJsonString());
}
