using System.IO;
using System.IO.Compression;
using System.Reflection;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Bazaar;

/// <summary>
/// The scripts of Scarlett, as they were when this server was made. They travel inside the program, so that updating the server is enough to
/// have the new ones of those that were installed. The others are only offered in the bazaar, except the phone, that is in BaseResources.
/// </summary>
public static class OfficialResources
{
    public const string Prefix = "official/";

    private static readonly Dictionary<string, List<(string Resource, string Path)>> Files = Assembly.GetExecutingAssembly().GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => (n, n[Prefix.Length..].Replace('\\', '/')))
        .GroupBy(f => f.Item2.Split('/')[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<string> Names => Files.Keys;

    /// <summary>The version that this server brings, or null if it is not one of them.</summary>
    public static string? VersionOf(string id)
    {
        if (!Files.TryGetValue(id, out var files)) return null;
        using var manifest = new StreamReader(Open(files.First(f => f.Path.EndsWith("/fxmanifest.lua", StringComparison.Ordinal)).Resource));
        return ManifestParser.ParseFxManifest(manifest.ReadToEnd(), id).Version;
    }

    /// <summary>True when the one of this server is newer than <paramref name="installed"/>. What cannot be compared is left as it is.</summary>
    public static bool IsNewer(string? version, string installed) =>
        Version.TryParse(version, out Version? mine) && Version.TryParse(installed, out Version? theirs) && mine > theirs;

    /// <summary>Makes the same package that the bazaar would send.</summary>
    public static BazaarItem Pack(string id, string zip)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        using ZipArchive to = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach ((string resource, string path) in Files[id])
        {
            using Stream from = Open(resource), file = to.CreateEntry(path).Open();
            from.CopyTo(file);
        }
        return new BazaarItem(id, id, VersionOf(id)!, ["Scarlett"], "Apache-2.0", "", "", "", "", "", [], [], true, "", 0, false);
    }

    private static Stream Open(string resource) => Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
}
