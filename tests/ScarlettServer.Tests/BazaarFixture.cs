using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>A hub that only exists here, with its own key. It answers what the real one does.</summary>
internal sealed class FakeHub : HttpMessageHandler
{
    public const string Url = "https://hub.test";
    private readonly Dictionary<string, (BazaarItem Item, byte[] Zip)> _shelf = [];
    public byte[] Seed { get; set; } = RandomNumberGenerator.GetBytes(32);
    public HttpStatusCode Answer { get; set; } = HttpStatusCode.OK;
    public bool Offline { get; set; }
    public Func<string, string> Tamper { get; set; } = catalog => catalog;

    public HttpClient Http() => new(this, disposeHandler: false);

    public BazaarItem Put(string id, string version, (string Path, string Text)[] files, string[]? needs = null, bool starts = true, string? sha = null)
    {
        byte[] zip = Zip(files.Select(f => ($"{id}/{f.Path}", f.Text)).ToArray());
        var item = new BazaarItem(id, id, version, ["Ana"], "MIT", "", "Does it.", "Lo hace.", "", "", ["admin"], needs ?? [], starts, sha ?? Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(), zip.Length, false);
        _shelf[id] = (item, zip);
        return item;
    }

    public static byte[] Zip(params (string Path, string Text)[] files)
    {
        using var to = new MemoryStream();
        using (var zip = new ZipArchive(to, ZipArchiveMode.Create, leaveOpen: true))
            foreach ((string path, string text) in files)
            {
                using Stream s = zip.CreateEntry(path).Open();
                s.Write(Encoding.UTF8.GetBytes(text));
            }
        return to.ToArray();
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Offline) throw new HttpRequestException("no network");
        if (Answer != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(Answer));
        string path = request.RequestUri!.AbsolutePath;
        if (path == "/api/v1/bazaar")
        {
            string catalog = JsonSerializer.Serialize(new { Format = 1, Resources = _shelf.Values.Select(s => s.Item) }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            byte[] signature = Snet2Ed25519.Sign(Seed, Encoding.UTF8.GetBytes("SCARLETT-BAZAAR-V1\n" + catalog));
            string body = JsonSerializer.Serialize(new { ok = true, catalog = Tamper(catalog), signatureHex = Convert.ToHexString(signature), publicKeyHex = Convert.ToHexString(Snet2Ed25519.GetPublicKey(Seed)) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
        string id = path.Split('/')[^2];
        return Task.FromResult(_shelf.TryGetValue(id, out var s2) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(s2.Zip) } : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
