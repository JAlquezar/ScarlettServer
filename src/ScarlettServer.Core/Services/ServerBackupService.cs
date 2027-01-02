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

    /// <summary>The folders that did not go in, because of their size.</summary>
    public IReadOnlyList<string> TooBig { get; init; } = [];
}

internal sealed record ServerBackupMeta(DateTimeOffset CreatedUtc, string Note);

/// <summary>
/// Creates, rotates, lists, and safely restores dated <c>.zip</c> backups of server
/// <c>data/</c> (players, bans, roles, whitelist), <c>server-config.json</c>, <c>server.cfg</c>, <c>resources/</c> and <c>server-mods/</c>.
/// </summary>
public static class ServerBackupService
{
    private const string MetaEntryName = "_backup_meta.json", CfgFile = "server.cfg", ModsFolder = "server-mods";
    /// <summary>They go in the backup while they are not too big: one each hour of several gigabytes would fill the disk.</summary>
    private static readonly string[] Content = ["resources", ModsFolder];
    public const long MostContentBytes = 256L << 20;
    private const long MostRestoredBytes = 8L << 30;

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
        int retentionCount = 14,
        Func<string, string>? settings = null)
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
        var tooBig = new List<string>();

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

                if (File.Exists(cfgFile) && settings is not null)
                    using (var to = new StreamWriter(archive.CreateEntry("server-config.json", CompressionLevel.Fastest).Open(), new UTF8Encoding(false))) to.Write(settings(File.ReadAllText(cfgFile)));
                else if (File.Exists(cfgFile))
                    AddOpenFile(archive, cfgFile, "server-config.json");
                if (File.Exists(Path.Combine(baseDir, CfgFile))) AddOpenFile(archive, Path.Combine(baseDir, CfgFile), CfgFile);
                foreach (string folder in Content) if (!AddContent(archive, baseDir, folder)) tooBig.Add(folder);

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
        return new ServerBackupEntry(zipPath, fi.Name, fi.LastWriteTime, fi.Length, cleanNote) { Problems = problems, TooBig = tooBig };
    }

    private static bool AddContent(ZipArchive archive, string baseDir, string folder)
    {
        string from = Path.Combine(baseDir, folder);
        if (!Directory.Exists(from)) return true;
        List<FileInfo> files = [.. new DirectoryInfo(from).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Where(f => f.Extension != ".tmp")];
        if (files.Sum(f => f.Length) > MostContentBytes) return false;
        foreach (FileInfo file in files)
        {
            try { AddOpenFile(archive, file.FullName, Path.GetRelativePath(baseDir, file.FullName).Replace('\\', '/')); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { /* somebody deleted it meanwhile */ }
        }
        return true;
    }

    /// <summary>Whether a ZIP that somebody brings is one of these.</summary>
    public static bool IsBackup(string zipPath)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            return archive.Entries.Any(e => PlaceOf(e.FullName, mods: true) is not null);
        }
        catch (InvalidDataException) { return false; }
    }

    /// <summary>Where something of a backup goes, or null for what is not of a server.</summary>
    private static string? PlaceOf(string name, bool mods)
    {
        string norm = name.Replace('\\', '/').TrimStart('/');
        bool Is(string folder) => norm.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);
        return norm.EndsWith('/') ? null : norm.Equals("server-config.json", StringComparison.OrdinalIgnoreCase) || norm.Equals(CfgFile, StringComparison.OrdinalIgnoreCase) || Is("data") || Is("resources") || (mods && Is(ModsFolder)) ? norm : null;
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
    /// <param name="mods">Whether the mods that the players download also come back.</param>
    public static IReadOnlyList<string> RestoreBackup(string zipPath, string baseDir, string? configPath, bool mods = true, Func<string, string>? settings = null)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("Backup no encontrado.", zipPath);

        string dataDir = Path.Combine(baseDir, "data");
        if (Directory.Exists(dataDir) && Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories).Any())
            CreateBackup(baseDir, configPath, "Auto-backup pre-restore", retentionCount: 0, settings);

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
            long left = MostRestoredBytes;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (PlaceOf(entry.FullName, mods) is not { } norm) continue;
                    bool config = norm.Equals("server-config.json", StringComparison.OrdinalIgnoreCase);
                    string dest = config ? targetConfig : Path.GetFullPath(Path.Combine(fullBase, norm)), from = Path.GetFullPath(Path.Combine(apart, norm));
                    if (!config && !dest.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase) || !from.StartsWith(apart + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(I18n.F("str.err.zip_outside_fmt", entry.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                    using (Stream zipped = entry.Open())
                    using (var file = new FileStream(from, FileMode.CreateNew)) left = ServerFiles.Pour(zipped, file, left);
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
