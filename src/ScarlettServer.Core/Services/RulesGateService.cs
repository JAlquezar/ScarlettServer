using System.IO;
using System.Security.Cryptography;
using System.Text;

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
            foreach (RulesAcceptanceRecord r in (DataFile.Read<List<RulesAcceptanceRecord>>(_filePath) ?? []).OfType<RulesAcceptanceRecord>())
            {
                if (!string.IsNullOrWhiteSpace(r.PlayerId))
                    _records[r.PlayerId] = r;
            }
        }
    }

    private void SaveUnlocked() => DataFile.Write(_filePath, _records.Values.ToList());
}
