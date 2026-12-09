using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PesConnector.Input;

namespace PesConnector.Session;

public enum SessionMessageType : byte
{
    Hello = 1,
    Challenge = 2,
    Authenticate = 3,
    Ready = 4,
    Input = 5,
    KeepAlive = 6,
    Pong = 7,
    Bye = 8,
    Refused = 9,
}

public enum RefusalReason : byte
{
    None = 0,
    VersionMismatch = 1,
    RoomMismatch = 2,
    Busy = 3,
    BadProof = 4,
    Blocked = 5,
    Malformed = 6,
    Unsupported = 7,
}

public sealed class SessionProtocolException : Exception
{
    public SessionProtocolException(string message) : base(message) { }
}

public readonly record struct SessionFrame(SessionMessageType Type, ushort Sequence, byte[] Payload);

/// <summary>
/// Minimal framed protocol for the companion input channel. Every frame is versioned,
/// type checked and length bounded before it is parsed.
/// </summary>
public static class SessionProtocol
{
    public const byte Version = 1;
    public const int HeaderSize = 6;
    public const int MaxPayloadBytes = 512;
    public const int MaxFrameBytes = HeaderSize + MaxPayloadBytes;
    public const int MaxNameBytes = 32;
    public const int MaxInputFramesPerSecond = 240;
    public const int MinProofIterations = 10_000;
    public const int MaxProofIterations = 200_000;
    public const int ProofBytes = 32;

    /// <summary>Manual joins do not know the room id. The PIN proof still authenticates the peer.</summary>
    public const string WildcardRoomId = "00000000";

    public static byte[] Encode(SessionMessageType type, ushort sequence, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > MaxPayloadBytes)
            throw new ArgumentException("Session payload is too large.", nameof(payload));

        var frame = new byte[HeaderSize + payload.Length];
        frame[0] = Version;
        frame[1] = (byte)type;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2, 2), (ushort)payload.Length);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4, 2), sequence);
        payload.CopyTo(frame.AsSpan(HeaderSize));
        return frame;
    }

    public static async Task<SessionFrame> ReadAsync(Stream stream, CancellationToken token)
    {
        var header = new byte[HeaderSize];
        try
        {
            await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new SessionProtocolException("The connection ended inside a frame header.") { Source = ex.Source };
        }
        if (header[0] != Version)
            throw new SessionProtocolException($"Unsupported session version {header[0]}.");

        var type = header[1];
        if (!Enum.IsDefined((SessionMessageType)type))
            throw new SessionProtocolException($"Unknown session message {(int)type}.");

        var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2, 2));
        if (length > MaxPayloadBytes)
            throw new SessionProtocolException("Session payload exceeds the limit.");

        var payload = new byte[length];
        if (length > 0)
        {
            try
            {
                await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
            }
            catch (EndOfStreamException)
            {
                throw new SessionProtocolException("The connection ended inside a frame payload.");
            }
        }
        var sequence = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4, 2));
        return new SessionFrame((SessionMessageType)type, sequence, payload);
    }
}

/// <summary>Builds and validates message payloads. Names are bounded and re-encoded to reject bad UTF-8.</summary>
public static class SessionMessages
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static byte[] Hello(string roomId, string guestName)
    {
        var name = EncodeName(guestName);
        var payload = new byte[8 + 1 + name.Length];
        Encoding.ASCII.GetBytes(roomId, payload);
        payload[8] = (byte)name.Length;
        name.CopyTo(payload.AsSpan(9));
        return payload;
    }

    public static bool TryReadHello(byte[] payload, out string roomId, out string guestName)
    {
        roomId = string.Empty;
        guestName = string.Empty;
        if (payload.Length < 10) return false;
        var id = Encoding.ASCII.GetString(payload, 0, 8);
        if (!id.All(char.IsAsciiHexDigit)) return false;
        var nameLength = payload[8];
        if (nameLength is 0 or > SessionProtocol.MaxNameBytes) return false;
        if (payload.Length != 9 + nameLength) return false;
        if (!TryDecodeName(payload.AsSpan(9, nameLength), out var name)) return false;
        roomId = id.ToUpperInvariant();
        guestName = name;
        return true;
    }

    public static byte[] Challenge(ReadOnlySpan<byte> nonce, int iterations)
    {
        if (nonce.Length != 32) throw new ArgumentException("A challenge nonce is 32 bytes.", nameof(nonce));
        if (iterations is < SessionProtocol.MinProofIterations or > SessionProtocol.MaxProofIterations)
            throw new ArgumentOutOfRangeException(nameof(iterations));

        var payload = new byte[36];
        BinaryPrimitives.WriteInt32BigEndian(payload, iterations);
        nonce.CopyTo(payload.AsSpan(4));
        return payload;
    }

    public static bool TryReadChallenge(byte[] payload, out byte[] nonce, out int iterations)
    {
        nonce = [];
        iterations = 0;
        if (payload.Length != 36) return false;
        iterations = BinaryPrimitives.ReadInt32BigEndian(payload);
        if (iterations is < SessionProtocol.MinProofIterations or > SessionProtocol.MaxProofIterations) return false;
        nonce = payload[4..];
        return true;
    }

    public static byte[] Authenticate(ReadOnlySpan<byte> proof)
    {
        if (proof.Length != SessionProtocol.ProofBytes)
            throw new ArgumentException("A proof is 32 bytes.", nameof(proof));
        return proof.ToArray();
    }

    public static byte[] Ready(ushort inputSlot)
    {
        var payload = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(payload, inputSlot);
        return payload;
    }

    public static byte[] Refused(RefusalReason reason, string? message = null)
    {
        var text = EncodeName(message ?? string.Empty, allowEmpty: true);
        var payload = new byte[1 + text.Length];
        payload[0] = (byte)reason;
        text.CopyTo(payload.AsSpan(1));
        return payload;
    }

    public static bool TryReadRefusal(byte[] payload, out RefusalReason reason, out string message)
    {
        reason = RefusalReason.None;
        message = string.Empty;
        if (payload.Length < 1) return false;
        reason = (RefusalReason)payload[0];
        if (payload.Length == 1) return true;
        return TryDecodeName(payload.AsSpan(1), out message);
    }

    /// <summary>PBKDF2-HMAC-SHA256 of the room PIN over the host nonce.</summary>
    public static byte[] ComputeProof(string pin, byte[] nonce, int iterations)
    {
        if (string.IsNullOrEmpty(pin)) throw new ArgumentException("A PIN is required.", nameof(pin));
        if (iterations is < SessionProtocol.MinProofIterations or > SessionProtocol.MaxProofIterations)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), nonce, iterations,
            HashAlgorithmName.SHA256, SessionProtocol.ProofBytes);
    }

    private static byte[] EncodeName(string? value, bool allowEmpty = false)
    {
        var text = (value ?? string.Empty).Trim();
        if (!allowEmpty && text.Length == 0) text = "Guest";
        var bytes = Utf8.GetBytes(text);
        if (bytes.Length > SessionProtocol.MaxNameBytes)
            bytes = Utf8.GetBytes(text[..SessionProtocol.MaxNameBytes]);
        return bytes;
    }

    private static bool TryDecodeName(ReadOnlySpan<byte> bytes, out string name)
    {
        name = string.Empty;
        if (bytes.Length > SessionProtocol.MaxNameBytes) return false;
        try
        {
            name = Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        return !name.Any(char.IsControl) && name.Length > 0;
    }
}

/// <summary>Helpers for input sequencing and bounded rate accounting.</summary>
public static class SessionFlow
{
    public static bool IsNewer(ushort candidate, ushort current) => (ushort)(candidate - current) is > 0 and < 0x8000;

    public static int ClampRate(int requested) => Math.Clamp(requested, 30, SessionProtocol.MaxInputFramesPerSecond);

    public static GamepadState Validate(GamepadState state) => state.Sanitized();
}
