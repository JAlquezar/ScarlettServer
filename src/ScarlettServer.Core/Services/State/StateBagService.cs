using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.State;

public sealed record StateBagEntry(
    string BagName,
    string Key,
    string ValueJson,
    bool Replicated,
    long Version,
    long UpdatedMs);

/// <summary>
/// Scoped replicated key-value bags (global, player:&lt;id&gt;, entity:&lt;netId&gt;) with monotonic
/// version counters, change event stream, and SQLite/JSON persistence.
/// </summary>
public sealed class StateBagService
{
    private readonly object _gate = new();
    private readonly StructuredStorageService _storage;
    private readonly Dictionary<string, Dictionary<string, StateBagEntry>> _bags = new(StringComparer.OrdinalIgnoreCase);

    public event Action<StateBagEntry>? BagChanged;

    public StateBagService(StructuredStorageService storage)
    {
        _storage = storage;
        ReloadFromStorage();
    }

    public void ReloadFromStorage()
    {
        var loaded = _storage.LoadAllStateBags();
        lock (_gate)
        {
            _bags.Clear();
            foreach (StructuredBagRow row in loaded)
            {
                if (!_bags.TryGetValue(row.BagName, out var dict))
                {
                    dict = new Dictionary<string, StateBagEntry>(StringComparer.OrdinalIgnoreCase);
                    _bags[row.BagName] = dict;
                }
                dict[row.Key] = new StateBagEntry(row.BagName, row.Key, row.ValueJson, row.Replicated, row.Version, row.UpdatedMs);
            }
        }
    }

    public StateBagEntry Set(string bagName, string key, string valueJson, bool replicated = true, bool persist = true)
    {
        string bag = string.IsNullOrWhiteSpace(bagName) ? "global" : bagName.Trim();
        string k = key.Trim();
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        StateBagEntry entry;

        lock (_gate)
        {
            if (!_bags.TryGetValue(bag, out var dict))
            {
                dict = new Dictionary<string, StateBagEntry>(StringComparer.OrdinalIgnoreCase);
                _bags[bag] = dict;
            }
            long nextVer = dict.TryGetValue(k, out StateBagEntry? cur) ? cur.Version + 1 : 1;
            entry = new StateBagEntry(bag, k, valueJson ?? "null", replicated, nextVer, nowMs);
            dict[k] = entry;
        }

        if (persist)
            _storage.UpsertStateBag(new StructuredBagRow(entry.BagName, entry.Key, entry.ValueJson, entry.Replicated, entry.Version, entry.UpdatedMs));

        BagChanged?.Invoke(entry);
        return entry;
    }

    public StateBagEntry? Get(string bagName, string key)
    {
        lock (_gate)
        {
            if (_bags.TryGetValue(bagName.Trim(), out var dict) && dict.TryGetValue(key.Trim(), out StateBagEntry? entry))
                return entry;
            return null;
        }
    }

    public IReadOnlyList<StateBagEntry> GetBag(string bagName, bool replicatedOnly = false)
    {
        lock (_gate)
        {
            if (!_bags.TryGetValue(bagName.Trim(), out var dict))
                return Array.Empty<StateBagEntry>();
            return dict.Values
                .Where(e => !replicatedOnly || e.Replicated)
                .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public IReadOnlyList<string> ListBagNames()
    {
        lock (_gate) return _bags.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
