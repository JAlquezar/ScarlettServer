using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record RulesAcceptanceRecord(
    string PlayerId,
    string RulesVersion,
    DateTimeOffset AcceptedUtc);

/// <summary>
/// Tracks versioned SHA-256 interactive rules acceptance per player across restarts.
/// </summary>
public sealed class RulesGateService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private Dictionary<string, RulesAcceptanceRecord> _records = new(StringComparer.OrdinalIgnoreCase);

    public RulesGateService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public static string ComputeRulesVersion(string? rulesText)
    {
        string normalized = (rulesText ?? string.Empty).Replace("\r\n", "\n").Trim();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }

    public bool IsAccepted(string playerId, string? rulesText)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return false;
        string ver = ComputeRulesVersion(rulesText);
        lock (_gate)
        {
            return _records.TryGetValue(playerId.Trim(), out RulesAcceptanceRecord? rec)
                && string.Equals(rec.RulesVersion, ver, StringComparison.OrdinalIgnoreCase);
        }
    }

    public RulesAcceptanceRecord RecordAcceptance(string playerId, string rulesVersion)
    {
        string cleanId = playerId.Trim();
        string cleanVer = rulesVersion.Trim().ToLowerInvariant();
        var rec = new RulesAcceptanceRecord(cleanId, cleanVer, DateTimeOffset.UtcNow);
        lock (_gate)
        {
            _records[cleanId] = rec;
            SaveUnlocked();
        }
        return rec;
    }

    public int AcceptedCount
    {
        get { lock (_gate) return _records.Count; }
    }

    public void Load()
    {
        lock (_gate)
        {
            _records.Clear();
            try
            {
                if (!File.Exists(_filePath)) return;
                var list = JsonSerializer.Deserialize<List<RulesAcceptanceRecord>>(File.ReadAllText(_filePath), JsonOptions);
                if (list is null) return;
                foreach (var r in list)
                {
                    if (!string.IsNullOrWhiteSpace(r.PlayerId))
                        _records[r.PlayerId] = r;
                }
            }
            catch
            {
                // Start clean if file is corrupt.
            }
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_records.Values.ToList(), JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }
}
