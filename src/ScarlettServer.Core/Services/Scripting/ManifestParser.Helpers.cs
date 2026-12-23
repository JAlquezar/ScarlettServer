using System.Text;

namespace ScarlettServer.Services.Scripting;

public static partial class ManifestParser
{
    private static void AssignScalarKey(ParsedResourceManifest m, string key, string val)
    {
        m.Metadata[key] = val.Trim();
        switch (key)
        {
            case "id": if (!string.IsNullOrWhiteSpace(val)) m.Id = val.Trim().ToLowerInvariant(); break;
            case "name": m.Name = val.Trim(); break;
            case "version": if (!string.IsNullOrWhiteSpace(val)) m.Version = val.Trim(); break;
            case "author": m.Author = val.Trim(); break;
            case "description": m.Description = val.Trim(); break;
            case "auto_start": m.AutoStart = val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1"; break;
            case "client_distribute": m.ClientDistribute = !val.Equals("false", StringComparison.OrdinalIgnoreCase) && val != "0"; break;
            case "ui_page": m.UiPage = val.Trim(); break;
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

    private static void AssignListKey(ParsedResourceManifest m, string fullKey, IEnumerable<string> items)
    {
        int dot = fullKey.LastIndexOf('.');
        string key = dot >= 0 ? fullKey[(dot + 1)..] : fullKey;
        List<string>? target = key switch
        {
            "dependencies" or "dependency" => m.Dependencies,
            "provides" or "provide" => m.Provides,
            "shared_scripts" or "shared_script" => m.SharedScripts,
            "server_scripts" or "server_script" => m.ServerScripts,
            "client_scripts" or "client_script" => m.ClientScripts,
            "files" or "file" => m.Files,
            "exports" or "export" => m.Exports,
            "server_exports" or "server_export" => m.ServerExports,
            _ => null,
        };
        if (target is null) return;
        foreach (string item in items) AddUnique(target, item);
    }

    private static void AddUnique(List<string> list, string raw)
    {
        string clean = raw.Trim();
        if (!string.IsNullOrEmpty(clean) && !list.Contains(clean, StringComparer.OrdinalIgnoreCase))
            list.Add(clean);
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
                while (i < src.Length && src[i] != q)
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
