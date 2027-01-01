using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace ScarlettServer.Services;

/// <summary>
/// To speak with the hub. It takes the address of the server from where the notice comes, and the game is only played by IPv4: with a notice
/// by IPv6 the directory gave an address where nobody could enter. IPv6 is left for whoever has nothing else.
/// </summary>
public static class Ipv4First
{
    public static SocketsHttpHandler Handler() => new() { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectCallback = ConnectAsync };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext to, CancellationToken ct)
    {
        IPAddress[] all = await Dns.GetHostAddressesAsync(to.DnsEndPoint.Host, ct);
        Exception? last = null;
        foreach (IPAddress address in all.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
        {
            var s = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await s.ConnectAsync(address, to.DnsEndPoint.Port, ct);
                return new NetworkStream(s, ownsSocket: true);
            }
            catch (Exception ex)
            {
                s.Dispose();
                last = ex;
                if (ct.IsCancellationRequested) break;
            }
        }
        throw last ?? new SocketException((int)SocketError.HostNotFound);
    }
}
