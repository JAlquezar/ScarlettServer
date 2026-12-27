using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Bazaar;

/// <summary>
/// Reads the bazaar of a hub. The first key that a hub shows is kept, and from then on another one is not believed until the owner says so.
/// </summary>
public sealed class BazaarClient(string keysFile, HttpClient? http = null)
{
    private const string SignedPrefix = "SCARLETT-BAZAAR-V1\n";
    private const int MostCatalogBytes = 4 * 1024 * 1024;
    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly TimeSpan CatalogLimit = TimeSpan.FromSeconds(12);
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http = http ?? Shared;

    private sealed record Envelope(string? Catalog, string? SignatureHex, string? PublicKeyHex);
    private sealed record Listing(int Format, BazaarItem?[]? Resources);

    /// <summary>Not being able to ask is a result. It only throws when <paramref name="ct"/> is cancelled.</summary>
    public async Task<BazaarCatalog> FetchAsync(string hubUrl, CancellationToken ct)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(ct);
        time.CancelAfter(CatalogLimit);
        try
        {
            using HttpResponseMessage res = await _http.GetAsync(Address(hubUrl), HttpCompletionOption.ResponseHeadersRead, time.Token);
            if (res.StatusCode == HttpStatusCode.NotFound) return Without(BazaarState.NoBazaar, I18n.T("str.bz.why_none"));
            if (!res.IsSuccessStatusCode) return Without(BazaarState.Unreachable, I18n.F("str.bz.why_status_fmt", (int)res.StatusCode));

            using var body = new MemoryStream();
            await CopyAsync(await res.Content.ReadAsStreamAsync(time.Token), body, MostCatalogBytes, null, time.Token);
            Envelope? got = JsonSerializer.Deserialize<Envelope>(body.ToArray(), Options);
            if (!Holds(got)) return Without(BazaarState.BadSignature, I18n.T("str.bz.why_signature"));
            if (!IsKnownKey(hubUrl, got!.PublicKeyHex!)) return Without(BazaarState.BadSignature, I18n.T("str.bz.why_key"));

            BazaarItem?[] items = JsonSerializer.Deserialize<Listing>(got.Catalog!, Options)?.Resources ?? [];
            return new BazaarCatalog(BazaarState.Ok, items.OfType<BazaarItem>().Where(i => i.IsWellMade).DistinctBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToList(), "");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Without(BazaarState.Unreachable, I18n.T("str.bz.why_timeout")); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { return Without(BazaarState.Unreachable, I18n.T("str.bz.why_offline")); }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException) { return Without(BazaarState.Unreachable, I18n.T("str.bz.why_text")); }
    }

    /// <summary>Leaves the package in <paramref name="file"/>, or nothing: one whose digest is not the one of the catalogue is not kept.</summary>
    public async Task DownloadAsync(string hubUrl, BazaarItem item, string file, IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string part = file + ".tmp";
        try
        {
            using HttpResponseMessage res = await _http.GetAsync($"{Address(hubUrl)}/{item.Id}/{item.Version}", HttpCompletionOption.ResponseHeadersRead, ct);
            res.EnsureSuccessStatusCode();
            string digest;
            await using (FileStream to = File.Create(part))
            {
                await CopyAsync(await res.Content.ReadAsStreamAsync(ct), to, item.Size, n => progress?.Report((double)n / item.Size), ct);
                to.Position = 0;
                digest = Convert.ToHexString(await SHA256.HashDataAsync(to, ct));
            }
            if (!digest.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(I18n.F("str.bz.why_digest_fmt", item.Id));
            File.Move(part, file, overwrite: true);
        }
        finally { File.Delete(part); }
    }

    /// <summary>The next key that this hub shows will be believed.</summary>
    public void ForgetKey(string hubUrl)
    {
        Dictionary<string, string> keys = Keys();
        if (keys.Remove(Name(hubUrl))) Save(keys);
    }

    private static string Name(string hubUrl) => hubUrl.Trim().TrimEnd('/').ToLowerInvariant();
    private static string Address(string hubUrl) => hubUrl.Trim().TrimEnd('/') + "/api/v1/bazaar";
    private static BazaarCatalog Without(BazaarState state, string reason) => new(state, [], reason);

    private static bool Holds(Envelope? e) =>
        e is { Catalog: not null, SignatureHex.Length: 128, PublicKeyHex.Length: 64 }
        && Snet2Ed25519.Verify(Convert.FromHexString(e.PublicKeyHex), Encoding.UTF8.GetBytes(SignedPrefix + e.Catalog), Convert.FromHexString(e.SignatureHex));

    private bool IsKnownKey(string hubUrl, string key)
    {
        Dictionary<string, string> keys = Keys();
        if (keys.TryGetValue(Name(hubUrl), out string? known)) return known.Equals(key, StringComparison.OrdinalIgnoreCase);
        keys[Name(hubUrl)] = key.ToLowerInvariant();
        Save(keys);
        return true;
    }

    private Dictionary<string, string> Keys() =>
        File.Exists(keysFile) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(keysFile)) ?? [] : [];

    private void Save(Dictionary<string, string> keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(keysFile)!);
        File.WriteAllText(keysFile + ".tmp", JsonSerializer.Serialize(keys));
        File.Move(keysFile + ".tmp", keysFile, overwrite: true);
    }

    private static async Task CopyAsync(Stream from, Stream to, long most, Action<long>? tell, CancellationToken ct)
    {
        byte[] part = new byte[81920];
        long total = 0;
        for (int n; (n = await from.ReadAsync(part, ct)) > 0;)
        {
            if ((total += n) > most) throw new InvalidDataException(I18n.T("str.bz.why_size"));
            await to.WriteAsync(part.AsMemory(0, n), ct);
            tell?.Invoke(total);
        }
    }
}
