using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PesConnector.Networking;

/// <summary>
/// One usable IPv4 address on a local adapter. Loopback is never returned here;
/// the diagnostic probe handles loopback as an explicit test case.
/// </summary>
public sealed record LanAdapter(IPAddress Address, int PrefixLength, int InterfaceIndex, string Name, string Description)
{
    public bool IsLinkLocal => Address.GetAddressBytes() is [169, 254, ..];

    /// <summary>Subnet-directed broadcast address for this prefix, or null for /31 and /32.</summary>
    public IPAddress? DirectedBroadcast
    {
        get
        {
            if (PrefixLength is < 1 or > 30) return null;
            var value = LanAddressing.ToNetworkValue(Address);
            var mask = uint.MaxValue << (32 - PrefixLength);
            var broadcast = value | ~mask;
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, broadcast);
            return new IPAddress(bytes);
        }
    }

    /// <summary>
    /// True when the peer is on the same subnet and Windows routes it directly
    /// through this interface without a gateway.
    /// </summary>
    public bool CanReach(IPAddress peer) =>
        LanAddressing.IsSameLink(Address, peer, PrefixLength)
        && OperatingSystem.IsWindows()
        && LanAddressing.TryBestRoute(Address, peer, out var route)
        && route.InterfaceIndex == (uint)InterfaceIndex
        && route.Mask != 0
        && route.NextHop == 0;

    public override string ToString() => $"{Address} · {Name}";
}

public static class LanAddressing
{
    public static bool IsLocal(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31
            || b[0] == 192 && b[1] == 168
            || b[0] == 169 && b[1] == 254 && b[2] is > 0 and < 255
            || b[0] == 127;
    }

    /// <summary>Accepts only a canonical four-octet literal on a private, link-local or loopback range.</summary>
    public static bool TryParseAddress(string? text, out IPAddress? address)
    {
        text = text?.Trim() ?? string.Empty;
        if (IPAddress.TryParse(text, out var candidate) && IsLocal(candidate) && candidate.ToString() == text)
        {
            address = candidate;
            return true;
        }

        address = null;
        return false;
    }

    /// <summary>
    /// Accepts "192.168.1.10" or "192.168.1.10:42718". The address must pass
    /// <see cref="TryParseAddress"/>; the port must be 1 to 65535. A missing port uses the default.
    /// </summary>
    public static bool TryParseEndpoint(string? text, int defaultPort, out IPAddress? address, out int port)
    {
        address = null;
        port = defaultPort;
        text = text?.Trim() ?? string.Empty;
        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            if (colon != text.LastIndexOf(':')) return false; // more than one colon: not an IPv4 endpoint
            var portText = text[(colon + 1)..];
            text = text[..colon];
            if (portText.Length is 0 or > 5 || !portText.All(char.IsAsciiDigit)) return false;
            port = int.Parse(portText, System.Globalization.CultureInfo.InvariantCulture);
            if (port is < 1 or > 65535) return false;
        }

        if (!TryParseAddress(text, out address) || address is null)
        {
            address = null;
            return false;
        }

        return true;
    }

    public static IReadOnlyList<LanAdapter> Adapters() => Enumerate()
        .GroupBy(adapter => adapter.Address)
        .Where(group => group.Count() == 1)
        .Select(group => group.First())
        .ToArray();

    public static LanAdapter? Find(IPAddress address) =>
        Adapters().FirstOrDefault(adapter => adapter.Address.Equals(address));

    private static IEnumerable<LanAdapter> Enumerate()
    {
        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            yield break;
        }

        foreach (var adapter in interfaces)
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is
                NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
                continue;

            LanAdapter[] found;
            try
            {
                var properties = adapter.GetIPProperties();
                var ipv4 = properties.GetIPv4Properties();
                if (ipv4 is null || ipv4.Index <= 0) continue;

                found = properties.UnicastAddresses
                    .Where(unicast => IsLocal(unicast.Address) && !IPAddress.IsLoopback(unicast.Address)
                        && unicast.PrefixLength is > 0 and < 32)
                    .Select(unicast => new LanAdapter(unicast.Address, unicast.PrefixLength, ipv4.Index,
                        adapter.Name, adapter.Description ?? adapter.Name))
                    .ToArray();
            }
            catch (NetworkInformationException)
            {
                // A disappearing or unreadable interface must not hide the other adapters.
                continue;
            }

            foreach (var address in found)
                yield return address;
        }
    }

    /// <summary>
    /// Same-subnet test. The network and broadcast values of a normal prefix are not peers.
    /// A /31 point-to-point link uses both values as endpoint addresses.
    /// </summary>
    public static bool IsSameLink(IPAddress source, IPAddress target, int prefixLength)
    {
        if (!IsLocal(source) || !IsLocal(target) || IPAddress.IsLoopback(source) != IPAddress.IsLoopback(target)
            || prefixLength is < 1 or > 32)
            return false;

        var mask = uint.MaxValue << (32 - prefixLength);
        var sourceValue = ToNetworkValue(source);
        var targetValue = ToNetworkValue(target);
        var network = sourceValue & mask;
        if ((targetValue & mask) != network) return false;
        if (prefixLength == 32) return false;
        // A /31 point-to-point LAN uses both address values as endpoint addresses.
        return prefixLength >= 31 || targetValue != network && targetValue != (network | ~mask);
    }

    internal static uint ToNetworkValue(IPAddress address) =>
        BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    internal static bool TryBestRoute(IPAddress source, IPAddress destination, out IpForwardRow route)
    {
        if (!OperatingSystem.IsWindows())
        {
            route = default;
            return false;
        }

        try
        {
            return GetBestRoute(ToNetworkValue(destination), ToNetworkValue(source), out route) == 0;
        }
        catch (DllNotFoundException)
        {
            route = default;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            route = default;
            return false;
        }
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetBestRoute(uint destination, uint source, out IpForwardRow route);

    // Windows MIB_IPFORWARDROW layout. IPv4 addresses are in network byte order.
    [StructLayout(LayoutKind.Sequential)]
    internal struct IpForwardRow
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
}
