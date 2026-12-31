using System.IO;
using System.IO.Compression;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Bazaar;

/// <summary>Opens a package only if it is what it says: one folder with the name of the resource, with its manifest, and no programs.</summary>
public static class BazaarPackage
{
    private const int MostFiles = 4000;
    private const long MostBytes = 256L * 1024 * 1024;
    private const int LinkType = 0xA000, TypeBits = 0xF000;

    private static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".asi", ".com", ".scr", ".msi", ".bat", ".cmd", ".ps1", ".vbs", ".lnk" };
    private static readonly HashSet<string> Devices = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    /// <summary>Leaves the files of the resource in <paramref name="folder"/>, whose name has to be the one of the resource.</summary>
    /// <param name="several">It is a set: a folder with many resources inside, and no manifest of its own.</param>
    public static void Extract(string zip, string id, string folder, bool several = false)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zip);
            if (archive.Entries.Count > MostFiles) throw new InvalidDataException($"more than {MostFiles} files");
            Directory.CreateDirectory(folder);
            long total = 0;
            foreach (ZipArchiveEntry e in archive.Entries)
            {
                if (Problem(e, id) is { } problem) throw new InvalidDataException($"{e.FullName}: {problem}");
                string inside = e.FullName[(id.Length + 1)..];
                string to = Path.Combine(folder, inside.Replace('/', Path.DirectorySeparatorChar));
                if (e.FullName.EndsWith('/')) { Directory.CreateDirectory(to); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using Stream from = e.Open();
                using var file = new FileStream(to, FileMode.CreateNew);  // the same name twice, also with other capitals, is an error
                byte[] part = new byte[81920];
                for (int n; (n = from.Read(part)) > 0;)
                {
                    if ((total += n) > MostBytes) throw new InvalidDataException("too big when it opens");  // counted here: the sizes that a zip declares may lie
                    file.Write(part, 0, n);
                }
            }
            if (several) return;
            if (ManifestParser.LoadFromFolder(folder) is not { } manifest) throw new InvalidDataException("it has no manifest");
            if (!manifest.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"its manifest says '{manifest.Id}'");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            throw new BazaarRefusedException(BazaarRefusal.BadPackage, id, ex.Message, ex);
        }
    }

    private static string? Problem(ZipArchiveEntry e, string id)
    {
        if (!e.FullName.StartsWith(id + "/", StringComparison.Ordinal)) return "outside its folder";
        if (((e.ExternalAttributes >> 16) & TypeBits) == LinkType) return "it is a link";
        string[] parts = e.FullName.TrimEnd('/').Split('/');
        foreach (string part in parts)
        {
            if (part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.IndexOfAny(['\\', ':']) >= 0)
                return "a name that is not valid";
            if (Devices.Contains(part.Split('.')[0])) return "a name that Windows keeps for itself";
        }
        return Programs.Contains(Path.GetExtension(parts[^1])) ? "it is a program" : null;
    }
}
