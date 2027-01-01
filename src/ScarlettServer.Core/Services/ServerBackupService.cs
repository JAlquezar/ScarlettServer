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
    string Note)
{
    /// <summary>What is in it but did not pass its check, because it is damaged in the server too.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];
}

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
        string tmp = zipPath + ".tmp", database = zipPath + ".db.tmp";
        var problems = new List<string>();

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
                        if (rel.EndsWith(".tmp", StringComparison.Ordinal) || SqliteCopy.OwnerOf(file) is not null) continue;
                        if (!SqliteCopy.IsDatabase(file)) { AddOpenFile(archive, file, $"data/{rel}"); continue; }
                        SqliteCopy.Delete(database);
                        if (SqliteCopy.Make(file, database) is not { } wrong) { AddOpenFile(archive, database, $"data/{rel}"); continue; }
                        // As it is: somebody may still get something out of it.
                        problems.Add($"{rel}: {wrong}");
                        AddOpenFile(archive, file, $"data/{rel}");
                        if (File.Exists(file + "-wal")) AddOpenFile(archive, file + "-wal", $"data/{rel}-wal");
                    }
                }

                if (File.Exists(cfgFile))
                    AddOpenFile(archive, cfgFile, "server-config.json");

                ZipArchiveEntry metaEntry = archive.CreateEntry(MetaEntryName, CompressionLevel.Fastest);
                using var writer = new StreamWriter(metaEntry.Open(), new UTF8Encoding(false));
                writer.Write(JsonSerializer.Serialize(new ServerBackupMeta(DateTimeOffset.UtcNow, cleanNote), JsonOptions));
            }

            File.Move(tmp, zipPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* cleanup */ }
            throw;
        }
        finally { SqliteCopy.Delete(database); }

        // One with something damaged does not take the place of the good ones of before.
        if (problems.Count == 0) EnforceRetention(backupsDir, retentionCount);
        var fi = new FileInfo(zipPath);
        return new ServerBackupEntry(zipPath, fi.Name, fi.LastWriteTime, fi.Length, cleanNote) { Problems = problems };
    }

    /// <summary>Also what the server has open for writing: the database is open from the start, and one refusal lost the whole backup.</summary>
    private static void AddOpenFile(ZipArchive archive, string file, string name)
    {
        using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Fastest);
        entry.LastWriteTime = File.GetLastWriteTime(file);
        using Stream target = entry.Open();
        source.CopyTo(target);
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

    /// <summary>
    /// It is all taken out before anything changes, and a database that does not pass its check stays as the server has it: what it
    /// gives back is which ones, and why.
    /// </summary>
    public static IReadOnlyList<string> RestoreBackup(string zipPath, string baseDir, string? configPath)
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

        string apart = Path.Combine(BackupsDir(fullBase), $".restore-{Guid.NewGuid():N}");
        var problems = new List<string>();
        try
        {
            var files = new List<(string From, string To)>();
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string norm = entry.FullName.Replace('\\', '/').TrimStart('/');
                    bool config = norm.Equals("server-config.json", StringComparison.OrdinalIgnoreCase);
                    if (string.IsNullOrEmpty(entry.Name) || (!config && !norm.StartsWith("data/", StringComparison.OrdinalIgnoreCase))) continue;
                    string dest = config ? targetConfig : Path.GetFullPath(Path.Combine(fullBase, norm)), from = Path.GetFullPath(Path.Combine(apart, norm));
                    if (!config && !dest.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) || !from.StartsWith(apart + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(I18n.F("str.err.zip_outside_fmt", entry.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                    entry.ExtractToFile(from);
                    files.Add((from, dest));
                }

            foreach ((string from, string to) in files)
            {
                if (SqliteCopy.OwnerOf(from) is not null) continue;  // a backup of before brings it, and it goes in with its database
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (SqliteCopy.IsDatabase(from))
                {
                    string whole = from + ".whole";
                    if ((SqliteCopy.Make(from, whole) ?? SqliteCopy.Replace(whole, to)) is { } wrong) problems.Add($"{Path.GetFileName(to)}: {wrong}");
                    continue;
                }
                File.Copy(from, to + ".tmp", overwrite: true);
                File.Move(to + ".tmp", to, overwrite: true);
            }
        }
        finally
        {
            try { if (Directory.Exists(apart)) Directory.Delete(apart, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add($"{apart}: {ex.Message}"); }
        }
        return problems;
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
