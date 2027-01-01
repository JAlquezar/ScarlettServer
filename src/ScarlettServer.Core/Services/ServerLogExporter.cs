using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

public sealed record ServerLogExportResult(bool Ok, string ZipPath, int FileCount, string Message);

/// <summary>
/// Exports a 1-click timestamped ZIP containing recent server logs, live console output,
/// and redacted configuration/manifest for troubleshooting without exposing secrets or private keys.
/// </summary>
public static class ServerLogExporter
{
    private const int MaxTailBytes = 6 * 1024 * 1024;
    private const int MaxAuditBytes = 256 * 1024;
    private const int MaxWorldFiles = 3;

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly Regex BearerRegex = new(
        @"(?i)(Bearer\s+)[A-Za-z0-9\-_\.=]{8,}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static ServerLogExportResult ExportServerLogsZip(
        string baseDir,
        ServerConfig config,
        string? liveConsoleText = null,
        string? outputDir = null)
    {
        try
        {
            string resolvedBase = Path.GetFullPath(string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir);
            string targetDir = ResolveOutputDirectory(outputDir, resolvedBase);
            Directory.CreateDirectory(targetDir);

            string fileName = $"scarlett-server-logs-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip";
            string zipPath = Path.Combine(targetDir, fileName);
            if (File.Exists(zipPath))
                File.Delete(zipPath);

            int count = 0;
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

            string scriptDllPath = Path.Combine(resolvedBase, "scarlett_script.dll");
            var manifest = new
            {
                exportedUtc = DateTimeOffset.UtcNow,
                serverVersion = typeof(ServerLogExporter).Assembly.GetName().Version?.ToString(3) ?? "2.5.4",
                os = Environment.OSVersion.ToString(),
                is64Bit = Environment.Is64BitProcess,
                config.ServerId,
                config.ServerName,
                config.TransportMode,
                config.InfoPort,
                config.RelayPort,
                config.SharedAmbientSync,
                config.ScopeRadiusMeters,
                config.TrafficDensity,
                config.PedDensity,
                config.RandomCopsEnabled,
                config.UseGlobalBanlist,
                config.RequireHubVerifiedIdentity,
                scriptRuntime = InspectFile(scriptDllPath),
            };
            WriteTextEntry(zip, "manifest.json", JsonSerializer.Serialize(manifest, PrettyJson));
            count++;

            WriteTextEntry(zip, "server-config.redacted.json", BuildRedactedConfigJson(config));
            count++;

            string logsDir = Path.Combine(resolvedBase, "logs");
            if (Directory.Exists(logsDir))
            {
                DateTime cutoffUtc = DateTime.UtcNow.AddHours(-48);
                string todayName = $"server-{DateTime.Now:yyyy-MM-dd}.log";

                List<FileInfo> logFiles = Directory.EnumerateFiles(logsDir, "server-*.log", SearchOption.TopDirectoryOnly)
                    .Select(p => new FileInfo(p))
                    .Where(fi => fi.Name.Equals(todayName, StringComparison.OrdinalIgnoreCase) || fi.LastWriteTimeUtc >= cutoffUtc)
                    .OrderByDescending(fi => fi.LastWriteTimeUtc)
                    .Take(3)
                    .ToList();

                foreach (FileInfo fi in logFiles)
                    count += TryAddSharedText(zip, fi.FullName, $"logs/{fi.Name}", MaxTailBytes);

                foreach (FileInfo fi in new DirectoryInfo(logsDir).EnumerateFiles(WorldLogService.FilePattern)
                    .Where(fi => fi.LastWriteTimeUtc >= cutoffUtc).OrderByDescending(fi => fi.Name, StringComparer.Ordinal).Take(MaxWorldFiles))
                    count += TryAddWhole(zip, fi.FullName, $"logs/{fi.Name}");

                count += TryAddSharedText(zip, Path.Combine(logsDir, "audit.log"), "logs/audit.log", MaxAuditBytes);
            }

            if (!string.IsNullOrWhiteSpace(liveConsoleText))
            {
                WriteTextEntry(zip, "live-console.log", ScrubBearer(liveConsoleText));
                count++;
            }

            return new ServerLogExportResult(true, zipPath, count, "OK");
        }
        catch (Exception ex)
        {
            return new ServerLogExportResult(false, "", 0, ex.Message);
        }
    }

    private static string BuildRedactedConfigJson(ServerConfig src)
    {
        var redacted = new
        {
            src.ServerId,
            src.ServerName,
            src.Description,
            src.Region,
            src.Visibility,
            src.MaxPlayers,
            src.PublicHost,
            src.InfoPort,
            src.RelayPort,
            src.RoomCode,
            src.TransportMode,
            src.EnableMasterDirectory,
            src.MasterServerUrl,
            src.Language,
            src.EnforceRequiredMods,
            RequiredModsCount = src.RequiredMods.Count,
            src.EnableWhitelist,
            src.EnableQueue,
            src.RateLimitPerMinute,
            AdminApiKey = string.IsNullOrEmpty(src.AdminApiKey) ? "" : "[redacted]",
            PasswordSalt = string.IsNullOrEmpty(src.PasswordSalt) ? "" : "[redacted]",
            PasswordHash = string.IsNullOrEmpty(src.PasswordHash) ? "" : "[redacted]",
            src.Weather,
            src.GameHour,
            src.GameMinute,
            src.TimeScale,
            src.GameMode,
            src.FriendlyFire,
            src.ScopeRadiusMeters,
            src.TrafficDensity,
            src.PedDensity,
            src.RandomCopsEnabled,
            src.SharedAmbientSync,
            src.EntityAuthority,
            src.LiveMenus,
            src.Cipher,
            src.NetBatching,
            src.NetSaving,
            src.WorldLog,
            src.SyncHzFoot,
            src.SyncHzCars,
            src.SyncHzTraffic,
            src.TrafficLimit,
            src.KeepCarsMinutes,
            src.CarTheft,
            src.AllowOldLaunchers,
            src.ClientScripts,
            src.Nui,
            src.Dialects,
            src.BaseResources,
            src.Pvp,
            src.Database,
            src.FullSync,
            src.FullSyncWithout,
            src.AntiCheat,
            src.AntiCheatPenalties,
            src.VoiceEnabled,
            src.VoiceProximityMeters,
            src.RconEnabled,
            src.RconBindAddress,
            src.RconPort,
            RconPassword = string.IsNullOrEmpty(src.RconPassword) ? "" : "[redacted]",
            DiscordWebhookUrl = string.IsNullOrEmpty(src.DiscordWebhookUrl) ? "" : "[redacted]",
            src.UseGlobalBanlist,
            src.RequireHubVerifiedIdentity,
            src.EnableLanDiscovery,
            src.LanDiscoveryPort,
        };
        return JsonSerializer.Serialize(redacted, PrettyJson);
    }

    private static object InspectFile(string path)
    {
        if (!File.Exists(path))
            return new { exists = false, sizeBytes = 0L, sha256 = "" };
        try
        {
            using FileStream fs = File.OpenRead(path);
            string sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            return new { exists = true, sizeBytes = fs.Length, sha256 = sha };
        }
        catch
        {
            return new { exists = true, sizeBytes = 0L, sha256 = "" };
        }
    }

    private static int TryAddSharedText(ZipArchive zip, string sourcePath, string entryName, int maxBytes)
    {
        if (!File.Exists(sourcePath))
            return 0;
        try
        {
            string body = ReadTailTextShared(sourcePath, maxBytes);
            WriteTextEntry(zip, entryName, ScrubBearer(body));
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>The log of the world has its own limit of size, and nothing in it is a secret. Cut in half it is of no use.</summary>
    private static int TryAddWhole(ZipArchive zip, string sourcePath, string entryName)
    {
        try
        {
            using var from = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using Stream to = zip.CreateEntry(entryName, CompressionLevel.Optimal).Open();
            from.CopyTo(to);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static string ReadTailTextShared(string path, int maxBytes)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        bool truncated = false;
        if (fs.Length > maxBytes)
        {
            fs.Seek(fs.Length - maxBytes, SeekOrigin.Begin);
            truncated = true;
        }
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        if (truncated)
            reader.ReadLine();
        string body = reader.ReadToEnd();
        return truncated ? $"[truncated to last {maxBytes / 1024} KB]\n{body}" : body;
    }

    private static string ScrubBearer(string text)
        => string.IsNullOrEmpty(text) ? "" : BearerRegex.Replace(text, m => $"{m.Groups[1].Value}[redacted]");

    private static string ResolveOutputDirectory(string? outputDir, string baseDir)
    {
        if (!string.IsNullOrWhiteSpace(outputDir))
            return outputDir;

        string downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");
        if (Directory.Exists(downloads))
            return downloads;

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return !string.IsNullOrWhiteSpace(desktop) ? desktop : Path.Combine(baseDir, "logs");
    }

    private static void WriteTextEntry(ZipArchive zip, string entryName, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
