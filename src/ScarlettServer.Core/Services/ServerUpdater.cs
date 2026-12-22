using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

public sealed record HostReleaseInfo(
    string Tag,
    string AssetName,
    string DownloadUrl,
    string? ExpectedSha256,
    long AssetSize,
    string HtmlUrl,
    bool IsNewer,
    string ReleaseNotes = "");

/// <summary>
/// Zero-NuGet self-updater for Scarlett Server Host targeting GitHub Releases (JAlquezar/ScarlettServer)
/// with Scarlett Hub fallback, streaming download progress, mandatory SHA-256 verification,
/// full-tree atomic swap with <c>.update-old</c> rollback, and <c>--wait-pid</c> process handoff.
/// </summary>
public static partial class ServerUpdater
{
    public const string RepoOwner = "JAlquezar";
    public const string RepoName = "ScarlettServer";
    public const string DefaultMasterHubUrl = "https://scarlett-hub.onrender.com";
    private const string ExeFileName = "ScarlettServer.exe";
    private const string BackupSuffix = ".update-old";

    private static readonly HttpClient ApiHttp = CreateApiClient();
    private static readonly HttpClient DownloadHttp = CreateDownloadClient();

    private static HttpClient CreateApiClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ScarlettServer/{CurrentVersion.ToString(3)}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    private static HttpClient CreateDownloadClient()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ScarlettServer/{CurrentVersion.ToString(3)}");
        return c;
    }

    public static Version CurrentVersion =>
        typeof(ServerUpdater).Assembly.GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentTag => $"v{CurrentVersion.ToString(3)}";

    public static string RepoUrl => $"https://github.com/{RepoOwner}/{RepoName}";

    public static string InstallDir =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    public static int CleanupOldFiles(string? directory = null)
    {
        string root = string.IsNullOrWhiteSpace(directory) ? InstallDir : directory;
        if (!Directory.Exists(root))
            return 0;

        int removed = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(root, $"*{BackupSuffix}", SearchOption.AllDirectories))
            {
                try
                {
                    File.Delete(file);
                    removed++;
                }
                catch { /* ignore locked temp */ }
            }
        }
        catch { /* ignore cleanup scan failure */ }
        return removed;
    }

    public static Task<HostReleaseInfo?> CheckLatestAsync(CancellationToken ct) =>
        CheckLatestAsync(DefaultMasterHubUrl, ct);

    public static async Task<HostReleaseInfo?> CheckLatestAsync(string? hubFallbackUrl, CancellationToken ct = default)
    {
        HostReleaseInfo? info = null;
        try
        {
            info = await FetchFromGitHubAsync(ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            // Fall through to Scarlett Hub mirror below.
        }
        catch (HttpRequestException) when (!string.IsNullOrWhiteSpace(hubFallbackUrl))
        {
            // Fall through to Scarlett Hub mirror below.
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested && !string.IsNullOrWhiteSpace(hubFallbackUrl))
        {
            // GitHub API timed out; try Hub fallback.
        }

        if (info is not null)
            return info;

        string? cleanHub = NormalizeHubUrl(string.IsNullOrWhiteSpace(hubFallbackUrl) ? DefaultMasterHubUrl : hubFallbackUrl);
        if (string.IsNullOrEmpty(cleanHub))
            return null;

        return await FetchFromHubAsync(cleanHub, ct);
    }

    private static async Task<HostReleaseInfo?> FetchFromGitHubAsync(CancellationToken ct)
    {
        using HttpResponseMessage res = await ApiHttp.GetAsync(
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);

        if (res.StatusCode == HttpStatusCode.NotFound)
            return null;
        res.EnsureSuccessStatusCode();

        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        JsonElement root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out JsonElement t) ? (t.GetString() ?? "") : "";
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        string htmlUrl = root.TryGetProperty("html_url", out JsonElement hu) ? (hu.GetString() ?? "") : $"{RepoUrl}/releases/tag/{tag}";
        string body = root.TryGetProperty("body", out JsonElement bd) ? (bd.GetString() ?? "") : "";

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        return await BuildReleaseInfoAsync(tag, htmlUrl, body, assets, isGitHubSchema: true, ct);
    }

    private static async Task<HostReleaseInfo?> FetchFromHubAsync(string cleanHub, CancellationToken ct)
    {
        using HttpResponseMessage res = await ApiHttp.GetAsync(
            $"{cleanHub}/api/v1/releases/latest?repo={Uri.EscapeDataString(RepoName)}", ct);
        if (!res.IsSuccessStatusCode)
            return null;

        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        JsonElement root = doc.RootElement;
        string tag = root.TryGetProperty("tag", out JsonElement t) ? (t.GetString() ?? "") : "";
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        string htmlUrl = root.TryGetProperty("htmlUrl", out JsonElement hu) ? (hu.GetString() ?? "") : $"{RepoUrl}/releases/tag/{tag}";
        string body = root.TryGetProperty("body", out JsonElement bd) ? (bd.GetString() ?? "") : "";

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        return await BuildReleaseInfoAsync(tag, htmlUrl, body, assets, isGitHubSchema: false, ct);
    }

    private static async Task<HostReleaseInfo?> BuildReleaseInfoAsync(
        string tag,
        string htmlUrl,
        string body,
        JsonElement assets,
        bool isGitHubSchema,
        CancellationToken ct)
    {
        string urlProp = isGitHubSchema ? "browser_download_url" : "url";
        string? sumsUrl = null;
        var zipCandidates = new List<(string Name, string Url, long Size, string? Digest)>();

        foreach (JsonElement a in assets.EnumerateArray())
        {
            string name = a.TryGetProperty("name", out JsonElement nm) ? (nm.GetString() ?? "") : "";
            string url = a.TryGetProperty(urlProp, out JsonElement u) ? (u.GetString() ?? "") : "";
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                continue;

            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                sumsUrl = url;
            }
            else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                long size = a.TryGetProperty("size", out JsonElement sz) && sz.TryGetInt64(out long s) ? s : 0;
                string? digest = null;
                if (a.TryGetProperty("digest", out JsonElement dg) && dg.GetString() is string ds
                    && ds.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                {
                    digest = ds["sha256:".Length..].Trim();
                }
                else if (a.TryGetProperty("sha256", out JsonElement sh) && sh.GetString() is string shStr)
                {
                    digest = shStr.Trim();
                }
                zipCandidates.Add((name, url, size, digest));
            }
        }

        if (zipCandidates.Count == 0)
            return null;

        var chosen = zipCandidates.FirstOrDefault(z => z.Name.Contains("win-x64", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name))
            chosen = zipCandidates.FirstOrDefault(z => z.Name.Contains("ScarlettServer", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(chosen.Name))
            chosen = zipCandidates[0];

        string? expectedSha = chosen.Digest is { Length: 64 } ? chosen.Digest : null;
        if (expectedSha is null && !string.IsNullOrWhiteSpace(sumsUrl))
            expectedSha = await FetchShaFromSumsAsync(sumsUrl, chosen.Name, ct);

        bool isNewer = IsNewerTag(CurrentTag, tag);
        return new HostReleaseInfo(tag, chosen.Name, chosen.Url, expectedSha, chosen.Size, htmlUrl, isNewer, body);
    }

    public static bool IsNewerTag(string currentTag, string remoteTag)
    {
        if (!TryParseTagVersion(remoteTag, out Version? remote))
            return false;
        if (!TryParseTagVersion(currentTag, out Version? current))
            return true;
        return remote > current;
    }

    private static bool TryParseTagVersion(string? tag, out Version? ver)
    {
        ver = null;
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        string clean = tag.Trim().TrimStart('v', 'V').Split('-')[0];
        if (!Version.TryParse(clean, out Version? parsed))
            return false;
        ver = new Version(parsed.Major, Math.Max(0, parsed.Minor), Math.Max(0, parsed.Build));
        return true;
    }

    public static async Task DownloadVerifyAndRestartAsync(HostReleaseInfo release, CancellationToken ct)
    {
        string updatedExe = await DownloadAndApplyAsync(release, log: null, progress: null, ct);
        LaunchUpdatedProcess(updatedExe, Environment.ProcessId);
    }

    public static async Task<string> DownloadAndApplyAsync(
        HostReleaseInfo release,
        IProgress<string>? log = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(release.ExpectedSha256))
            throw new InvalidDataException($"La release {release.Tag} no incluye checksum SHA-256 verificable.");

        string tempZip = Path.Combine(Path.GetTempPath(), $"scarlett-srv-upd-{Guid.NewGuid():N}.zip");
        try
        {
            string sizeLabel = release.AssetSize > 0 ? $" ({release.AssetSize / 1048576.0:F1} MB)" : "";
            log?.Report($"[updater] descargando {release.AssetName}{sizeLabel}...");
            await DownloadFileAsync(release.DownloadUrl, tempZip, release.AssetSize, progress, ct);
            await ApplyFromZipAsync(tempZip, release.ExpectedSha256, release.AssetSize, InstallDir, log, ct);
            return Path.Combine(InstallDir, ExeFileName);
        }
        finally
        {
            TryDeleteFile(tempZip);
        }
    }

    public static async Task ApplyFromZipAsync(
        string zipPath,
        string expectedSha256,
        long expectedSize,
        string installDir,
        IProgress<string>? log = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256))
            throw new InvalidDataException("Falta el hash SHA-256 esperado para verificar el paquete.");

        if (expectedSize > 0)
        {
            long actualSize = new FileInfo(zipPath).Length;
            if (actualSize != expectedSize)
                throw new InvalidDataException($"Tamaño inesperado del paquete ({actualSize} bytes frente a {expectedSize}).");
        }

        string actualSha = await ComputeSha256Async(zipPath, ct);
        if (!actualSha.Equals(expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("El archivo descargado no coincide con el SHA-256 oficial.");

        log?.Report("[updater] SHA-256 del servidor verificado.");

        string stageDir = Path.Combine(Path.GetTempPath(), $"scarlett-srv-stage-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stageDir);

        try
        {
            ExtractSafely(zipPath, stageDir);
            string payloadRoot = FindPayloadRoot(stageDir);
            log?.Report("[updater] aplicando archivos con respaldo (.update-old)...");
            SwapDirectoryWithRollback(payloadRoot, installDir, log);
            log?.Report("[updater] actualización aplicada correctamente.");
        }
        finally
        {
            TryDeleteDirectory(stageDir);
        }
    }

    public static void LaunchUpdatedProcess(string exePath, int currentPid, IEnumerable<string>? forwardArgs = null)
    {
        var info = new ProcessStartInfo(exePath)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? InstallDir,
        };

        if (forwardArgs is not null)
        {
            string[] raw = forwardArgs.ToArray();
            for (int i = 0; i < raw.Length; i++)
            {
                string a = raw[i];
                if (a.Equals("--wait-pid", StringComparison.OrdinalIgnoreCase))
                {
                    i++;
                    continue;
                }
                if (a.Equals("--auto-update", StringComparison.OrdinalIgnoreCase)
                    || a.Equals("--check-update", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                info.ArgumentList.Add(a);
            }
        }

        info.ArgumentList.Add("--wait-pid");
        info.ArgumentList.Add(currentPid.ToString());
        Process.Start(info);
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using FileStream stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? NormalizeHubUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        string s = raw.Trim().TrimEnd('/');
        if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            s = "https://" + s;
        }
        return Uri.TryCreate(s, UriKind.Absolute, out Uri? u) ? u.ToString().TrimEnd('/') : null;
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
