using System.IO;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Scripting;

/// <summary>The two kinds of manifest that belong to Scarlett: scarlett.toml, and manifest.json from the first versions.</summary>
public static partial class ManifestParser
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static ParsedResourceManifest ParseScarlettToml(string content, string folderName)
    {
        var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = folderName, SourceKind = "scarlett.toml" };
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
                    AssignList(m, multilineArrayKey, multilineItems);
                    multilineArrayKey = null;
                    multilineItems.Clear();
                }
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']')) continue;  // sections only group what follows
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;

            string key = line[..eq].Trim().ToLowerInvariant();
            string val = line[(eq + 1)..].Trim();
            if (val.StartsWith('[') && !val.EndsWith(']'))
            {
                multilineArrayKey = key;
                multilineItems.Clear();
                multilineItems.AddRange(ParseTomlArrayBody(val[1..]));
                continue;
            }

            if (val.StartsWith('[') && val.EndsWith(']'))
                AssignList(m, key, ParseTomlArrayBody(val[1..^1]));
            else
                Assign(m, key, Unquote(val));
        }

        if (string.IsNullOrWhiteSpace(m.Id)) m.Id = folderName.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(m.Name)) m.Name = folderName;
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

    private const string VimpManifest = "vimp-resource.json";

    /// <summary>What the catalogue of VI-MP calls personal: a page or a set of colours, without any script and without a manifest in Lua.</summary>
    private static ParsedResourceManifest? ParseVimpPersonal(string json, string folderName, string directory)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            string Text(string name) => doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
            string kind = Text("kind");
            if (kind is not ("page" or "theme")) return null;
            var m = new ParsedResourceManifest { Id = folderName.ToLowerInvariant(), Name = Text("title") is { Length: > 0 } title ? title : folderName, SourceKind = VimpManifest };
            foreach ((string field, string value) in new[] { ("version", Text("version")), ("description", Text("summary")), ("vimp_kind", kind), ("ui_page", kind == "page" ? Text("page") : "") })
                if (value.Length > 0) Assign(m, field, value);
            if (kind == "page" && m.UiPage.Contains('/')) Assign(m, "file", m.UiPage[..m.UiPage.IndexOf('/')] + "/**");
            foreach (string extra in new[] { "config.json", "theme.json" }) if (File.Exists(Path.Combine(directory, extra))) Assign(m, "file", extra);
            return m;
        }
        catch (JsonException) { return null; }
    }

    private static List<string> ParseTomlArrayBody(string body)
    {
        var list = new List<string>();
        var cur = new StringBuilder();
        bool inQuotes = false;
        char quoteChar = '\0';
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < body.Length) { cur.Append(body[++i]); continue; }
                if (c == quoteChar) inQuotes = false;
                else cur.Append(c);
            }
            else if (c is '"' or '\'') { inQuotes = true; quoteChar = c; }
            else if (c == ',')
            {
                string s = cur.ToString().Trim();
                if (!string.IsNullOrEmpty(s)) list.Add(s);
                cur.Clear();
            }
            else cur.Append(c);
        }
        string tail = cur.ToString().Trim();
        if (!string.IsNullOrEmpty(tail)) list.Add(tail);
        return list;
    }

    private static string StripTomlComment(string line)
    {
        bool inQuotes = false; char q = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes) { if (c == '\\') i++; else if (c == q) inQuotes = false; }
            else if (c is '"' or '\'') { inQuotes = true; q = c; }
            else if (c == '#') return line[..i];
        }
        return line;
    }

    private static string Unquote(string v)
    {
        if (v.Length >= 2 && ((v[0] == '"' && v[^1] == '"') || (v[0] == '\'' && v[^1] == '\'')))
            return v[1..^1];
        return v;
    }
}
