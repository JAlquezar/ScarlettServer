using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class BanRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string? PlayerId { get; set; }
    public string? Username { get; set; }
    public string? IpAddress { get; set; }
    public string Reason { get; set; } = "Baneado por un administrador.";
    public string BannedBy { get; set; } = "Admin";
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresUtc { get; set; }

    public bool IsExpired => ExpiresUtc.HasValue && ExpiresUtc.Value <= DateTimeOffset.UtcNow;
}

/// <summary>
/// Thread-safe ban manager supporting permanent, temporary, PlayerId, and IP bans.
/// </summary>
public sealed class ModerationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private string _filePath;
    private List<BanRecord> _bans = new();

    public ModerationService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public int ActiveCount
    {
        get
        {
            lock (_gate)
            {
                PruneExpiredUnlocked();
                return _bans.Count;
            }
        }
    }

    public void ReloadFrom(string filePath)
    {
        lock (_gate)
        {
            _filePath = filePath;
            LoadUnlocked();
        }
    }

    public void Load()
    {
        lock (_gate) LoadUnlocked();
    }

    public IReadOnlyList<BanRecord> GetActiveBans()
    {
        lock (_gate)
        {
            PruneExpiredUnlocked();
            return _bans.OrderByDescending(b => b.CreatedUtc).ToList();
        }
    }

    public BanRecord? FindActiveBan(string? playerId, string? ip)
    {
        lock (_gate)
        {
            PruneExpiredUnlocked();
            foreach (BanRecord b in _bans)
            {
                if (!string.IsNullOrWhiteSpace(playerId)
                    && !string.IsNullOrWhiteSpace(b.PlayerId)
                    && string.Equals(b.PlayerId, playerId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return b;
                }

                if (!string.IsNullOrWhiteSpace(ip)
                    && !string.IsNullOrWhiteSpace(b.IpAddress)
                    && string.Equals(b.IpAddress, ip.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return b;
                }
            }
            return null;
        }
    }

    public BanRecord BanPlayer(
        string? playerId,
        string? username,
        string? ip,
        string reason,
        TimeSpan? duration,
        bool includeIp,
        string bannedBy = "Admin")
    {
        lock (_gate)
        {
            PruneExpiredUnlocked();
            var rec = new BanRecord
            {
                Id = Guid.NewGuid().ToString("N")[..10],
                PlayerId = string.IsNullOrWhiteSpace(playerId) ? null : playerId.Trim(),
                Username = string.IsNullOrWhiteSpace(username) ? null : username.Trim(),
                IpAddress = includeIp && !string.IsNullOrWhiteSpace(ip) ? ip.Trim() : null,
                Reason = string.IsNullOrWhiteSpace(reason) ? "Baneado por administración." : reason.Trim(),
                BannedBy = bannedBy,
                CreatedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = duration.HasValue ? DateTimeOffset.UtcNow.Add(duration.Value) : null,
            };
            _bans.Add(rec);
            SaveUnlocked();
            return rec;
        }
    }

    public BanRecord BanIp(string ip, string reason, TimeSpan? duration, string bannedBy = "Admin") =>
        BanPlayer(null, null, ip, reason, duration, includeIp: true, bannedBy: bannedBy);

    public bool Unban(string banId)
    {
        lock (_gate)
        {
            int removed = _bans.RemoveAll(b => b.Id.Equals(banId, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveUnlocked();
            return removed > 0;
        }
    }

    private void PruneExpiredUnlocked()
    {
        int removed = _bans.RemoveAll(b => b.IsExpired);
        if (removed > 0) SaveUnlocked();
    }

    private void LoadUnlocked()
    {
        _bans.Clear();
        try
        {
            if (!File.Exists(_filePath)) return;
            List<BanRecord>? list = JsonSerializer.Deserialize<List<BanRecord>>(File.ReadAllText(_filePath), JsonOptions);
            if (list is not null)
                _bans.AddRange(list.Where(b => !b.IsExpired));
        }
        catch
        {
            // Ignore corrupt ban list.
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_bans, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }
}
