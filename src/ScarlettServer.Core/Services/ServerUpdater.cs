using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record HostReleaseInfo(
    string Tag,
    string AssetName,
    string DownloadUrl,
    string? ExpectedSha256,
    long AssetSize,
    string HtmlUrl,
    bool IsNewer);

/// <summary>
/// Zero-NuGet self-updater for Scarlett Server Host targeting GitHub Releases (JAlquezar/ScarlettServer),
/// with mandatory SHA-256 verification, .update-old rollback, and --wait-pid handoff.
/// </summary>
public static class ServerUpdater
{
    public const string RepoOwner = "JAlquezar";
    public const string RepoName = "ScarlettServer";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    static ServerUpdater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ScarlettServer/{CurrentVersion.ToString(3)}");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentTag => $"v{CurrentVersion.ToString(3)}";

    public static void CleanupOldFiles()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.update-old", SearchOption.AllDirectories))
            {
                try { File.Delete(file); } catch { /* ignore locked temp */ }
            }
        }
        catch { /* ignore cleanup scan failure */ }
    }

    public static async Task<HostReleaseInfo?> CheckLatestAsync(CancellationToken ct)
    {
        using HttpResponseMessage res = await Http.GetAsync(
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);

        if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        res.EnsureSuccessStatusCode();

        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        JsonElement root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        string htmlUrl = root.TryGetProperty("html_url", out JsonElement hu) ? (hu.GetString() ?? "") : "";

        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        string? sumsUrl = null;
        JsonElement? zipAsset = null;
        foreach (JsonElement a in assets.EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                sumsUrl = a.GetProperty("browser_download_url").GetString();
            else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && zipAsset is null)
                zipAsset = a;
        }

        if (zipAsset is null)
            return null;

        JsonElement chosen = zipAsset.Value;
        string assetName = chosen.GetProperty("name").GetString() ?? "ScarlettServer.zip";
        string downloadUrl = chosen.GetProperty("browser_download_url").GetString() ?? "";
        long size = chosen.TryGetProperty("size", out JsonElement sz) ? sz.GetInt64() : 0;
        string? expectedSha = null;

        if (chosen.TryGetProperty("digest", out JsonElement dg) && dg.GetString() is string ds
            && ds.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            expectedSha = ds["sha256:".Length..].Trim();
        }
        else if (!string.IsNullOrWhiteSpace(sumsUrl))
        {
            expectedSha = await FetchShaFromSumsAsync(sumsUrl, assetName, ct);
        }

        bool isNewer = Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out Version? remoteVer)
            && remoteVer > new Version(CurrentVersion.Major, CurrentVersion.Minor, CurrentVersion.Build);

        return new HostReleaseInfo(tag, assetName, downloadUrl, expectedSha, size, htmlUrl, isNewer);
    }

    public static async Task DownloadVerifyAndRestartAsync(HostReleaseInfo release, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(release.ExpectedSha256))
            throw new InvalidDataException("Release lacks SHA-256 verification digest.");

        string tmpDir = Path.Combine(Path.GetTempPath(), $"scarlett-srv-upd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        string zipPath = Path.Combine(tmpDir, release.AssetName);
        string extractDir = Path.Combine(tmpDir, "extract");

        using (HttpResponseMessage res = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            await using FileStream fs = File.Create(zipPath);
            await res.Content.CopyToAsync(fs, ct);
        }

        await using (FileStream check = File.OpenRead(zipPath))
        {
            string actual = Convert.ToHexString(await SHA256.HashDataAsync(check, ct)).ToLowerInvariant();
            if (!actual.Equals(release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded host package failed SHA-256 verification.");
        }

        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
        string currentExe = Process.GetCurrentProcess().MainModule?.FileName
            ?? Path.Combine(AppContext.BaseDirectory, "ScarlettServer.exe");
        string appDir = Path.GetDirectoryName(currentExe)!;
        string backupExe = currentExe + ".update-old";
        string? newExe = Directory.EnumerateFiles(extractDir, "ScarlettServer.exe", SearchOption.AllDirectories).FirstOrDefault();
        if (newExe is null)
            throw new FileNotFoundException("Updated ScarlettServer.exe not found inside package.");

        if (File.Exists(backupExe)) File.Delete(backupExe);
        File.Move(currentExe, backupExe);
        try
        {
            File.Copy(newExe, currentExe, overwrite: true);
        }
        catch
        {
            if (!File.Exists(currentExe) && File.Exists(backupExe)) File.Move(backupExe, currentExe);
            throw;
        }

        Process.Start(new ProcessStartInfo(currentExe, $"--wait-pid {Environment.ProcessId}") { UseShellExecute = false });
    }

    private static async Task<string?> FetchShaFromSumsAsync(string url, string assetName, CancellationToken ct)
    {
        try
        {
            string txt = await Http.GetStringAsync(url, ct);
            foreach (string line in txt.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[^1].EndsWith(assetName, StringComparison.OrdinalIgnoreCase))
                    return parts[0].Trim();
            }
        }
        catch { /* optional sidecar unavailable */ }
        return null;
    }
}
