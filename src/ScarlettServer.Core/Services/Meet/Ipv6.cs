using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace ScarlettServer.Services.Meet;

/// <summary>
/// What is needed of IPv6, where each PC has an address of its own and no router changes it. Who shares an address of IPv4 with other customers of their
/// provider, and cannot open ports, usually has it.
/// </summary>
public static class Ipv6
{
    /// <summary>One of the Internet (2000::/3). The ones with an address of IPv4 inside, 6to4 and Teredo, are left out: they arrive badly and hide whose they are.</summary>
    public static bool IsPublic(IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return false;
        byte[] b = a.GetAddressBytes();
        return (b[0] & 0xE0) == 0x20 && (b[0], b[1]) != (0x20, 0x02) && (b[0], b[1], b[2], b[3]) != (0x20, 0x01, 0, 0);
    }

    /// <summary>The one with which this PC goes out now: it has several, and the firewall of a router only lets in who was written to from that one.
    /// Connecting a UDP socket sends nothing: it only chooses the way.</summary>
    public static IPAddress? OfThisComputer()
    {
        if (!Socket.OSSupportsIPv6) return null;
        try
        {
            using var s = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
            s.Connect(IPAddress.Parse("2001:db8::1"), 9);
            return s.LocalEndPoint is IPEndPoint { Address: var mine } && IsPublic(mine) ? mine : null;
        }
        catch (SocketException) { return null; }
    }

    /// <summary>
    /// To speak with the hub that introduces both sides. It only gives the other side an address of IPv6 if it sees it come from there, so the notice goes
    /// by IPv6 when this PC has it, and by IPv4 when that does not work.
    /// </summary>
    public static SocketsHttpHandler Handler() => new() { PooledConnectionLifetime = TimeSpan.FromMinutes(2), ConnectCallback = ConnectAsync };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext to, CancellationToken ct)
    {
        IPAddress[] all = await Dns.GetHostAddressesAsync(to.DnsEndPoint.Host, ct);
        int six = OfThisComputer() is null ? 2 : 0;
        Exception? last = null;
        foreach (IPAddress address in all.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 1 : six))
        {
            var s = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (address.AddressFamily != AddressFamily.InterNetwork) patience.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                await s.ConnectAsync(address, to.DnsEndPoint.Port, patience.Token);
                return new NetworkStream(s, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                s.Dispose();
                last = ex;
                ct.ThrowIfCancellationRequested();
            }
        }
        throw last as SocketException ?? new SocketException((int)SocketError.HostUnreachable);
    }

    /// <summary>Who shares a limit: one address of IPv4, or the /64 that a house gets.</summary>
    public static IPAddress House(IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return a;
        byte[] b = a.GetAddressBytes();
        b.AsSpan(8).Clear();
        return new IPAddress(b);
    }
}
