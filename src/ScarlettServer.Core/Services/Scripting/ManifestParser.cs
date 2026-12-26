using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Scripting;

public sealed record StreamAssetEntry(
    string RelativePath,
    string FileName,
    string Sha256,
    long SizeBytes);

public sealed class ParsedResourceManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string SourceKind { get; set; } = "scarlett.toml";
    public bool AutoStart { get; set; } = true;
    public bool ClientDistribute { get; set; } = true;
    public string UiPage { get; set; } = "";
    public List<string> Dependencies { get; set; } = new();
    public List<string> Provides { get; set; } = new();
    public List<string> SharedScripts { get; set; } = new();
    public List<string> ServerScripts { get; set; } = new();
    public List<string> ClientScripts { get; set; } = new();
    public List<string> Files { get; set; } = new();
    public List<string> Exports { get; set; } = new();
    public List<string> ServerExports { get; set; } = new();
    public List<StreamAssetEntry> StreamAssets { get; set; } = new();
    /// <summary>Every field with one text, as it was written. For GetResourceMetadata.</summary>
    public Dictionary<string, string> Metadata { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Clean-room resource manifest parser reading scarlett.toml, static fxmanifest.lua
/// (ZERO code execution), and legacy manifest.json, plus safe glob and RAGE 9 stream/.z* discovery.
/// </summary>
public static partial class ManifestParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static ParsedResourceManifest? LoadFromFolder(string resourceDir)
    {
        if (!Directory.Exists(resourceDir)) return null;
        string folderName = Path.GetFileName(resourceDir);
        string tomlPath = Path.Combine(resourceDir, "scarlett.toml");
        string fxPath = Path.Combine(resourceDir, "fxmanifest.lua");
        string jsonPath = Path.Combine(resourceDir, "manifest.json");

        ParsedResourceManifest? manifest = null;
        if (File.Exists(tomlPath))
            manifest = ParseScarlettToml(File.ReadAllText(tomlPath), folderName);
        else if (File.Exists(fxPath))
            manifest = ParseFxManifestStatic(File.ReadAllText(fxPath), folderName);
        else if (File.Exists(jsonPath))
            manifest = ParseLegacyJson(File.ReadAllText(jsonPath), folderName);

        if (manifest is null) return null;

        manifest.SharedScripts = ExpandSafeGlobs(resourceDir, manifest.SharedScripts);
        manifest.ServerScripts = ExpandSafeGlobs(resourceDir, manifest.ServerScripts);
        manifest.ClientScripts = ExpandSafeGlobs(resourceDir, manifest.ClientScripts);
        manifest.Files = ExpandSafeGlobs(resourceDir, manifest.Files);
        manifest.StreamAssets = DiscoverStreamAssets(resourceDir);
        return manifest;
    }

    public static ParsedResourceManifest ParseScarlettToml(string content, string folderName)
    {
        var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = folderName, SourceKind = "scarlett.toml" };
        string section = "";
        string? multilineArrayKey = null;
        var multilineItems = new List<string>();

        foreach (string rawLine in content.Split('\n'))
        {
            string line = StripTomlComment(rawLine).Trim();
            if (line.Length == 0) continue;

            if (multilineArrayKey is not null)
            {
                int close = line.IndexOf(']');
                string part = close >= 0 ? line[..close] : line;
                multilineItems.AddRange(ParseTomlArrayBody(part));
                if (close >= 0)
                {
                    AssignListKey(m, multilineArrayKey, multilineItems);
                    multilineArrayKey = null;
                    multilineItems.Clear();
                }
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim().ToLowerInvariant(); continue; }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;

            string key = line[..eq].Trim().ToLowerInvariant();
            string val = line[(eq + 1)..].Trim();
            if (val.StartsWith('[') && !val.EndsWith(']'))
            {
                multilineArrayKey = string.IsNullOrEmpty(section) ? key : $"{section}.{key}";
                multilineItems.Clear();
                multilineItems.AddRange(ParseTomlArrayBody(val[1..]));
                continue;
            }

            if (val.StartsWith('[') && val.EndsWith(']'))
                AssignListKey(m, key, ParseTomlArrayBody(val[1..^1]));
            else
                AssignScalarKey(m, key, Unquote(val));
        }

        if (string.IsNullOrWhiteSpace(m.Id)) m.Id = folderName.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(m.Name)) m.Name = folderName;
        return m;
    }

    public static ParsedResourceManifest ParseFxManifestStatic(string content, string folderName)
    {
        var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = folderName, SourceKind = "fxmanifest.lua" };
        List<string> tokens = TokenizeLuaStatic(content);
        for (int i = 0; i < tokens.Count; i++)
        {
            string key = tokens[i];
            if (!IsIdentifier(key) || i + 1 >= tokens.Count) continue;

            string next = tokens[i + 1];
            if (next.StartsWith('\x01')) // string literal token marker
            {
                string val = next[1..];
                AssignScalarKey(m, key.ToLowerInvariant(), val);
                i++;
            }
            else if (next == "{")
            {
                var items = new List<string>();
                int j = i + 2;
                while (j < tokens.Count && tokens[j] != "}")
                {
                    if (tokens[j].StartsWith('\x01')) items.Add(tokens[j][1..]);
                    j++;
                }
                AssignListKey(m, key.ToLowerInvariant(), items);
                i = j;
            }
        }
        return m;
    }

    private static ParsedResourceManifest? ParseLegacyJson(string json, string folderName)
    {
        try
        {
            ResourceManifest? legacy = JsonSerializer.Deserialize<ResourceManifest>(json, JsonOptions);
            if (legacy is null) return null;
            return new ParsedResourceManifest
            {
                Id = string.IsNullOrWhiteSpace(legacy.Id) ? folderName.ToLowerInvariant() : legacy.Id.Trim(),
                Name = string.IsNullOrWhiteSpace(legacy.Name) ? folderName : legacy.Name.Trim(),
                Version = string.IsNullOrWhiteSpace(legacy.Version) ? "1.0.0" : legacy.Version.Trim(),
                Author = legacy.Author ?? "",
                Description = legacy.Description ?? "",
                SourceKind = "manifest.json",
                AutoStart = legacy.AutoStart,
                ClientDistribute = legacy.ClientDistribute,
                Files = string.IsNullOrWhiteSpace(legacy.EntryFile) ? new() : [legacy.EntryFile.Trim()],
            };
        }
        catch { return null; }
    }

    public static List<string> ExpandSafeGlobs(string resourceDir, IEnumerable<string> patterns)
    {
        string fullBase = Path.GetFullPath(resourceDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in patterns)
        {
            string pat = (raw ?? "").Trim().Replace('\\', '/');
            if (string.IsNullOrEmpty(pat) || pat.StartsWith('/') || pat.Contains("..", StringComparison.Ordinal) || pat.Contains(':'))
                continue;

            if (!pat.Contains('*'))
            {
                string full = Path.GetFullPath(Path.Combine(fullBase, pat.Replace('/', Path.DirectorySeparatorChar)));
                if (full.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase) && seen.Add(pat))
                    results.Add(pat);
                continue;
            }

            bool recursive = pat.Contains("**", StringComparison.Ordinal);
            int starIdx = pat.IndexOf('*');
            string prefix = starIdx > 0 ? pat[..starIdx].TrimEnd('/') : "";
            string suffix = Path.GetFileName(pat);
            string searchDir = string.IsNullOrEmpty(prefix) ? fullBase : Path.GetFullPath(Path.Combine(fullBase, prefix));
            if (!searchDir.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(searchDir))
                continue;

            string filter = suffix.Contains('*') ? suffix : "*";
            foreach (string file in Directory.EnumerateFiles(searchDir, filter, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string rel = Path.GetRelativePath(fullBase, file).Replace('\\', '/');
                if (seen.Add(rel)) results.Add(rel);
            }
        }
        return results;
    }

    /// <summary>The file of the page of a resource, or null when it has none or it is an address. A page may carry a query.</summary>
    public static string? PageFile(ParsedResourceManifest m) => FileOf(m, m.UiPage);
    /// <summary>The same for its loading screen.</summary>
    public static string? LoadScreenFile(ParsedResourceManifest m) => FileOf(m, m.Metadata.GetValueOrDefault("loadscreen", ""));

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

    /// <summary>What a client may download: only what the manifest declares for it, and never a script of the server.</summary>
    public static bool IsForClient(ParsedResourceManifest m, string path)
    {
        string p = path.Replace('\\', '/');
        bool shared = Has(m.SharedScripts);
        if (Has(m.ServerScripts) && !shared) return false;
        return shared || Has(m.ClientScripts) || Has(m.Files) || p.Equals(PageFile(m), StringComparison.OrdinalIgnoreCase)
            || p.Equals(LoadScreenFile(m), StringComparison.OrdinalIgnoreCase)
            || m.StreamAssets.Any(a => a.RelativePath.Equals(p, StringComparison.OrdinalIgnoreCase));
        bool Has(List<string> list) => list.Any(x => x.Replace('\\', '/').Equals(p, StringComparison.OrdinalIgnoreCase));
    }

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
