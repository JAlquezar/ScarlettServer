using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services;

internal sealed record ServerFileEntry(string Name, bool Folder, long Size, DateTimeOffset Modified);
internal sealed record ServerFileText(string Text, string Version, bool Binary, long Size);

/// <summary>Why something was not done with a file, with the code of the answer.</summary>
internal sealed class FileRefusedException(int code, string message) : IOException(message)
{
    public int Code => code;
}

/// <summary>
/// The files of a server that can be changed from outside: its resources and server.cfg, and its logs only to read. Nothing of this follows a link,
/// and no path goes out of those places. The settings are not here: they have their own routes, which check them.
/// </summary>
internal sealed class ServerFiles(string home)
{
    public const string Resources = "resources", Config = "server.cfg", Logs = "logs";
    public const long MostTextBytes = 2 << 20, MostUnpackedBytes = 2L << 30;
    public const int MostFiles = 20_000;
    private static readonly string[] Reserved = ["con", "prn", "aux", "nul", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"com{n}", $"lpt{n}" })];

    private readonly string _home = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home));

    /// <summary>The whole path of something, or an exception that says why not. Empty is the first page, that only has the three places.</summary>
    public string Place(string path, bool write)
    {
        string[] parts = Parts(path);
        if (parts.Length == 0) throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
        bool known = parts[0] == Resources || (parts[0] == Config && parts.Length == 1) || (parts[0] == Logs && !write);
        if (!known) throw new FileRefusedException(403, I18n.T("str.files.not_here"));
        string full = Path.Combine([_home, .. parts]);
        for (string at = full; at.Length > _home.Length; at = Path.GetDirectoryName(at)!)
            if ((File.Exists(at) || Directory.Exists(at)) && File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint)) throw new FileRefusedException(403, I18n.T("str.files.link"));
        return full;
    }

    /// <summary>The same names work in Windows: one day the owner takes this server to their own computer.</summary>
    private static string[] Parts(string path)
    {
        if (path.Length > 1000) throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
        string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
            if (part is "." or ".." || part.Length > 200 || part[^1] is '.' or ' ' || part[0] == ' ' || part.Any(l => char.IsControl(l) || "<>:\"|?*".Contains(l)) || Reserved.Contains(part.Split('.')[0].ToLowerInvariant()))
                throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
        return parts;
    }

    public IReadOnlyList<ServerFileEntry> List(string path)
    {
        if (Parts(path).Length == 0)
            return [.. new[] { Resources, Logs, Config }.Where(n => Path.Exists(Path.Combine(_home, n)) || n == Config).Select(n => Entry(n == Config ? new FileInfo(Path.Combine(_home, n)) : new DirectoryInfo(Path.Combine(_home, n))))];
        var folder = new DirectoryInfo(Place(path, write: false));
        if (!folder.Exists) throw Gone();
        return [.. folder.EnumerateFileSystemInfos().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).Select(Entry).OrderByDescending(e => e.Folder).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Take(5000)];

        static ServerFileEntry Entry(FileSystemInfo f) => new(f.Name, f is DirectoryInfo, f is FileInfo { Exists: true } file ? file.Length : 0, f.Exists ? new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero) : default);
    }

    public ServerFileText Read(string path)
    {
        string full = Place(path, write: false);
        if (!File.Exists(full)) return path == Config ? new ServerFileText("", "", false, 0) : throw Gone();
        long size = new FileInfo(full).Length;
        if (size > MostTextBytes) return new ServerFileText("", "", true, size);
        using var from = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] bytes = new byte[size];
        bytes = bytes[..from.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false)];
        if (bytes.AsSpan().Contains((byte)0)) return new ServerFileText("", VersionOf(bytes), true, size);
        int mark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, mark, bytes.Length - mark); }
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(bytes); }  // many old scripts are like this, and as the other they would lose their accents
        return new ServerFileText(text, VersionOf(bytes), false, size);
    }

    /// <param name="version">The one that was read. If somebody else has changed it since then, nothing is written. Null writes anyway.</param>
    public string Write(string path, string text, string? version)
    {
        string full = Place(path, write: true);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > MostTextBytes) throw new FileRefusedException(413, I18n.T("str.api.too_big"));
        if (Directory.Exists(full)) throw new FileRefusedException(409, I18n.T("str.files.exists"));
        if (version is not null && (File.Exists(full) ? VersionOf(File.ReadAllBytes(full)) : "") != version) throw new FileRefusedException(409, I18n.T("str.files.changed"));
        Put(full, to => File.WriteAllBytes(to, bytes));
        return VersionOf(bytes);
    }

    private static void Put(string full, Action<string> make)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string making = full + ".tmp";
        try
        {
            make(making);
            File.Move(making, full, overwrite: true);
        }
        finally { File.Delete(making); }
    }

    public void MakeFolder(string path)
    {
        string full = Changeable(path);
        if (Path.Exists(full)) throw new FileRefusedException(409, I18n.T("str.files.exists"));
        Directory.CreateDirectory(full);
    }

    public void Rename(string path, string to)
    {
        string from = Changeable(path), next = Changeable(to);
        if (!Path.Exists(from)) throw Gone();
        bool onlyLetters = from.Equals(next, StringComparison.OrdinalIgnoreCase);
        if (Path.Exists(next) && !onlyLetters) throw new FileRefusedException(409, I18n.T("str.files.exists"));
        if (next.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
        Directory.CreateDirectory(Path.GetDirectoryName(next)!);
        if (File.Exists(from)) File.Move(from, next);
        else Directory.Move(from, next);
    }

    public void Delete(string path)
    {
        string full = Changeable(path);
        if (File.Exists(full)) File.Delete(full);
        else if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
        else throw Gone();
    }

    /// <summary>Not "resources" itself, and not server.cfg either, which is only written.</summary>
    private string Changeable(string path) => Parts(path) is { Length: > 1 } ? Place(path, write: true) : throw new FileRefusedException(403, I18n.T("str.files.not_here"));

    public void Receive(string path, string uploaded, bool replace)
    {
        string full = Changeable(path);
        if (Directory.Exists(full) || (File.Exists(full) && !replace)) throw new FileRefusedException(409, I18n.T("str.files.exists"));
        Put(full, to => File.Move(uploaded, to, overwrite: true));
    }

    /// <summary>
    /// A ZIP inside a folder. First it is all taken out apart, counting what really comes out: one of a few kilobytes can be a thousand times bigger. One with
    /// a resource directly inside makes a folder with its own name.
    /// </summary>
    /// <returns>The folders or files that it put there.</returns>
    public IReadOnlyList<string> Unpack(string zip, string folder, string name, bool replace, string apart)
    {
        string into = Place(folder, write: true);
        if (File.Exists(into)) throw new FileRefusedException(409, I18n.T("str.files.exists"));
        try
        {
            using (ZipArchive archive = Open(zip))
            {
                if (archive.Entries.Count > MostFiles) throw new FileRefusedException(413, I18n.T("str.api.too_big"));
                long left = MostUnpackedBytes;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string[] parts = Parts(entry.FullName);
                    if (entry.Name.Length == 0 || parts.Length == 0 || parts[0] == "__MACOSX" || parts.Contains(".git")) continue;
                    string to = Path.Combine([apart, .. parts]);
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    using Stream from = entry.Open();
                    using var file = new FileStream(to, FileMode.CreateNew);
                    left = Pour(from, file, left);
                }
            }
            if (!Directory.Exists(apart)) throw new FileRefusedException(400, I18n.T("str.files.bad_zip"));
            bool isResource = new[] { "fxmanifest.lua", "__resource.lua", "manifest.json", "resource.json" }.Any(m => File.Exists(Path.Combine(apart, m)));
            if (isResource && Parts(folder).Length == 1)
            {
                string own = Parts(Path.GetFileNameWithoutExtension(name)) is [var one] ? one : throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
                into = Path.Combine(into, own);
                if (Directory.Exists(into) && !replace) throw new FileRefusedException(409, I18n.F("str.files.exists_fmt", own));
                Merge(apart, into);
                return [own];
            }
            string[] tops = [.. Directory.EnumerateFileSystemEntries(apart).Select(f => Path.GetFileName(f)!)];
            if (!replace && tops.FirstOrDefault(t => Path.Exists(Path.Combine(into, t))) is { } there) throw new FileRefusedException(409, I18n.F("str.files.exists_fmt", there));
            Merge(apart, into);
            return tops;
        }
        finally { if (Directory.Exists(apart)) Directory.Delete(apart, recursive: true); }
    }

    private static ZipArchive Open(string zip)
    {
        try { return ZipFile.OpenRead(zip); }
        catch (InvalidDataException) { throw new FileRefusedException(400, I18n.T("str.files.bad_zip")); }
    }

    internal static long Pour(Stream from, Stream to, long left)
    {
        byte[] piece = new byte[64 << 10];
        try
        {
            for (int read; (read = from.Read(piece)) > 0;)
            {
                if ((left -= read) < 0) throw new FileRefusedException(413, I18n.T("str.api.too_big"));
                to.Write(piece, 0, read);
            }
        }
        catch (InvalidDataException) { throw new FileRefusedException(400, I18n.T("str.files.bad_zip")); }
        return left;
    }

    private static void Merge(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string next = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(next)!);
            File.Move(file, next, overwrite: true);
        }
    }

    /// <summary>A folder as a ZIP, to take it away.</summary>
    public void Pack(string path, string zip)
    {
        string full = Place(path, write: false);
        if (!Directory.Exists(full)) throw Gone();
        using var archive = new ZipArchive(File.Create(zip), ZipArchiveMode.Create);
        foreach (string file in Directory.EnumerateFiles(full, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using Stream to = archive.CreateEntry(Path.GetRelativePath(full, file).Replace('\\', '/'), CompressionLevel.Fastest).Open();
            from.CopyTo(to);
        }
    }

    private static string VersionOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes), 0, 12);
    private static FileRefusedException Gone() => new(404, I18n.T("str.api.not_there"));
}
