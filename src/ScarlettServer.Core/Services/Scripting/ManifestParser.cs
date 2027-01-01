using System.IO;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Reads what a resource is: scarlett.toml, fxmanifest.lua (and __resource.lua, its previous name) or manifest.json. The one in Lua
/// runs, in a closed machine that only knows how to write down what it is told; if it does not compile, it is read as plain text.
/// </summary>
public static partial class ManifestParser
{
    private static readonly Dictionary<string, string> OneOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dependencies"] = "dependency", ["provides"] = "provide", ["files"] = "file", ["exports"] = "export", ["server_exports"] = "server_export",
        ["shared_scripts"] = "shared_script", ["server_scripts"] = "server_script", ["client_scripts"] = "client_script", ["games"] = "game",
        ["scarlett_maps"] = MapFile.Setting, ["scarlett_sounds"] = SoundFile.Setting, ["scarlett_pictures"] = PictureFile.Setting,
        ["scarlett_models"] = ModelFile.Setting,
    };

    public static ParsedResourceManifest? LoadFromFolder(string resourceDir)
    {
        if (!Directory.Exists(resourceDir)) return null;
        string folderName = Path.GetFileName(resourceDir.TrimEnd('/', '\\'));
        string? Read(string name) => File.Exists(Path.Combine(resourceDir, name)) ? File.ReadAllText(Path.Combine(resourceDir, name)) : null;

        ParsedResourceManifest? manifest =
            Read("scarlett.toml") is { } toml ? ParseScarlettToml(toml, folderName)
            : Read("fxmanifest.lua") is { } fx ? ParseFxManifest(fx, folderName, "fxmanifest.lua")
            : Read("__resource.lua") is { } old ? ParseFxManifest(old, folderName, "__resource.lua")
            : Read("manifest.json") is { } json ? ParseLegacyJson(json, folderName)
            : null;
        string? vimp = Read(VimpManifest);
        if (manifest is null && vimp is not null) manifest = ParseVimpPersonal(vimp, folderName, resourceDir);
        if (manifest is null) return null;

        manifest.FromVimp = vimp is not null;
        manifest.SharedScripts = ExpandSafeGlobs(resourceDir, manifest.SharedScripts);
        manifest.ServerScripts = ExpandSafeGlobs(resourceDir, manifest.ServerScripts);
        manifest.ClientScripts = ExpandSafeGlobs(resourceDir, manifest.ClientScripts);
        manifest.Files = ExpandSafeGlobs(resourceDir, manifest.Files);
        manifest.Maps = ExpandSafeGlobs(resourceDir, manifest.Metadata.All(MapFile.Setting));
        manifest.Sounds = ExpandSafeGlobs(resourceDir, manifest.Metadata.All(SoundFile.Setting));
        manifest.Pictures = ExpandSafeGlobs(resourceDir, manifest.Metadata.All(PictureFile.Setting));
        manifest.Models = ExpandSafeGlobs(resourceDir, manifest.Metadata.All(ModelFile.Setting));
        manifest.StreamAssets = DiscoverStreamAssets(resourceDir);
        return manifest;
    }

    /// <summary>A manifest in Lua. It runs when the script library is there, and otherwise it is read as text.</summary>
    public static ParsedResourceManifest ParseFxManifest(string content, string folderName, string file = "fxmanifest.lua")
    {
        ManifestRunner.Result? ran = ManifestRunner.Run(content, folderName, file);
        if (ran is null || ran.Error.Length > 0)
        {
            ParsedResourceManifest plain = ParseFxManifestStatic(content, folderName);
            plain.SourceKind = file;
            if (ran is not null) plain.Problems.Add($"{ran.Error}. It was read as plain text: correct that line, or something may be missing");
            return plain;
        }
        var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = folderName, SourceKind = file };
        foreach (ManifestRunner.Entry e in ran.Entries) Assign(m, e.FromList ? Singular(e.Key) : e.Key, e.Value);
        m.Problems.AddRange(ran.Said);
        return m;
    }

    /// <summary>Without running anything: names followed by a text, or by texts between braces.</summary>
    public static ParsedResourceManifest ParseFxManifestStatic(string content, string folderName)
    {
        var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = folderName, SourceKind = "fxmanifest.lua" };
        List<string> tokens = TokenizeLuaStatic(content);
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            string key = tokens[i];
            if (!IsIdentifier(key)) continue;
            int at = tokens[i + 1] == "(" ? i + 2 : i + 1;
            if (at >= tokens.Count) break;
            if (tokens[at].StartsWith('\x01')) { Assign(m, key, tokens[at][1..]); i = at; }
            else if (tokens[at] == "{")
            {
                for (at++; at < tokens.Count && tokens[at] != "}"; at++)
                    if (tokens[at].StartsWith('\x01')) Assign(m, Singular(key), tokens[at][1..]);
                i = at;
            }
        }
        return m;
    }

    private static string Singular(string key) => OneOf.TryGetValue(key, out string? one) ? one : key.Length > 1 && key[^1] is 's' ? key[..^1] : key;

    private static void AssignList(ParsedResourceManifest m, string key, IEnumerable<string> items)
    {
        foreach (string item in items) Assign(m, Singular(key), item);
    }

    private static void Assign(ParsedResourceManifest m, string key, string val)
    {
        if (OneOf.TryGetValue(key, out string? one)) key = one;  // "client_scripts 'a.lua'", without braces, is a common slip
        val = val.Trim();
        m.Metadata.Add(key, val);
        switch (key.ToLowerInvariant())
        {
            // A resource of FiveM is called as its folder, whatever its manifest says.
            case "id": if (val.Length > 0 && m.SourceKind == "scarlett.toml") m.Id = val.ToLowerInvariant(); break;
            case "name": m.Name = val; break;
            case "version": if (val.Length > 0) m.Version = val; break;
            case "author": m.Author = val; break;
            case "description": m.Description = val; break;
            case "auto_start": m.AutoStart = val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1"; break;
            case "client_distribute": m.ClientDistribute = !val.Equals("false", StringComparison.OrdinalIgnoreCase) && val != "0"; break;
            case "server_only": if (val.ToLowerInvariant() is "yes" or "true" or "1") m.ClientDistribute = false; break;
            case "ui_page": m.UiPage = val; break;
            case "shared_script": AddUnique(m.SharedScripts, val); break;
            case "server_script": AddUnique(m.ServerScripts, val); break;
            case "client_script": AddUnique(m.ClientScripts, val); break;
            case "dependency": AddUnique(m.Dependencies, val); break;
            case "provide": AddUnique(m.Provides, val); break;
            case "file": AddUnique(m.Files, val); break;
            case "export": AddUnique(m.Exports, val); break;
            case "server_export": AddUnique(m.ServerExports, val); break;
        }
    }

    private static void AddUnique(List<string> list, string text)
    {
        if (text.Length > 0 && !list.Contains(text, StringComparer.OrdinalIgnoreCase)) list.Add(text);
    }

    private static List<string> TokenizeLuaStatic(string src)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < src.Length)
        {
            char c = src[i];
            if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
            if (c == '-' && i + 1 < src.Length && src[i + 1] == '-')
            {
                if (i + 3 < src.Length && src[i + 2] == '[' && src[i + 3] == '[')
                {
                    int end = src.IndexOf("]]", i + 4, StringComparison.Ordinal);
                    i = end >= 0 ? end + 2 : src.Length;
                }
                else
                {
                    while (i < src.Length && src[i] != '\n') i++;
                }
                continue;
            }
            if (c == '[' && i + 1 < src.Length && src[i + 1] == '[')
            {
                int end = src.IndexOf("]]", i + 2, StringComparison.Ordinal);
                string lit = end >= 0 ? src[(i + 2)..end] : src[(i + 2)..];
                tokens.Add("\x01" + lit);
                i = end >= 0 ? end + 2 : src.Length;
                continue;
            }
            if (c is '"' or '\'')
            {
                char q = c; i++;
                var sb = new StringBuilder();
                while (i < src.Length && src[i] != q && src[i] != '\n')  // a text never goes on in the next line
                {
                    if (src[i] == '\\' && i + 1 < src.Length) sb.Append(src[++i]);
                    else sb.Append(src[i]);
                    i++;
                }
                if (i < src.Length) i++;
                tokens.Add("\x01" + sb);
                continue;
            }
            if (c is '{' or '}' or '(' or ')') { tokens.Add(c.ToString()); i++; continue; }
            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                tokens.Add(src[start..i]);
                continue;
            }
            i++;
        }
        return tokens;
    }

    private static bool IsIdentifier(string s) => s.Length > 0 && (char.IsLetter(s[0]) || s[0] == '_');
}
