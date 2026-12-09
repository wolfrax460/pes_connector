using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PesConnector;

public sealed class LanProbe : IDisposable
{
    public const int Port = 42717;
    private static readonly byte[] Request = "PESC1PING"u8.ToArray();
    private static readonly byte[] Reply = "PESC1PONG"u8.ToArray();
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private int disposed;

    public static bool IsLocal(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31
            || b[0] == 192 && b[1] == 168
            || b[0] == 169 && b[1] == 254 && b[2] is > 0 and < 255
            || b[0] == 127;
    }

    public static bool TryParseAddress(string text, [NotNullWhen(true)] out IPAddress? address)
    {
        text = text.Trim();
        if (IPAddress.TryParse(text, out var candidate) && IsLocal(candidate) && candidate.ToString() == text)
        {
            address = candidate;
            return true;
        }
        address = null;
        return false;
    }

    public bool IsRunning => !loop.IsCompleted;
    public Task Completion => loop;

    public static IPAddress[] Addresses() => GetAdapterAddresses()
        .Select(adapter => adapter.Address).ToArray();

    private static IEnumerable<AdapterAddress> GetAdapterAddresses() => EnumerateAdapterAddresses()
        .Distinct()
        .GroupBy(adapter => adapter.Address)
        .Where(addresses => addresses.Count() == 1)
        .Select(addresses => addresses.First());

    private static IEnumerable<AdapterAddress> EnumerateAdapterAddresses()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is
                NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
                continue;

            AdapterAddress[] addresses;
            try
            {
                var properties = adapter.GetIPProperties();
                var candidates = properties.UnicastAddresses.Where(unicast =>
                    IsLocal(unicast.Address) && !IPAddress.IsLoopback(unicast.Address)
                    && unicast.PrefixLength is > 0 and < 32).ToArray();
                if (candidates.Length == 0) continue;

                var ipv4 = properties.GetIPv4Properties();
                if (ipv4 is null || ipv4.Index <= 0) continue;
                addresses = candidates.Select(unicast =>
                    new AdapterAddress(unicast.Address, unicast.PrefixLength, ipv4.Index)).ToArray();
            }
            catch (NetworkInformationException)
            {
                // A disappearing or unreadable interface must not hide the other adapters.
                continue;
            }

            foreach (var address in addresses)
                yield return address;
        }
    }

    internal static bool IsSameLink(IPAddress source, IPAddress target, int prefixLength)
    {
        if (!IsLocal(source) || !IsLocal(target) || IPAddress.IsLoopback(source) != IPAddress.IsLoopback(target)
            || prefixLength is < 1 or > 32)
            return false;

        var mask = uint.MaxValue << (32 - prefixLength);
        var sourceValue = BinaryPrimitives.ReadUInt32BigEndian(source.GetAddressBytes());
        var targetValue = BinaryPrimitives.ReadUInt32BigEndian(target.GetAddressBytes());
        var network = sourceValue & mask;
        if ((targetValue & mask) != network) return false;
        // A /31 point-to-point LAN uses both address values as endpoint addresses.
        return prefixLength >= 31 || targetValue != network && targetValue != (network | ~mask);
    }

    public LanProbe(IPAddress address)
    {
        if (!IsLocal(address)) throw new ArgumentException("Select a local IPv4 address.", nameof(address));
        var scope = IPAddress.IsLoopback(address)
            ? null : GetAdapterAddresses().FirstOrDefault(adapter => adapter.Address.Equals(address))
                ?? throw new InvalidOperationException("The selected LAN address is ambiguous or no longer available.");
        listener = new TcpListener(address, Port);
        try
        {
            listener.ExclusiveAddressUse = true;
            if (scope is not null) ScopeSocket(listener.Server, scope);
            listener.Start(8);
            loop = ServeAsync(scope, stop.Token);
        }
        catch
        {
            listener.Stop();
            stop.Dispose();
            throw;
        }
    }

    private async Task ServeAsync(AdapterAddress? scope, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                try
                {
                    if (client.Client.RemoteEndPoint is not IPEndPoint peer
                        || (scope is null ? !IPAddress.IsLoopback(peer.Address) : !scope.CanReach(peer.Address)))
                        continue;
                    if (scope is not null) ScopeSocket(client.Client, scope);

                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(2));
                    using var stream = client.GetStream();
                    var buffer = new byte[Request.Length];
                    await stream.ReadExactlyAsync(buffer, deadline.Token).ConfigureAwait(false);
                    if (buffer.AsSpan().SequenceEqual(Request)
                        && (scope is null || scope.CanReach(peer.Address)))
                        await stream.WriteAsync(Reply, deadline.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
                catch (SocketException) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (SocketException) { }
        finally
        {
            listener.Stop();
        }
    }

    public static async Task<double> CheckAsync(IPAddress address, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!IsLocal(address)) throw new ArgumentException("Use a private, link-local or loopback IPv4 address.", nameof(address));
        AdapterAddress? scope = null;
        if (!IPAddress.IsLoopback(address))
        {
            var routes = GetAdapterAddresses().Where(adapter => adapter.CanReach(address))
                .DistinctBy(adapter => adapter.InterfaceIndex).Take(2).ToArray();
            scope = routes.Length switch
            {
                1 => routes[0],
                0 => throw new InvalidOperationException("No direct route to that host was found. Check that both PCs share the same LAN."),
                _ => throw new InvalidOperationException("More than one adapter has a direct route to that address. Use an unambiguous test LAN.")
            };
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var client = new TcpClient(AddressFamily.InterNetwork);
        if (scope is not null)
        {
            ScopeSocket(client.Client, scope);
            client.Client.Bind(new IPEndPoint(scope.Address, 0));
        }

        try
        {
            await client.ConnectAsync(address, Port, deadline.Token).ConfigureAwait(false);
            if (scope is not null && !scope.CanReach(address))
                throw new InvalidOperationException("The direct route changed during the connection.");
            using var stream = client.GetStream();
            var watch = Stopwatch.StartNew();
            await stream.WriteAsync(Request, deadline.Token).ConfigureAwait(false);
            var buffer = new byte[Reply.Length];
            await stream.ReadExactlyAsync(buffer, deadline.Token).ConfigureAwait(false);
            if (!buffer.AsSpan().SequenceEqual(Reply)) throw new IOException("Unexpected probe reply.");
            return watch.Elapsed.TotalMilliseconds;
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw new TimeoutException("Probe timed out. Check that the host listener is running and reachable.", ex);
        }
    }

    private static void ScopeSocket(Socket socket, AdapterAddress adapter)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("LAN diagnostics require Windows.");
        // Winsock's IP_UNICAST_IF selects the outgoing IPv4 interface by index.
        const SocketOptionName unicastInterface = (SocketOptionName)31;
        var index = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(index, adapter.InterfaceIndex);
        socket.SetSocketOption(SocketOptionLevel.IP, unicastInterface, index);
        socket.Ttl = 1;
    }

    private sealed record AdapterAddress(IPAddress Address, int PrefixLength, int InterfaceIndex)
    {
        public bool CanReach(IPAddress peer) =>
            IsSameLink(Address, peer, PrefixLength) && OperatingSystem.IsWindows()
            && GetBestRoute(BitConverter.ToUInt32(peer.GetAddressBytes()),
                BitConverter.ToUInt32(Address.GetAddressBytes()), out var route) == 0
            && route.InterfaceIndex == (uint)InterfaceIndex && route.Mask != 0 && route.NextHop == 0;
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetBestRoute(uint destination, uint source, out IpForwardRow route);

    // Windows MIB_IPFORWARDROW layout. IPv4 addresses are in network byte order.
    [StructLayout(LayoutKind.Sequential)]
    private struct IpForwardRow
    {
        public uint Destination;
        public uint Mask;
        public uint Policy;
        public uint NextHop;
        public uint InterfaceIndex;
        public uint Type;
        public uint Protocol;
        public uint Age;
        public uint NextHopAs;
        public uint Metric1;
        public uint Metric2;
        public uint Metric3;
        public uint Metric4;
        public uint Metric5;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            stop.Cancel();
            loop.GetAwaiter().GetResult();
        }
        finally
        {
            stop.Dispose();
        }
    }
}
