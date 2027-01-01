using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ScarlettServer.Services.Ports;

/// <summary>What the router answers to one order. <paramref name="Code"/> is 0 when it did it, and -1 when it said nothing that can be read.</summary>
public sealed record RouterReply(int Code, string Words, IReadOnlyDictionary<string, string> Values)
{
    public bool Ok => Code == 0;
    public string this[string name] => Values.GetValueOrDefault(name, "");
}

/// <summary>
/// The orders of UPnP (Internet Gateway Device) to one router. Whoever answers in a network can say anything, so it is only spoken to at the
/// address of the router, from the address of this PC in that network, and only short answers that arrive in time are read.
/// </summary>
public sealed class RouterControl : IDisposable
{
    private const int MostBytes = 256 * 1024;
    private static readonly string[] Services = ["WANIPConnection:2", "WANIPConnection:1", "WANPPPConnection:1"];

    private readonly HttpClient _http;
    private Uri? _orders;
    private string _service = "";

    public NetworkWay Way { get; }

    public RouterControl(NetworkWay way, TimeSpan patience)
    {
        Way = way;
        _http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxResponseHeadersLength = 16,
            ConnectCallback = async (to, ct) =>
            {
                var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    s.Bind(new IPEndPoint(way.Local, 0));
                    await s.ConnectAsync(new IPEndPoint(way.Router, to.DnsEndPoint.Port), ct);
                    return new NetworkStream(s, ownsSocket: true);
                }
                catch { s.Dispose(); throw; }
            },
        }) { Timeout = patience, MaxResponseContentBufferSize = MostBytes };
    }

    /// <summary>An address that the router gives of itself. Any other one is not followed.</summary>
    public static Uri? OwnAddress(string? text, Uri? from, IPAddress router)
    {
        Uri? at = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 512) return null;
        if (!(from is null ? Uri.TryCreate(text.Trim(), UriKind.Absolute, out at) : Uri.TryCreate(from, text.Trim(), out at))) return null;
        return at.Scheme == Uri.UriSchemeHttp && at.HostNameType == UriHostNameType.IPv4 && IPAddress.TryParse(at.Host, out IPAddress? host) && host.Equals(router) && at.UserInfo.Length == 0 ? at : null;
    }

    /// <summary>Reads what the router says that it can do. False when it does not open ports.</summary>
    public async Task<bool> ReadAsync(Uri description, CancellationToken ct)
    {
        using HttpResponseMessage r = await _http.GetAsync(description, ct);
        if (!r.IsSuccessStatusCode || Parse(await r.Content.ReadAsStringAsync(ct)) is not { } page) return false;
        Uri from = OwnAddress(Child(page.Root!, "URLBase"), null, Way.Router) ?? description;
        var found = page.Descendants().Where(e => e.Name.LocalName == "service")
            .Select(e => (Type: Child(e, "serviceType"), Orders: OwnAddress(Child(e, "controlURL"), from, Way.Router)))
            .Where(s => s.Orders is not null && Services.Any(w => s.Type.EndsWith(":service:" + w, StringComparison.Ordinal)))
            .OrderBy(s => Array.FindIndex(Services, w => s.Type.EndsWith(w, StringComparison.Ordinal))).Take(4).ToList();
        foreach ((string type, Uri? orders) in found)
        {
            (_orders, _service) = (orders, type);
            // One with a cable and one with a telephone line may both be there, and only one is connected.
            if (found.Count == 1 || await OutsideAsync(ct) is not null) return true;
        }
        return found.Count > 0;
    }

    /// <summary>The address of the router in the Internet, or null when it has none or does not say it.</summary>
    public async Task<IPAddress?> OutsideAsync(CancellationToken ct) =>
        IPAddress.TryParse((await AskAsync("GetExternalIPAddress", [], ct))["NewExternalIPAddress"], out IPAddress? a) && a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any) ? a : null;

    public Task<RouterReply> FindAsync(string protocol, int port, CancellationToken ct) =>
        AskAsync("GetSpecificPortMappingEntry", [("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol)], ct);

    public Task<RouterReply> RemoveAsync(string protocol, int port, CancellationToken ct) =>
        AskAsync("DeletePortMapping", [("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol)], ct);

    public Task<RouterReply> AddAsync(string protocol, int port, string name, int seconds, CancellationToken ct) => AskAsync("AddPortMapping",
    [
        ("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol), ("NewInternalPort", $"{port}"), ("NewInternalClient", $"{Way.Local}"),
        ("NewEnabled", "1"), ("NewPortMappingDescription", name), ("NewLeaseDuration", $"{seconds}"),
    ], ct);

    private async Task<RouterReply> AskAsync(string order, (string Name, string Value)[] with, CancellationToken ct)
    {
        string body = $"<?xml version=\"1.0\"?>\r\n<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>"
            + $"<u:{order} xmlns:u=\"{SecurityElement.Escape(_service)}\">{string.Concat(with.Select(w => $"<{w.Name}>{SecurityElement.Escape(w.Value)}</{w.Name}>"))}</u:{order}></s:Body></s:Envelope>";
        using var ask = new HttpRequestMessage(HttpMethod.Post, _orders) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        ask.Headers.TryAddWithoutValidation("SOAPAction", $"\"{_service}#{order}\"");
        using HttpResponseMessage r = await _http.SendAsync(ask, ct);
        XDocument? page = Parse(await r.Content.ReadAsStringAsync(ct));
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement e in page?.Descendants().Where(e => !e.HasElements) ?? []) values.TryAdd(e.Name.LocalName, Clean(e.Value));
        if (r.IsSuccessStatusCode && page is not null && !values.ContainsKey("errorCode")) return new(0, "", values);
        return new(int.TryParse(values.GetValueOrDefault("errorCode"), out int code) && code != 0 ? code : -1, values.GetValueOrDefault("errorDescription", $"HTTP {(int)r.StatusCode}"), values);
    }

    private static string Child(XElement of, string name) => of.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";

    /// <summary>It goes to the log and to the screen: short, and without lines or colours of its own.</summary>
    private static string Clean(string text) => new([.. text.Trim().Where(c => !char.IsControl(c)).Take(80)]);

    private static XDocument? Parse(string text)
    {
        try
        {
            using XmlReader r = XmlReader.Create(new StringReader(text.TrimStart('﻿', ' ', '\r', '\n')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MostBytes });
            return XDocument.Load(r);
        }
        catch (XmlException) { return null; }
    }

    public void Dispose() => _http.Dispose();
}
