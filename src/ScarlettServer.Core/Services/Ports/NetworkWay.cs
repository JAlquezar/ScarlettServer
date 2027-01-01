using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ScarlettServer.Services.Ports;

/// <summary>What an address of IPv4 is good for. Only a public one can be reached from the Internet.</summary>
public enum AddressKind { Public, Home, Provider, None }

/// <summary>A way out of this PC: its own address in that network and the one of the router.</summary>
public sealed record NetworkWay(IPAddress Local, IPAddress Router)
{
    private const int SearchPort = 1900;

    /// <summary>Where it is asked for: the router itself, and the group where everything with UPnP listens.</summary>
    public IReadOnlyList<IPEndPoint> AskAt { get; init; } = [new(Router, SearchPort), new(IPAddress.Parse("239.255.255.250"), SearchPort)];

    /// <summary>The ways of this PC, first the one that Windows uses to go out. Without a router there is none.</summary>
    public static IReadOnlyList<NetworkWay> OfThisComputer()
    {
        var ways = new List<NetworkWay>();
        foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            IPInterfaceProperties has = card.GetIPProperties();
            foreach (IPAddress router in has.GatewayAddresses.Select(g => g.Address).Where(IsUsable))
                if (has.UnicastAddresses.FirstOrDefault(u => IsUsable(u.Address) && SameNetwork(u.Address, router, u.PrefixLength)) is { } mine) ways.Add(new(mine.Address, router));
        }
        IPAddress? first = WayOut();
        return [.. ways.OrderByDescending(w => w.Local.Equals(first)).DistinctBy(w => w.Router)];
    }

    public static AddressKind KindOf(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return AddressKind.None;
        byte[] b = address.GetAddressBytes();
        return b[0] switch
        {
            10 => AddressKind.Home,
            172 when b[1] is >= 16 and < 32 => AddressKind.Home,
            192 when b[1] == 168 => AddressKind.Home,
            169 when b[1] == 254 => AddressKind.Home,
            100 when b[1] is >= 64 and < 128 => AddressKind.Provider,  // RFC 6598, CGNAT
            192 when b[1] == 0 && b[2] == 0 => AddressKind.Provider,   // RFC 6333, IPv4 over IPv6
            0 or 127 or >= 224 => AddressKind.None,
            _ => AddressKind.Public,
        };
    }

    public static bool SameNetwork(IPAddress a, IPAddress b, int prefix)
    {
        byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes();
        if (x.Length != y.Length) return false;
        for (int bit = 0; bit < Math.Min(prefix, x.Length * 8); bit++)
            if (((x[bit / 8] ^ y[bit / 8]) & (0x80 >> (bit % 8))) != 0) return false;
        return true;
    }

    private static bool IsUsable(IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any) && !IPAddress.IsLoopback(a);

    /// <summary>The address that this PC would use to go out. Connecting a UDP socket sends nothing: it only chooses the way.</summary>
    private static IPAddress? WayOut()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect(IPAddress.Parse("192.0.2.1"), 9);
            return (s.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException) { return null; }
    }
}
