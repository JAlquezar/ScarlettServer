using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services.Scripting;

public sealed record AceRule(string Principal, string AceObject, bool Allow);

public sealed record PrincipalLink(string Child, string Parent);

internal sealed class AceStoreFile
{
    public List<AceRule> Rules { get; set; } = new();
    public List<PrincipalLink> Principals { get; set; } = new();
}

/// <summary>
/// Declarative Access Control Entry (ACE) permission engine with cycle-safe principal
/// inheritance, dot-wildcard matching, deny-overrides-allow specificity, and atomic persistence.
/// </summary>
public sealed class AcePermissionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly List<AceRule> _rules = new();
    private readonly List<PrincipalLink> _principals = new();

    public AcePermissionService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public void AddAce(string principal, string aceObject, bool allow = true, bool persist = true)
    {
        string p = Normalize(principal);
        string o = Normalize(aceObject);
        if (string.IsNullOrEmpty(p) || string.IsNullOrEmpty(o)) return;

        lock (_gate)
        {
            _rules.RemoveAll(r => r.Principal.Equals(p, StringComparison.OrdinalIgnoreCase) && r.AceObject.Equals(o, StringComparison.OrdinalIgnoreCase));
            _rules.Add(new AceRule(p, o, allow));
            if (persist) SaveUnlocked();
        }
    }

    public bool RemoveAce(string principal, string aceObject, bool? allowFilter = null, bool persist = true)
    {
        string p = Normalize(principal);
        string o = Normalize(aceObject);
        lock (_gate)
        {
            int n = _rules.RemoveAll(r =>
                r.Principal.Equals(p, StringComparison.OrdinalIgnoreCase)
                && r.AceObject.Equals(o, StringComparison.OrdinalIgnoreCase)
                && (!allowFilter.HasValue || r.Allow == allowFilter.Value));
            if (n > 0 && persist) SaveUnlocked();
            return n > 0;
        }
    }

    public void AddPrincipal(string child, string parent, bool persist = true)
    {
        string c = Normalize(child);
        string p = Normalize(parent);
        if (string.IsNullOrEmpty(c) || string.IsNullOrEmpty(p) || c.Equals(p, StringComparison.OrdinalIgnoreCase))
            return;

        lock (_gate)
        {
            if (_principals.Any(x => x.Child.Equals(c, StringComparison.OrdinalIgnoreCase) && x.Parent.Equals(p, StringComparison.OrdinalIgnoreCase)))
                return;
            _principals.Add(new PrincipalLink(c, p));
            if (persist) SaveUnlocked();
        }
    }

    public bool RemovePrincipal(string child, string parent, bool persist = true)
    {
        string c = Normalize(child);
        string p = Normalize(parent);
        lock (_gate)
        {
            int n = _principals.RemoveAll(x => x.Child.Equals(c, StringComparison.OrdinalIgnoreCase) && x.Parent.Equals(p, StringComparison.OrdinalIgnoreCase));
            if (n > 0 && persist) SaveUnlocked();
            return n > 0;
        }
    }

    public bool IsAllowed(string principal, string aceObject) => IsAllowed([principal], aceObject);

    /// <summary>For somebody who is several things at once: the rules of all of them are looked at together, so a deny on one counts.</summary>
    public bool IsAllowed(IEnumerable<string> principals, string aceObject)
    {
        string target = Normalize(aceObject);
        if (string.IsNullOrEmpty(target)) return false;

        lock (_gate)
        {
            var chain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string one in principals) chain.UnionWith(ExpandPrincipalsUnlocked(Normalize(one)));
            bool anyAllow = false;
            int bestAllowSpec = -1;
            int bestDenySpec = -1;

            foreach (AceRule r in _rules)
            {
                if (!chain.Contains(r.Principal)) continue;
                int spec = MatchSpecificity(r.AceObject, target);
                if (spec < 0) continue;

                if (r.Allow)
                {
                    anyAllow = true;
                    if (spec > bestAllowSpec) bestAllowSpec = spec;
                }
                else
                {
                    if (spec > bestDenySpec) bestDenySpec = spec;
                }
            }

            if (!anyAllow) return false;
            return bestAllowSpec > bestDenySpec;
        }
    }

    public bool IsPlayerAllowed(string playerId, string role, string aceObject) =>
        IsAllowed([$"identifier.{playerId}", $"identifier.license:{playerId}", $"group.{role}"], aceObject);

    public (IReadOnlyList<AceRule> Rules, IReadOnlyList<PrincipalLink> Principals) GetSnapshot()
    {
        lock (_gate)
            return (_rules.ToList(), _principals.ToList());
    }

    public void Load()
    {
        lock (_gate)
        {
            _rules.Clear();
            _principals.Clear();
            if (!File.Exists(_filePath))
            {
                SeedDefaultsUnlocked();
                return;
            }
            try
            {
                AceStoreFile? loaded = JsonSerializer.Deserialize<AceStoreFile>(File.ReadAllText(_filePath), JsonOptions);
                if (loaded is null) { SeedDefaultsUnlocked(); return; }
                _rules.AddRange(loaded.Rules);
                _principals.AddRange(loaded.Principals);
            }
            catch
            {
                SeedDefaultsUnlocked();
            }
        }
    }

    private void SeedDefaultsUnlocked()
    {
        _rules.Add(new AceRule("group.owner", "*", true));
        _rules.Add(new AceRule("group.admin", "command.*", true));
        _rules.Add(new AceRule("group.admin", "resource.*", true));
        _rules.Add(new AceRule("group.mod", "command.kick", true));
        _rules.Add(new AceRule("group.mod", "command.warn", true));
        _rules.Add(new AceRule("group.mod", "command.mute", true));
        _principals.Add(new PrincipalLink("group.owner", "group.admin"));
        _principals.Add(new PrincipalLink("group.admin", "group.mod"));
        _principals.Add(new PrincipalLink("group.mod", "builtin.everyone"));
    }

    private HashSet<string> ExpandPrincipalsUnlocked(string start)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        if (!string.IsNullOrEmpty(start))
        {
            visited.Add(start);
            queue.Enqueue(start);
        }
        if (visited.Add("builtin.everyone")) queue.Enqueue("builtin.everyone");

        while (queue.Count > 0)
        {
            string cur = queue.Dequeue();
            foreach (PrincipalLink link in _principals)
            {
                if (link.Child.Equals(cur, StringComparison.OrdinalIgnoreCase) && visited.Add(link.Parent))
                    queue.Enqueue(link.Parent);
            }
        }
        return visited;
    }

    private static int MatchSpecificity(string pattern, string target)
    {
        if (pattern == "*") return 0;
        if (pattern.Equals(target, StringComparison.OrdinalIgnoreCase)) return 1000 + pattern.Length;
        if (pattern.EndsWith(".*", StringComparison.Ordinal))
        {
            string prefix = pattern[..^1]; // keep trailing dot
            if (target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return 100 + prefix.Length;
        }
        // "command" covers "command.kick", as in FiveM.
        else if (target.Length > pattern.Length && target[pattern.Length] == '.' && target.StartsWith(pattern, StringComparison.OrdinalIgnoreCase)) return 100 + pattern.Length;
        else if (pattern.EndsWith("*", StringComparison.Ordinal))
        {
            string prefix = pattern[..^1];
            if (target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return 50 + prefix.Length;
        }
        return -1;
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new AceStoreFile { Rules = _rules, Principals = _principals }, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }

    private static string Normalize(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant();
}
