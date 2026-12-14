using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class WhitelistRequestRecord
{
    public string Id { get; set; } = "";
    public string PlayerId { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public string PublicKeyHex { get; set; } = "";
    public string Note { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string ReviewedBy { get; set; } = "";
    public string ReviewReason { get; set; } = "";
    public DateTimeOffset SubmittedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedUtc { get; set; }
}

/// <summary>
/// Thread-safe persistent store of In-Launcher whitelist access requests at data/whitelist_requests.json.
/// </summary>
public sealed class WhitelistRequestService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private List<WhitelistRequestRecord> _requests = new();

    public WhitelistRequestService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public WhitelistRequestRecord SubmitRequest(string playerId, string playerName, string? note, string? publicKeyHex)
    {
        string pid = (playerId ?? string.Empty).Trim();
        string pname = string.IsNullOrWhiteSpace(playerName) ? pid : playerName.Trim();
        string cleanNote = (note ?? string.Empty).Trim();
        if (cleanNote.Length > 280) cleanNote = cleanNote[..280];
        string cleanPub = (publicKeyHex ?? string.Empty).Trim();
        if (cleanPub.Length > 128) cleanPub = cleanPub[..128];

        lock (_gate)
        {
            WhitelistRequestRecord? existingPending = _requests.FirstOrDefault(r =>
                r.PlayerId.Equals(pid, StringComparison.OrdinalIgnoreCase)
                && r.Status.Equals("pending", StringComparison.OrdinalIgnoreCase));

            if (existingPending is not null)
            {
                existingPending.PlayerName = pname;
                existingPending.Note = cleanNote;
                existingPending.PublicKeyHex = cleanPub;
                existingPending.SubmittedUtc = DateTimeOffset.UtcNow;
                SaveUnlocked();
                return Clone(existingPending);
            }

            var created = new WhitelistRequestRecord
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                PlayerId = pid,
                PlayerName = pname,
                PublicKeyHex = cleanPub,
                Note = cleanNote,
                Status = "pending",
                SubmittedUtc = DateTimeOffset.UtcNow,
            };
            _requests.Add(created);
            SaveUnlocked();
            return Clone(created);
        }
    }

    public WhitelistRequestRecord? GetLatestForPlayer(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return null;
        string pid = playerId.Trim();
        lock (_gate)
        {
            WhitelistRequestRecord? found = _requests
                .Where(r => r.PlayerId.Equals(pid, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.SubmittedUtc)
                .FirstOrDefault();
            return found is null ? null : Clone(found);
        }
    }

    public IReadOnlyList<WhitelistRequestRecord> GetAll(string? statusFilter = null)
    {
        lock (_gate)
        {
            IEnumerable<WhitelistRequestRecord> q = _requests;
            if (!string.IsNullOrWhiteSpace(statusFilter))
                q = q.Where(r => r.Status.Equals(statusFilter.Trim(), StringComparison.OrdinalIgnoreCase));
            return q.OrderByDescending(r => r.SubmittedUtc).Select(Clone).ToList();
        }
    }

    public WhitelistRequestRecord? Resolve(string requestId, bool approve, string actor, string? reason)
    {
        if (string.IsNullOrWhiteSpace(requestId)) return null;
        string id = requestId.Trim();
        lock (_gate)
        {
            WhitelistRequestRecord? rec = _requests.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (rec is null) return null;

            rec.Status = approve ? "approved" : "rejected";
            rec.ReviewedBy = string.IsNullOrWhiteSpace(actor) ? "Admin" : actor.Trim();
            rec.ReviewReason = (reason ?? string.Empty).Trim();
            rec.ReviewedUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            _requests.Clear();
            if (!File.Exists(_filePath)) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<List<WhitelistRequestRecord>>(File.ReadAllText(_filePath), JsonOptions);
                if (loaded is not null) _requests.AddRange(loaded);
            }
            catch { /* keep empty on corrupt file */ }
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_requests, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }

    private static WhitelistRequestRecord Clone(WhitelistRequestRecord r) => new()
    {
        Id = r.Id,
        PlayerId = r.PlayerId,
        PlayerName = r.PlayerName,
        PublicKeyHex = r.PublicKeyHex,
        Note = r.Note,
        Status = r.Status,
        ReviewedBy = r.ReviewedBy,
        ReviewReason = r.ReviewReason,
        SubmittedUtc = r.SubmittedUtc,
        ReviewedUtc = r.ReviewedUtc,
    };
}
