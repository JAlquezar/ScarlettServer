using System.Text;

namespace ScarlettServer.Services.Scripting;

public sealed class ParsedServerCfg
{
    public List<string> EnsureResources { get; } = new();
    public List<string> StopResources { get; } = new();
    public Dictionary<string, string> Convars { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The ones written with setr: the clients receive them too.</summary>
    public HashSet<string> Replicated { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<AceRule> AceRules { get; } = new();
    public List<PrincipalLink> PrincipalLinks { get; } = new();
    public List<string> Problems { get; } = new();
    public string? Hostname { get; set; }
    public int? MaxClients { get; set; }
}

/// <summary>
/// Pure static lexer for FiveM-style server.cfg directives (ensure/start/stop, set/sets/setr,
/// add_ace/add_principal, sv_hostname, sv_maxclients) with zero runtime code execution.
/// </summary>
public static class ServerCfgParser
{
    private const int MaxDepth = 8;

    /// <param name="read">Gives the text of another file, for "exec". Null when there is none with that name.</param>
    public static ParsedServerCfg Parse(string content, Func<string, string?>? read = null)
    {
        var cfg = new ParsedServerCfg();
        ParseInto(cfg, content, read, 0);
        return cfg;
    }

    private static void ParseInto(ParsedServerCfg cfg, string content, Func<string, string?>? read, int depth)
    {
        foreach (string rawLine in (content ?? string.Empty).Split('\n'))
        {
            List<string> args = TokenizeLine(rawLine);
            if (args.Count == 0) continue;

            string cmd = args[0].ToLowerInvariant();
            switch (cmd)
            {
                case "ensure" or "start" when args.Count >= 2:
                    if (!cfg.EnsureResources.Contains(args[1], StringComparer.OrdinalIgnoreCase))
                        cfg.EnsureResources.Add(args[1]);
                    break;

                case "stop" when args.Count >= 2:
                    if (!cfg.StopResources.Contains(args[1], StringComparer.OrdinalIgnoreCase))
                        cfg.StopResources.Add(args[1]);
                    break;

                case "set" or "sets" or "setr" when args.Count >= 3:
                    cfg.Convars[args[1]] = args[2];
                    if (cmd == "setr") cfg.Replicated.Add(args[1]); else cfg.Replicated.Remove(args[1]);
                    break;

                case "exec" when args.Count >= 2:
                    if (depth < MaxDepth && read?.Invoke(args[1]) is { } other) ParseInto(cfg, other, read, depth + 1);
                    else cfg.Problems.Add($"exec {args[1]}: that file cannot be read");
                    break;

                case "sv_hostname" when args.Count >= 2:
                    cfg.Hostname = args[1];
                    break;

                case "sv_maxclients" when args.Count >= 2 && int.TryParse(args[1], out int maxc):
                    cfg.MaxClients = maxc;
                    break;

                case "add_ace" when args.Count >= 4:
                    cfg.AceRules.Add(new AceRule(args[1], args[2], args[3].Equals("allow", StringComparison.OrdinalIgnoreCase)));
                    break;

                case "add_principal" when args.Count >= 3:
                    cfg.PrincipalLinks.Add(new PrincipalLink(args[1], args[2]));
                    break;
            }
        }
    }

    public static List<string> TokenizeLine(string line)
    {
        var args = new List<string>();
        var cur = new StringBuilder();
        bool inQuotes = false;
        char q = '\0';

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < line.Length) cur.Append(line[++i]);
                else if (c == q) { inQuotes = false; args.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
                continue;
            }

            if (c == '#' || (c == '/' && i + 1 < line.Length && line[i + 1] == '/'))
                break;

            if (char.IsWhiteSpace(c))
            {
                if (cur.Length > 0) { args.Add(cur.ToString()); cur.Clear(); }
                continue;
            }

            if (c is '"' or '\'') { inQuotes = true; q = c; continue; }
            cur.Append(c);
        }

        if (cur.Length > 0) args.Add(cur.ToString());
        return args;
    }
}
