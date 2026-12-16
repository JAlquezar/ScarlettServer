using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services;

public sealed record ServerBackupEntry(
    string FilePath,
    string FileName,
    DateTime CreatedLocal,
    long SizeBytes,
    string Note);

internal sealed record ServerBackupMeta(DateTimeOffset CreatedUtc, string Note);

/// <summary>
/// Creates, rotates, lists, and safely restores dated <c>.zip</c> backups of server
/// <c>data/</c> (players, bans, roles, whitelist) and <c>server-config.json</c>.
/// </summary>
public static class ServerBackupService
{
    private const string MetaEntryName = "_backup_meta.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string BackupsDir(string baseDir) => Path.Combine(baseDir, "backups");

    public static ServerBackupEntry CreateBackup(
        string baseDir,
        string? configPath,
        string? note = null,
        int retentionCount = 14)
    {
        string backupsDir = BackupsDir(baseDir);
        Directory.CreateDirectory(backupsDir);

        string dataDir = Path.Combine(baseDir, "data");
        string cfgFile = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(baseDir, "server-config.json")
            : configPath;

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string fileName = $"server_backup_{stamp}.zip";
        string zipPath = Path.Combine(backupsDir, fileName);
        int idx = 1;
        while (File.Exists(zipPath))
        {
            fileName = $"server_backup_{stamp}_{idx++}.zip";
            zipPath = Path.Combine(backupsDir, fileName);
        }

        string cleanNote = (note ?? string.Empty).Trim();
        string tmp = zipPath + ".tmp";
        string? tempDb = null;

        try
        {
            using (FileStream fs = File.Create(tmp))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                if (Directory.Exists(dataDir))
                {
                    foreach (string file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
                    {
                        string rel = Path.GetRelativePath(dataDir, file).Replace('\\', '/');
                        if (rel.Equals("scarlett.db-wal", StringComparison.OrdinalIgnoreCase) ||
                            rel.Equals("scarlett.db-shm", StringComparison.OrdinalIgnoreCase) ||
                            rel.EndsWith("/scarlett.db-wal", StringComparison.OrdinalIgnoreCase) ||
                            rel.EndsWith("/scarlett.db-shm", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (rel.Equals("scarlett.db", StringComparison.OrdinalIgnoreCase))
                        {
                            tempDb = Path.Combine(Path.GetTempPath(), $"scarlett_backup_{Guid.NewGuid():N}.db");
                            if (!SqliteNative.BackupDatabase(file, tempDb, out string backupError))
                                throw new IOException($"SQLite online backup failed: {backupError}");
                            archive.CreateEntryFromFile(tempDb, $"data/{rel}", CompressionLevel.Fastest);
                            continue;
                        }
                        archive.CreateEntryFromFile(file, $"data/{rel}", CompressionLevel.Fastest);
                    }
                }

                if (File.Exists(cfgFile))
                    archive.CreateEntryFromFile(cfgFile, "server-config.json", CompressionLevel.Fastest);

                ZipArchiveEntry metaEntry = archive.CreateEntry(MetaEntryName, CompressionLevel.Fastest);
                using var writer = new StreamWriter(metaEntry.Open(), new UTF8Encoding(false));
                writer.Write(JsonSerializer.Serialize(new ServerBackupMeta(DateTimeOffset.UtcNow, cleanNote), JsonOptions));
            }

            File.Move(tmp, zipPath, overwrite: true);
            if (tempDb is not null && File.Exists(tempDb)) File.Delete(tempDb);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* cleanup */ }
            try { if (tempDb is not null && File.Exists(tempDb)) File.Delete(tempDb); } catch { /* cleanup */ }
            throw;
        }

        EnforceRetention(backupsDir, retentionCount);
        var fi = new FileInfo(zipPath);
        return new ServerBackupEntry(zipPath, fi.Name, fi.LastWriteTime, fi.Length, cleanNote);
    }

    public static IReadOnlyList<ServerBackupEntry> ListBackups(string baseDir)
    {
        string dir = BackupsDir(baseDir);
        if (!Directory.Exists(dir))
            return Array.Empty<ServerBackupEntry>();

        var result = new List<ServerBackupEntry>();
        foreach (string path in Directory.EnumerateFiles(dir, "*.zip", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var fi = new FileInfo(path);
                result.Add(new ServerBackupEntry(path, fi.Name, fi.LastWriteTime, fi.Length, ReadNote(path)));
            }
            catch
            {
                // Skip unreadable backup.
            }
        }

        return result.OrderByDescending(b => b.CreatedLocal).ToList();
    }

    public static void RestoreBackup(string zipPath, string baseDir, string? configPath)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("Backup no encontrado.", zipPath);

        string dataDir = Path.Combine(baseDir, "data");
        if (Directory.Exists(dataDir) && Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories).Any())
            CreateBackup(baseDir, configPath, "Auto-backup pre-restore", retentionCount: 0);

        string fullBase = Path.GetFullPath(baseDir);
        string basePrefix = fullBase.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string targetConfig = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(fullBase, "server-config.json")
            : Path.GetFullPath(configPath);

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
            if (norm.Equals(MetaEntryName, StringComparison.OrdinalIgnoreCase))
                continue;

            string dest;
            if (norm.Equals("server-config.json", StringComparison.OrdinalIgnoreCase))
            {
                dest = targetConfig;
            }
            else if (norm.StartsWith("data/", StringComparison.OrdinalIgnoreCase))
            {
                dest = Path.GetFullPath(Path.Combine(fullBase, norm));
                if (!dest.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Entrada insegura bloqueada: {entry.FullName}");
            }
            else
            {
                continue;
            }

            string? dir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }

    public static void DeleteBackup(string zipPath)
    {
        if (File.Exists(zipPath))
            File.Delete(zipPath);
    }

    private static void EnforceRetention(string backupsDir, int retentionCount)
    {
        if (retentionCount <= 0)
            return;

        List<FileInfo> old = new DirectoryInfo(backupsDir)
            .GetFiles("*.zip")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Skip(retentionCount)
            .ToList();

        foreach (FileInfo f in old)
        {
            try { f.Delete(); } catch { /* ignore */ }
        }
    }

    private static string ReadNote(string zipPath)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = archive.GetEntry(MetaEntryName);
        if (entry is null) return string.Empty;
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        ServerBackupMeta? meta = JsonSerializer.Deserialize<ServerBackupMeta>(reader.ReadToEnd(), JsonOptions);
        return meta?.Note ?? string.Empty;
    }
}
