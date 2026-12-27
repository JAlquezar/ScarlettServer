using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class InventoryItem
{
    public string ItemId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; } = 1;
}

public sealed class PlayerStats
{
    public long Money { get; set; } = 5000;
    public long Bank { get; set; } = 15000;
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    public int Health { get; set; } = 100;
    public double PosX { get; set; }
    public double PosY { get; set; }
    public double PosZ { get; set; }
    public List<InventoryItem> Inventory { get; set; } = new();
    public List<string> OwnedVehicles { get; set; } = new();
}

public sealed class PlayerRecord
{
    public string PlayerId { get; set; } = "";
    public string Username { get; set; } = "Player";
    /// <summary>Ed25519 public key that owns this player id (hex). Empty until the first proven join.</summary>
    public string IdentityKeyHex { get; set; } = "";
    public string AvatarColor { get; set; } = "#E23B4E";
    public string Bio { get; set; } = "";
    public string CharacterModel { get; set; } = "";
    public string LastIp { get; set; } = "";
    public List<string> KnownIps { get; set; } = new();
    public DateTimeOffset FirstSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public long TotalPlaySeconds { get; set; }
    public int ConnectionsCount { get; set; }
    public PlayerStats Stats { get; set; } = new();
    public CharacterAppearance Appearance { get; set; } = new();
    public List<SavedCharacterSlot> CharacterSlots { get; set; } = new();
}

/// <summary>
/// Thread-safe, atomic JSON persistence for unique players and synchronized stats per server.
/// </summary>
public sealed partial class PlayerDatabase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private string _filePath;
    private Dictionary<string, PlayerRecord> _players = new(StringComparer.OrdinalIgnoreCase);

    public PlayerDatabase(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public int Count
    {
        get { lock (_gate) return _players.Count; }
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

    public IReadOnlyList<PlayerRecord> GetAll()
    {
        lock (_gate)
            return _players.Values.OrderByDescending(p => p.LastSeenUtc).Select(Clone).ToList();
    }

    public PlayerRecord? GetById(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return null;
        lock (_gate)
            return _players.TryGetValue(playerId.Trim(), out PlayerRecord? rec) ? Clone(rec) : null;
    }

    public PlayerRecord UpsertOnJoin(string playerId, string username, string? avatarColor, string? bio, string ip, string? characterModel = null)
    {
        lock (_gate)
        {
            string id = string.IsNullOrWhiteSpace(playerId)
                ? $"anon-{username.Trim().ToLowerInvariant()}"
                : playerId.Trim();

            if (!_players.TryGetValue(id, out PlayerRecord? rec))
            {
                rec = new PlayerRecord
                {
                    PlayerId = id,
                    FirstSeenUtc = DateTimeOffset.UtcNow,
                };
                _players[id] = rec;
            }

            rec.Username = string.IsNullOrWhiteSpace(username) ? rec.Username : username.Trim();
            if (!string.IsNullOrWhiteSpace(avatarColor)) rec.AvatarColor = avatarColor.Trim();
            if (bio is not null) rec.Bio = bio.Trim();
            if (!string.IsNullOrWhiteSpace(characterModel)) rec.CharacterModel = characterModel.Trim();
            rec.LastIp = ip;
            if (!string.IsNullOrWhiteSpace(ip) && !rec.KnownIps.Contains(ip, StringComparer.OrdinalIgnoreCase))
                rec.KnownIps.Add(ip);
            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            rec.ConnectionsCount++;

            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? UpdateStats(string playerId, PlayerStats incoming)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec))
                return null;

            rec.Stats = new PlayerStats
            {
                Money = incoming.Money,
                Bank = incoming.Bank,
                Level = Math.Max(1, incoming.Level),
                Xp = Math.Max(0, incoming.Xp),
                Health = Math.Clamp(incoming.Health, 0, 1000),
                PosX = incoming.PosX,
                PosY = incoming.PosY,
                PosZ = incoming.PosZ,
                Inventory = incoming.Inventory ?? new List<InventoryItem>(),
                OwnedVehicles = (incoming.OwnedVehicles is { Count: > 0 } ? incoming.OwnedVehicles : rec.Stats.OwnedVehicles) ?? new List<string>(),
            };
            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? SetMoney(string playerId, long cash, long bank)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            rec.Stats.Money = Math.Max(0, cash);
            rec.Stats.Bank = Math.Max(0, bank);
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? AdjustMoney(string playerId, long cashDelta, long bankDelta)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            rec.Stats.Money = Math.Max(0, rec.Stats.Money + cashDelta);
            rec.Stats.Bank = Math.Max(0, rec.Stats.Bank + bankDelta);
            SaveUnlocked();
            return Clone(rec);
        }
    }

    /// <summary>For the scripts. Giving goes to the cash; taking uses the cash and then the bank, and takes nothing when there is not enough.</summary>
    public bool TryMoveMoney(string playerId, long amount)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return false;
            long cash = Math.Max(0, rec.Stats.Money), bank = Math.Max(0, rec.Stats.Bank);
            if (amount < 0 && cash + bank < -amount) return false;
            long fromCash = amount < 0 ? Math.Min(cash, -amount) : 0;
            rec.Stats.Money = amount < 0 ? cash - fromCash : cash + amount;
            rec.Stats.Bank = amount < 0 ? bank - (-amount - fromCash) : bank;
            SaveUnlocked();
            return true;
        }
    }

    public PlayerRecord? SetCharacterModel(string playerId, string model)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            rec.CharacterModel = (model ?? string.Empty).Trim();
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? MergeLiveSync(string playerId, long? cash, int health, double x, double y, double z)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            rec.Stats.OwnedVehicles ??= new List<string>();
            rec.Stats.Inventory ??= new List<InventoryItem>();
            // Server-authoritative economy: ignore client-supplied cash/inventory/vehicles here;
            // only economy endpoints (/api/economy/buy, /bank) and server admin actions mutate wealth.
            if (health > 0) rec.Stats.Health = Math.Clamp(health, 1, 1000);
            if (!double.IsNaN(x) && !double.IsInfinity(x) &&
                !double.IsNaN(y) && !double.IsInfinity(y) &&
                !double.IsNaN(z) && !double.IsInfinity(z) &&
                Math.Abs(x) <= 25_000 && Math.Abs(y) <= 25_000 && Math.Abs(z) <= 5_000)
            {
                rec.Stats.PosX = Math.Round(x, 2);
                rec.Stats.PosY = Math.Round(y, 2);
                rec.Stats.PosZ = Math.Round(z, 2);
            }
            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public (bool Ok, string Code, bool AlreadyOwned, PlayerRecord? Record) TryPurchase(
        string playerId,
        string itemId,
        string itemName,
        long price,
        bool isVehicle)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec))
                return (false, "player_not_found", false, null);

            rec.Stats.OwnedVehicles ??= new List<string>();
            rec.Stats.Inventory ??= new List<InventoryItem>();
            string cleanId = itemId.Trim();

            if (isVehicle && rec.Stats.OwnedVehicles.Contains(cleanId, StringComparer.OrdinalIgnoreCase))
                return (true, "owned", true, Clone(rec));

            long cost = Math.Max(0, price);
            long totalFunds = Math.Max(0, rec.Stats.Money) + Math.Max(0, rec.Stats.Bank);
            if (totalFunds < cost)
                return (false, "insufficient_funds", false, Clone(rec));

            long takeCash = Math.Min(Math.Max(0, rec.Stats.Money), cost);
            rec.Stats.Money = Math.Max(0, rec.Stats.Money - takeCash);
            long rem = cost - takeCash;
            if (rem > 0)
                rec.Stats.Bank = Math.Max(0, rec.Stats.Bank - rem);

            if (isVehicle)
            {
                rec.Stats.OwnedVehicles.Add(cleanId.ToLowerInvariant());
            }
            else
            {
                InventoryItem? existing = rec.Stats.Inventory.FirstOrDefault(
                    i => i.ItemId.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                    existing.Quantity++;
                else
                    rec.Stats.Inventory.Add(new InventoryItem { ItemId = cleanId, Name = itemName, Quantity = 1 });
            }

            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return (true, "purchased", false, Clone(rec));
        }
    }

    public (bool Ok, string Code, PlayerRecord? Record) TransferBank(string playerId, long amount, bool isDeposit)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec))
                return (false, "player_not_found", null);
            if (amount <= 0)
                return (false, "invalid_amount", Clone(rec));

            if (isDeposit)
            {
                if (rec.Stats.Money < amount)
                    return (false, "insufficient_funds", Clone(rec));
                rec.Stats.Money -= amount;
                rec.Stats.Bank += amount;
            }
            else
            {
                if (rec.Stats.Bank < amount)
                    return (false, "insufficient_funds", Clone(rec));
                rec.Stats.Bank -= amount;
                rec.Stats.Money += amount;
            }

            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return (true, isDeposit ? "deposited" : "withdrawn", Clone(rec));
        }
    }

    public PlayerRecord? SetPosition(string playerId, double x, double y, double z)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            rec.Stats.PosX = x;
            rec.Stats.PosY = y;
            rec.Stats.PosZ = z;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? GiveItem(string playerId, string itemId, string name, int quantity)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return null;
            string cleanId = string.IsNullOrWhiteSpace(itemId) ? name.Trim().ToLowerInvariant().Replace(' ', '_') : itemId.Trim();
            InventoryItem? existing = rec.Stats.Inventory.FirstOrDefault(i => i.ItemId.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                existing.Quantity = Math.Max(1, existing.Quantity + quantity);
            else
                rec.Stats.Inventory.Add(new InventoryItem { ItemId = cleanId, Name = string.IsNullOrWhiteSpace(name) ? cleanId : name.Trim(), Quantity = Math.Max(1, quantity) });
            SaveUnlocked();
            return Clone(rec);
        }
    }

    private void LoadUnlocked()
    {
        _players.Clear();
        try
        {
            if (!File.Exists(_filePath)) return;
            List<PlayerRecord>? list = JsonSerializer.Deserialize<List<PlayerRecord>>(File.ReadAllText(_filePath), JsonOptions);
            if (list is null) return;
            foreach (PlayerRecord p in list)
            {
                if (!string.IsNullOrWhiteSpace(p.PlayerId))
                {
                    p.IdentityKeyHex ??= "";
                    p.Appearance ??= new CharacterAppearance();
                    p.CharacterSlots ??= new List<SavedCharacterSlot>();
                    _players[p.PlayerId] = p;
                }
            }
        }
        catch
        {
            // Keep empty dictionary if corrupt.
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_players.Values.ToList(), JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }

    private static PlayerRecord Clone(PlayerRecord src) =>
        JsonSerializer.Deserialize<PlayerRecord>(JsonSerializer.Serialize(src, JsonOptions), JsonOptions) ?? src;
}
