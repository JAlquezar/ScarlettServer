using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services.Ports;

/// <summary>Asks who opens ports in a network (SSDP), and only listens to the router of that network.</summary>
public static class RouterFinder
{
    private const int MostAnswers = 32, MostPlaces = 4;
    private static readonly string[] Wanted =
    [
        "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
        "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANPPPConnection:1",
    ];

    /// <summary>The router, ready for orders, or null when nobody answers in that time.</summary>
    public static async Task<RouterControl?> FindAsync(NetworkWay way, TimeSpan patience, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(patience);
        using var udp = new UdpClient(new IPEndPoint(way.Local, 0));
        var places = new HashSet<Uri>();
        try
        {
            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, way.Local.GetAddressBytes());
            foreach (string wanted in Wanted)
                foreach (IPEndPoint at in way.AskAt) await SearchAsync(udp, at, wanted, limit.Token);
            for (int heard = 0; heard < MostAnswers && places.Count < MostPlaces; heard++)
            {
                UdpReceiveResult answer = await ReceiveAsync(udp, limit.Token);
                if (!answer.RemoteEndPoint.Address.Equals(way.Router) || RouterControl.OwnAddress(PlaceIn(answer.Buffer), null, way.Router) is not { } place || !places.Add(place)) continue;
                if (await TryAsync(way, place, patience, ct) is { } router) return router;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* nobody else */ }
        catch (SocketException) { /* that network went away */ }
        return null;
    }

    private static async Task<RouterControl?> TryAsync(NetworkWay way, Uri place, TimeSpan patience, CancellationToken ct)
    {
        var router = new RouterControl(way, patience);
        try
        {
            if (await router.ReadAsync(place, ct)) return router;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException || (ex is OperationCanceledException && !ct.IsCancellationRequested)) { /* it gave an address and does not answer there */ }
        catch { router.Dispose(); throw; }
        router.Dispose();
        return null;
    }

    private static async Task SearchAsync(UdpClient udp, IPEndPoint at, string wanted, CancellationToken ct)
    {
        byte[] ask = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: {wanted}\r\n\r\n");
        try { await udp.SendAsync(ask, at, ct); }
        catch (SocketException) { /* a network without groups: the router is also asked directly */ }
    }

    private static async Task<UdpReceiveResult> ReceiveAsync(UdpClient udp, CancellationToken ct)
    {
        while (true)
        {
            try { return await udp.ReceiveAsync(ct); }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset) { /* the router has nobody at that port. The next one. */ }
        }
    }

    /// <summary>The LOCATION of an answer.</summary>
    private static string? PlaceIn(byte[] answer) => answer.Length > 4096 ? null : Encoding.ASCII.GetString(answer).Split('\n')
        .Where(l => l.StartsWith("location:", StringComparison.OrdinalIgnoreCase)).Select(l => l["location:".Length..].Trim()).FirstOrDefault();
}
