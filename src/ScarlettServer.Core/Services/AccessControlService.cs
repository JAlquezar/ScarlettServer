using System.IO;

namespace ScarlettServer.Services;

public sealed class WhitelistEntry
{
    public string PlayerId { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset AddedUtc { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Manages per-player server roles (<c>owner</c>, <c>admin</c>, <c>mod</c>, <c>vip</c>, <c>player</c>)
/// and whitelist access persisted atomically to <c>data/roles.json</c> and <c>data/whitelist.json</c>.
/// </summary>
public sealed class AccessControlService
{
    private readonly object _gate = new();
    private readonly string _rolesPath;
    private readonly string _whitelistPath;
    private Dictionary<string, string> _roles = new(StringComparer.OrdinalIgnoreCase);
    private List<WhitelistEntry> _whitelist = new();

    public AccessControlService(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _rolesPath = Path.Combine(dataDir, "roles.json");
        _whitelistPath = Path.Combine(dataDir, "whitelist.json");
        Load();
    }

    public static string NormalizeRole(string? role) =>
        (role ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "owner" => "owner",
            "admin" => "admin",
            "mod" => "mod",
            "vip" => "vip",
            _ => "player",
        };

    public static int RolePriority(string? role) =>
        NormalizeRole(role) switch
        {
            "owner" => 40,
            "admin" => 30,
            "mod" => 20,
            "vip" => 10,
            _ => 0,
        };

    public void Load()
    {
        lock (_gate)
        {
            _roles = DataFile.Read<Dictionary<string, string>>(_rolesPath) is { } r
                ? new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            _whitelist = [.. (DataFile.Read<List<WhitelistEntry>>(_whitelistPath) ?? []).OfType<WhitelistEntry>()];
        }
    }

    public string GetRole(string? playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return "player";
        lock (_gate)
            return _roles.TryGetValue(playerId.Trim(), out string? role) ? NormalizeRole(role) : "player";
    }

    public string SetRole(string playerId, string? role)
    {
        string normalized = NormalizeRole(role);
        string id = playerId.Trim();
        if (string.IsNullOrEmpty(id))
            return "player";

        lock (_gate)
        {
            if (normalized == "player")
                _roles.Remove(id);
            else
                _roles[id] = normalized;
            DataFile.Write(_rolesPath, _roles);
            return normalized;
        }
    }

    public IReadOnlyDictionary<string, string> GetAllRoles()
    {
        lock (_gate)
            return new Dictionary<string, string>(_roles, StringComparer.OrdinalIgnoreCase);
    }

    public bool IsWhitelisted(string? playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return false;

        string id = playerId.Trim();
        lock (_gate)
        {
            if (_roles.TryGetValue(id, out string? role) && RolePriority(role) >= 20)
                return true;

            return _whitelist.Any(w => w.PlayerId.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public WhitelistEntry AddToWhitelist(string playerId, string? note = null)
    {
        string id = playerId.Trim();
        lock (_gate)
        {
            WhitelistEntry? existing = _whitelist.FirstOrDefault(w => w.PlayerId.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                if (!string.IsNullOrWhiteSpace(note)) existing.Note = note.Trim();
                DataFile.Write(_whitelistPath, _whitelist);
                return existing;
            }

            var entry = new WhitelistEntry
            {
                PlayerId = id,
                Note = (note ?? string.Empty).Trim(),
                AddedUtc = DateTimeOffset.UtcNow,
            };
            _whitelist.Add(entry);
            DataFile.Write(_whitelistPath, _whitelist);
            return entry;
        }
    }

    public bool RemoveFromWhitelist(string playerId)
    {
        lock (_gate)
        {
            int removed = _whitelist.RemoveAll(w => w.PlayerId.Equals(playerId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (removed > 0) DataFile.Write(_whitelistPath, _whitelist);
            return removed > 0;
        }
    }

    public IReadOnlyList<WhitelistEntry> GetWhitelist()
    {
        lock (_gate)
            return _whitelist.OrderByDescending(w => w.AddedUtc).ToList();
    }
}
