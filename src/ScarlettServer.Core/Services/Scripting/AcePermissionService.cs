using System.IO;

namespace ScarlettServer.Services.Scripting;

public sealed record AceRule(string Principal, string AceObject, bool Allow);

public sealed record PrincipalLink(string Child, string Parent);

/// <summary>Whether they may, the rule that says so, and how they come to it: what they are, the group of that, and so on.</summary>
public sealed record AceDecision(bool Allowed, AceRule? Rule, IReadOnlyList<string> Through);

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
    public bool IsAllowed(IEnumerable<string> principals, string aceObject) => Explain(principals, aceObject).Allowed;

    /// <summary>The rule that says most exactly what is asked decides, and between two that say it as exactly, the one that denies.</summary>
    public AceDecision Explain(IEnumerable<string> principals, string aceObject)
    {
        string target = Normalize(aceObject);
        if (string.IsNullOrEmpty(target)) return new(false, null, []);

        lock (_gate)
        {
            Dictionary<string, string?> from = ExpandPrincipalsUnlocked(principals);
            AceRule? decides = null;
            int best = -1;
            foreach (AceRule r in _rules)
            {
                if (!from.ContainsKey(r.Principal)) continue;
                int spec = MatchSpecificity(r.AceObject, target);
                if (spec < 0 || spec < best || (spec == best && (r.Allow || decides is { Allow: false }))) continue;
                (decides, best) = (r, spec);
            }
            var through = new List<string>();
            for (string? at = decides?.Principal; at is not null; at = from[at]) through.Insert(0, at);
            return new(decides is { Allow: true }, decides, through);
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
            if (DataFile.Read<AceStoreFile>(_filePath) is not { } loaded) { SeedDefaultsUnlocked(); return; }
            _rules.AddRange((loaded.Rules ?? []).OfType<AceRule>());
            _principals.AddRange((loaded.Principals ?? []).OfType<PrincipalLink>());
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

    /// <summary>All that they are, each with the one that it comes from.</summary>
    private Dictionary<string, string?> ExpandPrincipalsUnlocked(IEnumerable<string> start)
    {
        var from = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        foreach (string one in start.Select(Normalize).Append("builtin.everyone"))
            if (one.Length > 0 && from.TryAdd(one, null)) queue.Enqueue(one);

        while (queue.Count > 0)
        {
            string cur = queue.Dequeue();
            foreach (PrincipalLink link in _principals)
            {
                if (link.Child.Equals(cur, StringComparison.OrdinalIgnoreCase) && from.TryAdd(link.Parent, cur))
                    queue.Enqueue(link.Parent);
            }
        }
        return from;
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

    private void SaveUnlocked() => DataFile.Write(_filePath, new AceStoreFile { Rules = _rules, Principals = _principals });

    private static string Normalize(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant();
}
