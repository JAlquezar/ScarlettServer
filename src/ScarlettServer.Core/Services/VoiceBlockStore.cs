using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

/// <summary>
/// Thread-safe persistent per-player voice blocklist stored at data/voice_blocks.json.
/// Prevents relayed voice packets (both SNET2 Opus 48 kHz and legacy ADPCM) from blocked senders
/// from reaching the blocking receiver across restarts.
/// </summary>
public sealed class VoiceBlockStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly Dictionary<string, HashSet<string>> _blockedBy = new(StringComparer.OrdinalIgnoreCase);

    public VoiceBlockStore(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public void SetBlocked(string receiverId, string targetId, bool blocked)
    {
        string r = (receiverId ?? string.Empty).Trim();
        string t = (targetId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(r) || string.IsNullOrEmpty(t) || string.Equals(r, t, StringComparison.OrdinalIgnoreCase))
            return;

        lock (_gate)
        {
            if (!_blockedBy.TryGetValue(r, out HashSet<string>? set))
            {
                if (!blocked) return;
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _blockedBy[r] = set;
            }

            bool changed = blocked ? set.Add(t) : set.Remove(t);
            if (!blocked && set.Count == 0)
                _blockedBy.Remove(r);

            if (changed)
                SaveUnlocked();
        }
    }

    public bool IsBlocked(string? receiverId, string? senderId)
    {
        if (string.IsNullOrWhiteSpace(receiverId) || string.IsNullOrWhiteSpace(senderId))
            return false;

        lock (_gate)
        {
            return _blockedBy.TryGetValue(receiverId.Trim(), out HashSet<string>? set)
                && set.Contains(senderId.Trim());
        }
    }

    public IReadOnlyList<string> GetBlockedBy(string receiverId)
    {
        if (string.IsNullOrWhiteSpace(receiverId))
            return Array.Empty<string>();

        lock (_gate)
        {
            return _blockedBy.TryGetValue(receiverId.Trim(), out HashSet<string>? set)
                ? set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
                : Array.Empty<string>();
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            _blockedBy.Clear();
            if (!File.Exists(_filePath)) return;
            try
            {
                var raw = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(_filePath), JsonOptions);
                if (raw is null) return;
                foreach (var kv in raw)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value is null) continue;
                    var set = new HashSet<string>(kv.Value.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
                    if (set.Count > 0) _blockedBy[kv.Key.Trim()] = set;
                }
            }
            catch { /* keep empty on corrupt file */ }
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var dto = _blockedBy.ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(dto, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }
}
