using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Xml.Linq;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Tests;

/// <summary>A router with UPnP on loopback, as good or as bad as each test wants. Nothing goes out of this PC.</summary>
internal sealed class FakeRouter : IDisposable
{
    public sealed record Entry(string Client, string Port, string Name, int Seconds);

    private const string Wan = "urn:schemas-upnp-org:service:WANIPConnection:1";
    private readonly HttpListener _http = new();
    private readonly UdpClient _search = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly int _port = UdpTestServer.FreePort(tcp: true);

    public FakeRouter()
    {
        _http.Prefixes.Add($"http://127.0.0.1:{_port}/");
        _http.Start();
        Location = $"http://127.0.0.1:{_port}/igd.xml";
        _ = AnswerSearchesAsync();
        _ = ServeAsync();
    }

    public NetworkWay Way => new(IPAddress.Loopback, IPAddress.Loopback) { AskAt = [(IPEndPoint)_search.Client.LocalEndPoint!] };
    public ConcurrentDictionary<string, Entry> Entries { get; } = new();
    public ConcurrentQueue<string> Orders { get; } = new();

    public string Outside { get; set; } = "203.0.113.7";
    public string Location { get; set; }
    public string ControlUrl { get; set; } = "/control";
    public string Before { get; set; } = "<?xml version=\"1.0\"?>";
    /// <summary>The address from which it answers to a search.</summary>
    public IPAddress AnswersFrom { get; set; } = IPAddress.Loopback;
    public int RefusesWith { get; set; }
    public bool OnlyForever { get; set; }
    public bool SaysYesAndDoesNothing { get; set; }
    public TimeSpan Slow { get; set; }

    private async Task AnswerSearchesAsync()
    {
        try
        {
            while (true)
            {
                UdpReceiveResult ask = await _search.ReceiveAsync();
                byte[] answer = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nST: x\r\nLOCATION: {Location}\r\n\r\n");
                if (AnswersFrom.Equals(IPAddress.Loopback)) { await _search.SendAsync(answer, ask.RemoteEndPoint); continue; }
                using var other = new UdpClient(new IPEndPoint(AnswersFrom, 0));
                await other.SendAsync(answer, ask.RemoteEndPoint);
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SocketException) { /* closed */ }
    }

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                HttpListenerContext c = await _http.GetContextAsync();
                if (Slow > TimeSpan.Zero) await Task.Delay(Slow);
                string asked = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
                (int status, string body) = c.Request.HttpMethod == "GET" ? (200, Description()) : Obey(XDocument.Parse(asked).Descendants().First(e => e.Name.LocalName == "Body").Elements().Single());
                byte[] data = Encoding.UTF8.GetBytes(body);
                c.Response.StatusCode = status;
                try { await c.Response.OutputStream.WriteAsync(data); c.Response.Close(); }
                catch (HttpListenerException) { /* it did not want to read so much */ }
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or HttpListenerException) { /* closed */ }
    }

    private string Description() => $"{Before}<root xmlns=\"urn:schemas-upnp-org:device-1-0\"><device><deviceList><device><serviceList><service><serviceType>{Wan}</serviceType><controlURL>{SecurityElement.Escape(ControlUrl)}</controlURL></service></serviceList></device></deviceList></device></root>";

    private (int, string) Obey(XElement order)
    {
        string Of(string name) => order.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value ?? "";
        string what = order.Name.LocalName, key = $"{Of("NewProtocol")} {Of("NewExternalPort")}";
        Orders.Enqueue($"{what} {key}".TrimEnd());
        switch (what)
        {
            case "GetExternalIPAddress": return Yes($"<NewExternalIPAddress>{Outside}</NewExternalIPAddress>");
            case "GetSpecificPortMappingEntry":
                return Entries.TryGetValue(key, out Entry? e)
                    ? Yes($"<NewInternalPort>{e.Port}</NewInternalPort><NewInternalClient>{e.Client}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>{SecurityElement.Escape(e.Name)}</NewPortMappingDescription><NewLeaseDuration>{e.Seconds}</NewLeaseDuration>")
                    : No(714, "NoSuchEntryInArray");
            case "AddPortMapping":
                int seconds = int.Parse(Of("NewLeaseDuration"));
                if (RefusesWith != 0) return No(RefusesWith, "Not\u0007 authorized\n here");
                if (OnlyForever && seconds != 0) return No(725, "OnlyPermanentLeasesSupported");
                if (!SaysYesAndDoesNothing) Entries[key] = new(Of("NewInternalClient"), Of("NewInternalPort"), Of("NewPortMappingDescription"), seconds);
                return Yes("");
            case "DeletePortMapping": return Entries.TryRemove(key, out _) ? Yes("") : No(714, "NoSuchEntryInArray");
            default: return No(401, "Invalid Action");
        }

        (int, string) Yes(string values) => (200, Envelope($"<u:{what}Response xmlns:u=\"{Wan}\">{values}</u:{what}Response>"));
        static (int, string) No(int code, string words) => (500, Envelope($"<s:Fault><detail><UPnPError xmlns=\"urn:schemas-upnp-org:control-1-0\"><errorCode>{code}</errorCode><errorDescription>{words.Replace("\u0007", "")}</errorDescription></UPnPError></detail></s:Fault>"));
        static string Envelope(string body) => $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body>{body}</s:Body></s:Envelope>";
    }

    public void Dispose()
    {
        _search.Dispose();
        _http.Close();
    }
}
