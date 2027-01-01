using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ScarlettServer.Services.Scripting;

/// <summary>A place that the owner lets the resources ask, as it is written: a name, an address or a range, with its port or without it.</summary>
public sealed record WebPlace(string Text, string? Name, IPAddress? Address, int Bits, int Port)
{
    public static IReadOnlyList<WebPlace> ReadAll(string? list) => Words(list).Select(Read).OfType<WebPlace>().ToList();
    public static string[] Words(string? list) => (list ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>nas.lan, localhost:8080, 192.168.1.20, 10.0.0.0/8, [fd00::1]:80 or *. Null when it is none of them.</summary>
    public static WebPlace? Read(string text)
    {
        string where = text.Trim().ToLowerInvariant(), port = "";
        if (where == "*") return new(where, null, null, 0, 0);
        if (where.StartsWith('[') && where.IndexOf(']') is > 0 and var end)
        {
            if (end + 1 < where.Length && where[end + 1] != ':') return null;
            (where, port) = (where[1..end], where[(end + 1)..]);
        }
        else if (where.Count(c => c == ':') == 1) (where, port) = (where[..where.IndexOf(':')], where[where.IndexOf(':')..]);
        int number = 0;
        if (port.Length > 0 && (!int.TryParse(port.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number is 0 or > 65535)) return null;

        string[] range = where.Split('/');
        if (range.Length <= 2 && IPAddress.TryParse(range[0], out IPAddress? address) && (address.AddressFamily == AddressFamily.InterNetworkV6 || range[0].Count(c => c == '.') == 3))
        {
            int all = address.GetAddressBytes().Length * 8, bits = all;
            if (range.Length == 2 && (!int.TryParse(range[1], NumberStyles.None, CultureInfo.InvariantCulture, out bits) || bits > all)) return null;
            return new(text.Trim().ToLowerInvariant(), null, address, bits, number);
        }
        return range.Length == 1 && Uri.CheckHostName(where) == UriHostNameType.Dns ? new(text.Trim().ToLowerInvariant(), where, null, 0, number) : null;
    }

    public bool Covers(string host, IPAddress at, int port)
    {
        if (Port != 0 && Port != port) return false;
        if (Name is not null) return Name.Equals(host.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
        return Address is null || WebGate.Within(at, Address, Bits);
    }
}

/// <summary>It was not asked, because it is not a place of the internet and the owner did not say that it could be.</summary>
public sealed class WebPlaceException(string place) : Exception($"{place} is inside the network of the server, and its owner did not allow it")
{
    public string Place => place;
}

/// <summary>
/// Where the resources may ask. The internet, always. What is inside the machine or the network of the owner, only if it is in the
/// list, except this same server. What counts is the address that is connected to, whatever name or link led there.
/// </summary>
public sealed class WebGate(Func<string> allowed, Func<int> ownPort, TimeSpan patience)
{
    private static readonly (IPAddress From, int Bits)[] NotInternet = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3", "168.63.129.16/32",
        "2001::/23", "2001:db8::/32", "3fff::/20",
    }.Select(r => r.Split('/')).Select(r => (IPAddress.Parse(r[0]), int.Parse(r[1], CultureInfo.InvariantCulture))).ToArray();
    private static readonly IPAddress Global = IPAddress.Parse("2000::"), SixToFour = IPAddress.Parse("2002::"), Nat64 = IPAddress.Parse("64:ff9b::");

    private readonly object _gate = new();
    private string? _list;
    private HttpClient? _following, _staying;

    /// <summary>With another list they are others, so that nothing goes through a connection of before.</summary>
    public HttpClient Client(bool follow)
    {
        lock (_gate)
        {
            string now = allowed();
            if (now != _list)
            {
                IReadOnlyList<WebPlace> places = WebPlace.ReadAll(now);
                (_list, _following, _staying) = (now, Make(true, places), Make(false, places));
            }
            return follow ? _following! : _staying!;
        }
    }

    private HttpClient Make(bool follow, IReadOnlyList<WebPlace> places) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = follow, MaxAutomaticRedirections = 8, UseCookies = false, AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(15),
        UseProxy = false,  // through one, the address that is connected to would be its own
        ConnectCallback = async (to, ct) => await ConnectAsync(to.DnsEndPoint.Host, to.DnsEndPoint.Port, places, ct),
    }) { Timeout = patience };

    private async Task<Stream> ConnectAsync(string host, int port, IReadOnlyList<WebPlace> places, CancellationToken ct)
    {
        IPAddress[] all = await Dns.GetHostAddressesAsync(host, ct);
        List<IPAddress> good = all.Where(a => !IsInside(a) || IsThisServer(a, port) || places.Any(p => p.Covers(host, a, port))).ToList();
        if (good.Count == 0 && all.Length > 0) throw new WebPlaceException(host.Contains(':') ? $"[{host.Trim('[', ']')}]:{port}" : $"{host}:{port}");
        Exception? last = null;
        foreach (IPAddress address in good)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(address, port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex)
            {
                socket.Dispose();
                if (ex is not SocketException) throw;
                last = ex;
            }
        }
        throw last ?? new SocketException((int)SocketError.HostNotFound);
    }

    /// <summary>Everybody can ask this same server from outside, so the resources can too.</summary>
    private bool IsThisServer(IPAddress address, int port)
    {
        if (port != ownPort()) return false;
        if (IPAddress.IsLoopback(Plain(address))) return true;
        try { return NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Any(u => u.Address.Equals(Plain(address))); }
        catch (NetworkInformationException) { return false; }
    }

    /// <summary>Whether it is anything but an address of the internet. One that carries another inside is as the one that it carries.</summary>
    public static bool IsInside(IPAddress address)
    {
        address = Plain(address);
        if (NotInternet.Any(r => Within(address, r.From, r.Bits))) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork) return false;
        byte[] b = address.GetAddressBytes();
        if (Within(address, Nat64, 96)) return IsInside(new IPAddress(b.AsSpan(12, 4)));
        if (Within(address, SixToFour, 16)) return IsInside(new IPAddress(b.AsSpan(2, 4)));
        return !Within(address, Global, 3);
    }

    internal static bool Within(IPAddress address, IPAddress from, int bits)
    {
        byte[] a = Plain(address).GetAddressBytes(), f = from.GetAddressBytes();
        if (a.Length != f.Length) return false;
        for (int i = 0; bits > 0; i++, bits -= 8)
            if (((a[i] ^ f[i]) & (bits >= 8 ? 0xFF : 0xFF << (8 - bits))) != 0) return false;
        return true;
    }

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
