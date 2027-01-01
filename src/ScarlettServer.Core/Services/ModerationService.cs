using System.Globalization;

namespace ScarlettServer.Services;

public sealed class BanRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string? PlayerId { get; set; }
    public string? Username { get; set; }
    public string? IpAddress { get; set; }
    public string Reason { get; set; } = I18n.T("str.ban.by_staff");
    public string BannedBy { get; set; } = "Admin";
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresUtc { get; set; }

    public bool IsExpired => ExpiresUtc.HasValue && ExpiresUtc.Value <= DateTimeOffset.UtcNow;

    /// <summary>What the player reads, when they are taken out and each time that they try to come in.</summary>
    public string ForThePlayer() => I18n.F("str.ban.line_fmt", Reason, ExpiresUtc is { } end ? I18n.F("str.ban.until_fmt", end) : I18n.T("str.ban.forever"));
}

/// <summary>
/// Thread-safe ban manager supporting permanent, temporary, PlayerId, and IP bans.
/// </summary>
public sealed class ModerationService
{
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

    /// <summary>By IPv6 a PC changes its address every day, and what stays is the one of its house.</summary>
    private static bool SameHouse(string banned, string ip) => string.Equals(banned, ip, StringComparison.OrdinalIgnoreCase)
        || (System.Net.IPAddress.TryParse(banned, out System.Net.IPAddress? a) && System.Net.IPAddress.TryParse(ip, out System.Net.IPAddress? b)
            && Meet.Ipv6.IsPublic(a) && Meet.Ipv6.House(a).Equals(Meet.Ipv6.House(b)));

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
                    && SameHouse(b.IpAddress, ip.Trim()))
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
                Reason = string.IsNullOrWhiteSpace(reason) ? I18n.T("str.ban.by_staff") : reason.Trim(),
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

    /// <summary>
    /// By the number of the ban, the id of the player or the address. By the name only if it is of one alone: the names are chosen by
    /// the players, so with several it takes none away and says so.
    /// </summary>
    public (IReadOnlyList<BanRecord> Lifted, bool Several) Lift(string who)
    {
        who = who.Trim();
        if (who.Length == 0) return ([], false);
        bool Is(string? value) => value?.Equals(who, StringComparison.OrdinalIgnoreCase) == true;
        lock (_gate)
        {
            PruneExpiredUnlocked();
            List<BanRecord> found = _bans.FindAll(b => Is(b.Id));
            if (found.Count == 0) found = _bans.FindAll(b => Is(b.PlayerId) || Is(b.IpAddress));
            if (found.Count == 0)
            {
                found = _bans.FindAll(b => Is(b.Username));
                if (found.DistinctBy(b => b.PlayerId ?? b.Id, StringComparer.OrdinalIgnoreCase).Count() > 1) return ([], true);
            }
            if (found.Count == 0) return ([], false);
            _bans.RemoveAll(found.Contains);
            SaveUnlocked();
            return (found, false);
        }
    }

    /// <summary>30m, 2h, 7d or 4w.</summary>
    public static bool TryParseTime(string? text, out TimeSpan time)
    {
        time = default;
        if (text is not { Length: >= 2 and <= 5 } || !int.TryParse(text[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out int many) || many == 0) return false;
        time = char.ToLowerInvariant(text[^1]) switch
        {
            'm' => TimeSpan.FromMinutes(many),
            'h' => TimeSpan.FromHours(many),
            'd' => TimeSpan.FromDays(many),
            'w' => TimeSpan.FromDays(7 * many),
            _ => default,
        };
        return time > TimeSpan.Zero;
    }

    private void PruneExpiredUnlocked()
    {
        int removed = _bans.RemoveAll(b => b.IsExpired);
        if (removed > 0) SaveUnlocked();
    }

    private void LoadUnlocked()
    {
        _bans.Clear();
        _bans.AddRange((DataFile.Read<List<BanRecord>>(_filePath) ?? []).OfType<BanRecord>().Where(b => !b.IsExpired));
    }

    private void SaveUnlocked() => DataFile.Write(_filePath, _bans);
}
