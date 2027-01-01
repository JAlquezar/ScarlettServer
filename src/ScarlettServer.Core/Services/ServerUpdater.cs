using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace ScarlettServer.Services;

public sealed record HostReleaseInfo(
    string Tag,
    string AssetName,
    string DownloadUrl,
    string? ExpectedSha256,
    long AssetSize,
    string HtmlUrl,
    bool IsNewer,
    string ReleaseNotes = "",
    bool FromHub = false);

/// <summary>
/// Zero-NuGet self-updater for Scarlett Server Host targeting GitHub Releases (JAlquezar/ScarlettServer)
/// with Scarlett Hub fallback, streaming download progress, mandatory SHA-256 verification,
/// full-tree atomic swap with <c>.update-old</c> rollback, and <c>--wait-pid</c> process handoff.
/// </summary>
public static partial class ServerUpdater
{
    public const string RepoOwner = "JAlquezar";
    public const string RepoName = "ScarlettServer";
    public const string DefaultMasterHubUrl = MasterBackendClient.DefaultMasterBackendUrl;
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

    public static async Task<string> DownloadAndApplyAsync(
        HostReleaseInfo release,
        IProgress<string>? log = null,
        IProgress<double>? progress = null,
        CancellationToken ct = default,
        IReadOnlyList<byte[]>? keys = null,
        HttpClient? http = null,
        string? installDir = null)
    {
        http ??= DownloadHttp;
        installDir ??= InstallDir;
        if (string.IsNullOrWhiteSpace(release.ExpectedSha256))
            throw new InvalidDataException($"La release {release.Tag} no incluye checksum SHA-256 verificable.");

        string tempZip = Path.Combine(Path.GetTempPath(), $"scarlett-srv-upd-{Guid.NewGuid():N}.zip");
        try
        {
            SignedFile? signed = await RequireSignatureAsync(release, http, keys ?? ReleaseSignature.TrustedKeys, ct);
            string sizeLabel = release.AssetSize > 0 ? $" ({release.AssetSize / 1048576.0:F1} MB)" : "";
            log?.Report($"[updater] descargando {release.AssetName}{sizeLabel}...");
            await DownloadFileAsync(http, release.DownloadUrl, tempZip, release.AssetSize, progress, ct);
            await ApplyFromZipAsync(tempZip, signed?.Sha256 ?? release.ExpectedSha256, signed?.Size ?? release.AssetSize, installDir, log, ct);
            return Path.Combine(installDir, ExeFileName);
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

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
