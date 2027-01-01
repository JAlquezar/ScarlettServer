using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Scripting;

/// <summary>From what a manifest names to the files that there are, without ever leaving the folder of the resource.</summary>
public static partial class ManifestParser
{
    /// <summary>"@other/file.lua" is the file of another resource. Null when it is one of its own.</summary>
    public static (string Resource, string File)? SplitForeign(string path)
    {
        string p = path.Replace('\\', '/');
        int slash = p.IndexOf('/');
        return p.StartsWith('@') && slash > 1 && slash < p.Length - 1 ? (p[1..slash], p[(slash + 1)..]) : null;
    }

    /// <summary>
    /// The files that the patterns name, each one once and in the order of the manifest. "*" and "?" stay in one folder, and "**"
    /// goes through all of them. What has no pattern stays as it is, also when it does not exist: whoever loads it says so.
    /// </summary>
    public static List<string> ExpandSafeGlobs(string resourceDir, IEnumerable<string> patterns)
    {
        string root = Path.GetFullPath(resourceDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in patterns)
        {
            string pattern = (raw ?? "").Trim().Replace('\\', '/');
            while (pattern.StartsWith("./", StringComparison.Ordinal)) pattern = pattern[2..];
            if (pattern.Length == 0 || pattern.StartsWith('/') || pattern.Contains(':') || pattern.Split('/').Contains("..")) continue;
            if (pattern.IndexOfAny(['*', '?']) < 0 || pattern.StartsWith('@')) { if (seen.Add(pattern)) results.Add(pattern); continue; }
            foreach (string file in Matching(root, pattern)) if (seen.Add(file)) results.Add(file);
        }
        return results;
    }

    private static IEnumerable<string> Matching(string root, string pattern)
    {
        int wild = pattern.IndexOfAny(['*', '?']);
        string fixedPart = pattern[..(pattern.LastIndexOf('/', wild) + 1)];
        string from = Path.GetFullPath(Path.Combine(root, fixedPart));
        if (!from.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(from)) return [];
        bool deep = pattern.IndexOf('/', wild) >= 0 || pattern.Contains("**", StringComparison.Ordinal);

        var expression = new StringBuilder("^");
        for (int i = 0; i < pattern.Length; i++)
        {
            bool two = pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*';
            if (two && i + 2 < pattern.Length && pattern[i + 2] == '/') { expression.Append("(?:.*/)?"); i += 2; }
            else if (two) { expression.Append(".*"); i++; }
            else expression.Append(pattern[i] switch { '*' => "[^/]*", '?' => "[^/]", char c => Regex.Escape(c.ToString()) });
        }
        var match = new Regex(expression.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return Directory.EnumerateFiles(from, "*", deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).Where(f => match.IsMatch(f)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The file of the page of a resource, or null when it has none or it is an address. A page may carry a query.</summary>
    public static string? PageFile(ParsedResourceManifest m) => FileOf(m, m.UiPage);
    /// <summary>The same for its loading screen.</summary>
    public static string? LoadScreenFile(ParsedResourceManifest m) => FileOf(m, m.Metadata.First("loadscreen"));

    private static string? FileOf(ParsedResourceManifest m, string page)
    {
        page = page.Trim().Replace('\\', '/');
        string own = $"nui://{m.Id}/";
        if (page.StartsWith(own, StringComparison.OrdinalIgnoreCase)) page = page[own.Length..];
        while (page.StartsWith("./", StringComparison.Ordinal)) page = page[2..];
        if (page.Contains("://", StringComparison.Ordinal)) return null;
        int end = page.IndexOfAny(['?', '#']);
        if (end >= 0) page = page[..end];
        return page.Length == 0 ? null : page;
    }

    /// <summary>
    /// What a client may download: only what the manifest declares for it. A script of the server goes only when its author also wrote it
    /// among the ones of the client, as many do with their texts and settings, or when it is in files and its own name says that it is shared:
    /// a library gives "imports/hook/shared.lua" to everybody. Nothing else in files takes it out.
    /// </summary>
    public static bool IsForClient(ParsedResourceManifest m, string path)
    {
        string p = path.Replace('\\', '/');
        if (Has(m.SharedScripts) || Has(m.ClientScripts)) return true;
        if (Has(m.ServerScripts)) return Has(m.Files) && SaysShared(p);
        return Has(m.Files) || Has(m.Maps) || Has(m.Sounds) || Has(m.Pictures) || Has(m.Models) || p.Equals(PageFile(m), StringComparison.OrdinalIgnoreCase)
            || p.Equals(LoadScreenFile(m), StringComparison.OrdinalIgnoreCase)
            || m.StreamAssets.Any(a => a.RelativePath.Equals(p, StringComparison.OrdinalIgnoreCase));
        bool Has(List<string> list) => list.Any(x => x.Replace('\\', '/').Equals(p, StringComparison.OrdinalIgnoreCase));
    }

    private static bool SaysShared(string path) => Path.GetFileNameWithoutExtension(path) is var name
        && (name.Equals("shared", StringComparison.OrdinalIgnoreCase) || name.Equals("client", StringComparison.OrdinalIgnoreCase));

    /// <summary>The full path of a file that is inside the folder and exists, or null.</summary>
    public static string? SafePath(string directory, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.IndexOf('\0') >= 0) return null;
        string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
    }

    public static List<StreamAssetEntry> DiscoverStreamAssets(string resourceDir)
    {
        string streamDir = Path.Combine(resourceDir, "stream");
        if (!Directory.Exists(streamDir)) return new();
        var list = new List<StreamAssetEntry>();
        foreach (string file in Directory.EnumerateFiles(streamDir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string rel = Path.GetRelativePath(resourceDir, file).Replace('\\', '/');
            long size = new FileInfo(file).Length;
            using FileStream fs = File.OpenRead(file);
            string sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            list.Add(new StreamAssetEntry(rel, Path.GetFileName(file), sha, size));
        }
        return list;
    }
}
