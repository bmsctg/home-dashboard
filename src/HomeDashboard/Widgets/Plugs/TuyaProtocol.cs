using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace HomeDashboard.Widgets.Plugs;

/// <summary>Command numbers of the Tuya local (LAN) protocol.</summary>
internal enum TuyaCommand : uint
{
    SessionKeyStart = 3,
    SessionKeyResponse = 4,
    SessionKeyFinish = 5,
    Control = 7,
    Status = 8,
    HeartBeat = 9,
    DpQuery = 10,
    ControlNew = 13,
    DpQueryNew = 16,
}

/// <summary>One decoded 55AA frame. <see cref="Payload"/> still holds the return code, if the device sent one.</summary>
internal sealed record TuyaFrame(uint Sequence, TuyaCommand Command, byte[] Payload);

/// <summary>Thrown when a reply cannot be authenticated or decrypted: almost always a wrong local key.</summary>
internal sealed class TuyaKeyException : Exception
{
    public TuyaKeyException()
        : base("Wrong local key")
    {
    }

    public TuyaKeyException(string message)
        : base(message)
    {
    }

    public TuyaKeyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Framing and encryption of the Tuya LAN protocol, versions 3.3 and 3.4 (what tinytuya calls them).
/// Frame: 000055AA, sequence, command, length, payload, CRC32 (3.3) or HMAC-SHA256 (3.4), 0000AA55.
/// Payloads are AES-128-ECB with the local key (3.3) or a per-connection session key (3.4).
/// </summary>
internal static class TuyaProtocol
{
    public const int Port = 6668;
    private const uint Prefix = 0x000055AA;
    private const uint Suffix = 0x0000AA55;
    private const int HeaderLength = 16;
    private const int VersionHeaderLength = 15; // "3.3" or "3.4" followed by 12 bytes

    /// <summary>MD5("yGAdlopoPVldABfn"): the published key of the UDP discovery broadcasts.</summary>
    public static ReadOnlySpan<byte> DiscoveryKey => [108, 30, 200, 226, 187, 155, 181, 154, 181, 11, 13, 175, 100, 155, 65, 10];

    public static byte[] Encode(uint sequence, TuyaCommand command, ReadOnlySpan<byte> payload, byte[]? hmacKey)
    {
        var checksumLength = hmacKey is null ? 4 : 32;
        var length = payload.Length + checksumLength + 4;
        var frame = new byte[HeaderLength + length];
        var span = frame.AsSpan();

        BinaryPrimitives.WriteUInt32BigEndian(span, Prefix);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], sequence);
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], (uint)command);
        BinaryPrimitives.WriteUInt32BigEndian(span[12..], (uint)length);
        payload.CopyTo(span[HeaderLength..]);

        var signed = span[..(HeaderLength + payload.Length)];
        var checksum = span.Slice(HeaderLength + payload.Length, checksumLength);
        if (hmacKey is null)
        {
            BinaryPrimitives.WriteUInt32BigEndian(checksum, Crc32(signed));
        }
        else
        {
            HMACSHA256.HashData(hmacKey, signed, checksum);
        }

        BinaryPrimitives.WriteUInt32BigEndian(span[^4..], Suffix);
        return frame;
    }

    /// <summary>
    /// Takes the first complete frame from <paramref name="buffer"/>. Returns false when more bytes are needed;
    /// <paramref name="consumed"/> then says how many leading bytes are garbage and can be dropped.
    /// </summary>
    public static bool TryDecode(ReadOnlySpan<byte> buffer, byte[]? hmacKey, out TuyaFrame? frame, out int consumed)
    {
        frame = null;
        var start = IndexOfPrefix(buffer);
        if (start < 0)
        {
            consumed = Math.Max(0, buffer.Length - 3);
            return false;
        }

        consumed = start;
        var data = buffer[start..];
        if (data.Length < HeaderLength)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        var checksumLength = hmacKey is null ? 4 : 32;
        if (length < checksumLength + 4 || length > 64 * 1024)
        {
            consumed = start + 4; // Not a real frame start; skip past this prefix.
            return false;
        }

        var total = HeaderLength + (int)length;
        if (data.Length < total)
        {
            return false;
        }

        var payloadLength = total - HeaderLength - checksumLength - 4;
        var signed = data[..(HeaderLength + payloadLength)];
        var checksum = data.Slice(HeaderLength + payloadLength, checksumLength);
        var valid = hmacKey is null
            ? BinaryPrimitives.ReadUInt32BigEndian(checksum) == Crc32(signed)
            : CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(hmacKey, signed), checksum);
        if (!valid)
        {
            throw hmacKey is null ? new InvalidDataException("Bad CRC in a reply from the plug.") : new TuyaKeyException();
        }

        frame = new TuyaFrame(
            BinaryPrimitives.ReadUInt32BigEndian(data[4..]),
            (TuyaCommand)BinaryPrimitives.ReadUInt32BigEndian(data[8..]),
            data.Slice(HeaderLength, payloadLength).ToArray());
        consumed = start + total;
        return true;
    }

    public static byte[] Encrypt(byte[] key, ReadOnlySpan<byte> plain, bool pad = true)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptEcb(plain, pad ? PaddingMode.PKCS7 : PaddingMode.None);
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> cipher)
    {
        using var aes = Aes.Create();
        aes.Key = key.ToArray();
        try
        {
            return aes.DecryptEcb(cipher, PaddingMode.PKCS7);
        }
        catch (CryptographicException ex)
        {
            throw new TuyaKeyException("Wrong local key (the reply could not be decrypted)", ex);
        }
    }

    /// <summary>"3.3" + 12 zero bytes, put in front of control messages.</summary>
    public static byte[] VersionHeader(string version)
    {
        var header = new byte[VersionHeaderLength];
        Encoding.ASCII.GetBytes(version, header);
        return header;
    }

    /// <summary>
    /// The readable content of a reply: drops the return code and version header and decrypts what is left.
    /// Returns an empty string for a bare acknowledgement.
    /// </summary>
    public static string ReadPayload(byte[] payload, ReadOnlySpan<byte> key) => Encoding.UTF8.GetString(ReadPayloadBytes(payload, key));

    public static byte[] ReadPayloadBytes(byte[] payload, ReadOnlySpan<byte> key)
    {
        ReadOnlySpan<byte> data = payload;

        // A 4-byte return code (00 00 00 0x) precedes device replies; encrypted parts are whole AES blocks,
        // optionally after a 15-byte version header.
        if (data.Length >= 4 && data[0] == 0 && data[1] == 0 && data[2] == 0 && data.Length % 16 is 4 or 3)
        {
            data = data[4..];
        }

        if (data.Length % 16 == VersionHeaderLength && IsVersionHeader(data))
        {
            data = data[VersionHeaderLength..];
        }

        if (data.Length == 0)
        {
            return [];
        }

        // Some messages are plain JSON. Encrypted ones start with '{' too, one time in 256, so length and
        // decryption decide, not the first byte.
        byte[] plain;
        if (data.Length % 16 != 0)
        {
            return data[0] == (byte)'{' ? data.ToArray() : throw new InvalidDataException("A reply from the plug had an unexpected length.");
        }

        try
        {
            plain = Decrypt(key, data);
        }
        catch (TuyaKeyException) when (data[0] == (byte)'{' && data[^1] == (byte)'}')
        {
            return data.ToArray();
        }

        // 3.4 devices encrypt the version header together with the JSON.
        return plain.Length > VersionHeaderLength && IsVersionHeader(plain) && plain[VersionHeaderLength] == (byte)'{'
            ? plain[VersionHeaderLength..]
            : plain;
    }

    /// <summary>Discovery broadcast (UDP 6666/6667): plain or encrypted JSON describing the device.</summary>
    public static string? ReadBroadcast(ReadOnlySpan<byte> datagram)
    {
        if (datagram.Length < HeaderLength + 8 || BinaryPrimitives.ReadUInt32BigEndian(datagram) != Prefix)
        {
            return null;
        }

        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(datagram[12..]);
        if (HeaderLength + length > datagram.Length || length < 8)
        {
            return null;
        }

        var body = datagram.Slice(HeaderLength, length - 8);
        if (body.Length >= 4 && body[0] == 0 && body[1] == 0 && body.Length % 16 == 4)
        {
            body = body[4..];
        }

        try
        {
            var text = body.Length % 16 == 0
                ? DecryptOrPlain(body)
                : Encoding.UTF8.GetString(body);
            var brace = text.IndexOf('{', StringComparison.Ordinal);
            return brace < 0 ? null : text[brace..];
        }
        catch (TuyaKeyException)
        {
            return null;
        }
    }

    private static string DecryptOrPlain(ReadOnlySpan<byte> body)
    {
        try
        {
            return Encoding.UTF8.GetString(Decrypt(DiscoveryKey, body));
        }
        catch (TuyaKeyException)
        {
            return Encoding.UTF8.GetString(body);
        }
    }

    /// <summary>CRC-32 (IEEE 802.3), as used by protocol 3.3 frames.</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    private static bool IsVersionHeader(ReadOnlySpan<byte> data) =>
        data.Length >= VersionHeaderLength && data[0] == (byte)'3' && data[1] == (byte)'.' && char.IsAsciiDigit((char)data[2]);

    private static int IndexOfPrefix(ReadOnlySpan<byte> buffer)
    {
        ReadOnlySpan<byte> prefix = [0x00, 0x00, 0x55, 0xAA];
        return buffer.IndexOf(prefix);
    }
}
