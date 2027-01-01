using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Bazaar;

/// <summary>One of its repositories, at the commit that was tried. <paramref name="Into"/> is its place inside the folder of the set, or empty.</summary>
public sealed record FrameworkRepository(string Url, string Commit, string Into, string ContentSha256);

/// <summary>A framework of FiveM: many resources that come together. <paramref name="Core"/> is the one that the others need.</summary>
public sealed record FrameworkSet(
    string Id, string Title, string Core, string Version, string[] Authors, string License, string Homepage,
    string SummaryEn, string SummaryEs, string LimitsEn, string LimitsEs, long Size, FrameworkRepository[] Repositories,
    string SummaryPt = "", string LimitsPt = "")
{
    /// <summary>As the bazaar shows it.</summary>
    public BazaarItem Item => new(Id, Title, Version, Authors, License, Homepage, SummaryEn, SummaryEs, LimitsEn, LimitsEs, ["framework"], [], Starts: true, "", Size, Tested: false, SummaryPt, LimitsPt);
}

/// <summary>
/// ESX and QBCore, for who has never put one. This server downloads them from their official repositories: neither Scarlett nor its hub
/// keeps or gives a copy. Only the commits that were tried, and a file that is not the one of then stops everything.
/// </summary>
public static class FrameworkSets
{
    private const int AtOnce = 4;
    private const long MostBytes = 128L * 1024 * 1024;
    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly Lazy<IReadOnlyList<FrameworkSet>> Known = new(Read);

    public static IReadOnlyList<FrameworkSet> All => Known.Value;

    private sealed record Book(FrameworkSet[] Sets);

    private static IReadOnlyList<FrameworkSet> Read()
    {
        using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("compat/frameworks.json") ?? throw new InvalidOperationException("compat/frameworks.json is not inside the program");
        return JsonSerializer.Deserialize<Book>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Sets;
    }

    /// <summary>Downloads the set and leaves it in <paramref name="file"/> as one package, whose only folder has the name of the set.</summary>
    public static async Task PackAsync(FrameworkSet set, string file, HttpClient? http, IProgress<double>? progress, CancellationToken ct)
    {
        string turn = file + ".parts";
        Directory.CreateDirectory(turn);
        try
        {
            int done = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0, set.Repositories.Length), new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = ct }, async (i, token) =>
            {
                await DownloadAsync(set.Repositories[i], Path.Combine(turn, i + ".zip"), http ?? Shared, token);
                progress?.Report((double)Interlocked.Increment(ref done) / set.Repositories.Length);
            });
            await using FileStream to = File.Create(file);
            using var all = new ZipArchive(to, ZipArchiveMode.Create);
            for (int i = 0; i < set.Repositories.Length; i++) await CopyAsync(set, set.Repositories[i], Path.Combine(turn, i + ".zip"), all, ct);
        }
        catch
        {
            File.Delete(file);
            throw;
        }
        finally { Directory.Delete(turn, recursive: true); }
    }

    private static async Task DownloadAsync(FrameworkRepository r, string file, HttpClient http, CancellationToken ct)
    {
        string from = $"{r.Url.Replace("https://github.com/", "https://codeload.github.com/", StringComparison.Ordinal)[..^".git".Length]}/zip/{r.Commit}";
        using HttpResponseMessage res = await http.GetAsync(from, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException(I18n.F("str.bz.why_source_fmt", from, (int)res.StatusCode));
        await using Stream body = await res.Content.ReadAsStreamAsync(ct);
        await using FileStream to = File.Create(file);
        byte[] part = new byte[81920];
        long total = 0;
        for (int n; (n = await body.ReadAsync(part, ct)) > 0;)
        {
            if ((total += n) > MostBytes) throw new InvalidDataException(I18n.T("str.bz.why_size"));
            await to.WriteAsync(part.AsMemory(0, n), ct);
        }
    }

    /// <summary>
    /// GitHub puts everything in one folder and does not promise the same zip twice, so what counts is what is inside: SHA-256 of a line for
    /// each file, "path NUL sha256 LF", in the order of their paths, as in the hub. What begins with a dot is of the editor and of GitHub.
    /// </summary>
    private static async Task CopyAsync(FrameworkSet set, FrameworkRepository r, string zip, ZipArchive all, CancellationToken ct)
    {
        var digests = new SortedDictionary<string, string>(StringComparer.Ordinal);
        long total = 0;
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry e in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            string inside = e.FullName[(e.FullName.IndexOf('/') + 1)..];
            if (inside.Split('/').Any(p => p.StartsWith('.'))) continue;
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using Stream from = e.Open();
            await using Stream to = all.CreateEntry(string.Join('/', new[] { set.Id, r.Into, inside }.Where(p => p.Length > 0)), CompressionLevel.Fastest).Open();
            byte[] part = new byte[81920];
            for (int n; (n = await from.ReadAsync(part, ct)) > 0;)
            {
                if ((total += n) > MostBytes) throw new InvalidDataException(I18n.T("str.bz.why_size"));
                digest.AppendData(part, 0, n);
                await to.WriteAsync(part.AsMemory(0, n), ct);
            }
            digests[inside] = Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant();
        }
        string seen = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(digests.Select(d => $"{d.Key}\0{d.Value}\n"))))).ToLowerInvariant();
        if (seen != r.ContentSha256) throw new InvalidDataException(I18n.F("str.bz.why_digest_fmt", r.Url));
    }
}
