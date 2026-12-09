using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PesConnector.Networking;

/// <summary>A room seen on the local subnet. The address is the packet source, never a claimed field.</summary>
public sealed record RoomAnnouncement(
    string RoomId,
    string RoomName,
    string HostName,
    string Fingerprint,
    IPAddress HostAddress,
    int SessionPort,
    int Players,
    int MaxPlayers,
    DateTimeOffset LastSeen)
{
    public bool IsFull => Players >= MaxPlayers;
}

public static class DiscoveryProtocol
{
    public const int Port = 42719;
    public const byte Version = 1;
    public const string Magic = "PESC1DISC";
    public const int MaxMessageBytes = 512;
    public const int MaxNameLength = 32;
    private static readonly char[] Forbidden = ['|', '\r', '\n', '\0'];

    /// <summary>Removes separators and control characters from a user supplied name.</summary>
    public static string SanitizeName(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsControl(c) || Forbidden.Contains(c)) continue;
            builder.Append(c);
            if (builder.Length >= MaxNameLength) break;
        }

        var clean = builder.ToString().Trim();
        return clean.Length == 0 ? "Unnamed" : clean;
    }

    public static byte[] Build(RoomAnnouncement room)
    {
        var line = string.Join('|',
            Magic,
            Version,
            room.RoomId,
            room.SessionPort,
            room.Players,
            room.MaxPlayers,
            room.Fingerprint,
            SanitizeName(room.HostName),
            SanitizeName(room.RoomName));
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        if (bytes.Length > MaxMessageBytes) throw new InvalidOperationException("Discovery message is too large.");
        return bytes;
    }

    public static bool TryParse(ReadOnlySpan<byte> data, IPAddress source, DateTimeOffset now,
        out RoomAnnouncement? room)
    {
        room = null;
        if (data.Length is 0 or > MaxMessageBytes) return false;
        if (!LanAddressing.IsLocal(source)) return false;

        string line;
        try
        {
            line = new UTF8Encoding(false, true).GetString(data).TrimEnd('\n', '\r');
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        var parts = line.Split('|');
        if (parts.Length != 9) return false;
        if (!string.Equals(parts[0], Magic, StringComparison.Ordinal)) return false;
        if (!byte.TryParse(parts[1], out var version) || version != Version) return false;
        if (!IsHexId(parts[2])) return false;
        if (!int.TryParse(parts[3], out var port) || port is < 1024 or > 65535) return false;
        if (!int.TryParse(parts[4], out var players) || players is < 0 or > 8) return false;
        if (!int.TryParse(parts[5], out var maxPlayers) || maxPlayers is < 1 or > 8) return false;
        if (players > maxPlayers) return false;
        if (!IsHexFingerprint(parts[6])) return false;
        if (!IsCleanName(parts[7]) || !IsCleanName(parts[8])) return false;

        room = new RoomAnnouncement(parts[2], parts[8], parts[7], parts[6], source, port,
            players, maxPlayers, now);
        return true;
    }

    private static bool IsHexId(string value) =>
        value.Length == 8 && value.All(char.IsAsciiHexDigit);

    private static bool IsHexFingerprint(string value) =>
        value.Length == 16 && value.All(char.IsAsciiHexDigitUpper);

    private static bool IsCleanName(string value) =>
        value.Length is > 0 and <= MaxNameLength && !value.Any(c => char.IsControl(c) || c == '|');

    public static string ShortFingerprint(string fingerprint)
    {
        var text = fingerprint.ToUpperInvariant();
        return text.Length == 16 ? $"{text[..4]} {text[4..8]} {text[8..12]} {text[12..]}" : text;
    }
}

/// <summary>Deduplicates announcements and drops expired rooms. Pure logic, no sockets.</summary>
public sealed class RoomDirectory(TimeSpan ttl)
{
    private readonly Dictionary<string, RoomAnnouncement> rooms = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan Ttl { get; } = ttl;

    public void Update(RoomAnnouncement room, DateTimeOffset now)
    {
        lock (rooms)
        {
            rooms[room.RoomId] = room with { LastSeen = now };
        }
    }

    public IReadOnlyList<RoomAnnouncement> Snapshot(DateTimeOffset now)
    {
        lock (rooms)
        {
            foreach (var stale in rooms.Where(pair => now - pair.Value.LastSeen > Ttl).Select(pair => pair.Key).ToArray())
                rooms.Remove(stale);
            return rooms.Values.OrderBy(room => room.RoomName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
    }

    public int Count
    {
        get
        {
            lock (rooms) return rooms.Count;
        }
    }

    public void Clear()
    {
        lock (rooms) rooms.Clear();
    }
}

/// <summary>Broadcasts a room announcement on one selected adapter. Never crosses a gateway.</summary>
public sealed class RoomDiscoveryHost : IDisposable
{
    private readonly LanAdapter adapter;
    private readonly Func<RoomAnnouncement> snapshot;
    private readonly TimeSpan period;
    private readonly UdpClient client;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private int disposed;

    public RoomDiscoveryHost(LanAdapter adapter, Func<RoomAnnouncement> snapshot, TimeSpan? period = null)
    {
        this.adapter = adapter;
        this.snapshot = snapshot;
        this.period = period ?? TimeSpan.FromSeconds(2);

        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.EnableBroadcast = true;
        socket.Bind(new IPEndPoint(adapter.Address, 0));
        if (OperatingSystem.IsWindows()) LanProbe.ScopeSocket(socket, adapter);
        socket.Ttl = 1;
        client = new UdpClient { Client = socket };
        loop = AdvertiseAsync(stop.Token);
    }

    private async Task AdvertiseAsync(CancellationToken token)
    {
        var targets = new List<IPEndPoint> { new(IPAddress.Broadcast, DiscoveryProtocol.Port) };
        if (adapter.DirectedBroadcast is { } directed)
            targets.Add(new IPEndPoint(directed, DiscoveryProtocol.Port));

        while (!token.IsCancellationRequested)
        {
            try
            {
                var bytes = DiscoveryProtocol.Build(snapshot());
                foreach (var target in targets)
                {
                    try
                    {
                        await client.SendAsync(bytes, target, token).ConfigureAwait(false);
                    }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { return; }
                }
            }
            catch (InvalidOperationException) { }
            catch (OperationCanceledException) { return; }

            try
            {
                await Task.Delay(period, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { return; }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        try
        {
            loop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException) { }
        client.Dispose();
        stop.Dispose();
    }
}

/// <summary>Listens for room announcements on the subnet. Announcements stay untrusted until pairing.</summary>
public sealed class RoomDiscoveryBrowser : IDisposable
{
    private readonly UdpClient client;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private readonly RoomDirectory directory;
    private int disposed;

    public RoomDirectory Directory => directory;

    public RoomDiscoveryBrowser(TimeSpan? ttl = null)
    {
        directory = new RoomDirectory(ttl ?? TimeSpan.FromSeconds(6));
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        socket.Bind(new IPEndPoint(IPAddress.Any, DiscoveryProtocol.Port));
        client = new UdpClient { Client = socket };
        loop = ListenAsync(stop.Token);
    }

    private async Task ListenAsync(CancellationToken token)
    {
        var buffer = new byte[DiscoveryProtocol.MaxMessageBytes];
        while (!token.IsCancellationRequested)
        {
            try
            {
                var result = await client.ReceiveAsync(token).ConfigureAwait(false);
                if (DiscoveryProtocol.TryParse(result.Buffer, result.RemoteEndPoint.Address,
                        DateTimeOffset.UtcNow, out var room) && room is not null)
                {
                    directory.Update(room, DateTimeOffset.UtcNow);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                if (token.IsCancellationRequested) return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    public IReadOnlyList<RoomAnnouncement> Rooms() => directory.Snapshot(DateTimeOffset.UtcNow);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        try
        {
            loop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException) { }
        client.Dispose();
        stop.Dispose();
    }
}
