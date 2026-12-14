using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class StaffShiftEntry
{
    public string PlayerId { get; set; } = "";
    public string Role { get; set; } = "mod";
    public string GrantedBy { get; set; } = "System";
    public DateTimeOffset StartedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresUtc { get; set; }
}

public sealed class StaffApprovalRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Reason { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string ReviewedBy { get; set; } = "";
    public string ReviewNote { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedUtc { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new();
}

internal sealed class StaffGovernanceFile
{
    public List<StaffShiftEntry> Shifts { get; set; } = new();
    public List<StaffApprovalRequest> Approvals { get; set; } = new();
}

/// <summary>
/// Optional staff governance ledger tracking temporary time-bounded staff shifts
/// and dual-approval moderation/admin workflows (rejecting self-approval).
/// </summary>
public sealed class StaffGovernanceService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly List<StaffShiftEntry> _shifts = new();
    private readonly List<StaffApprovalRequest> _approvals = new();

    public StaffGovernanceService(string filePath)
    {
        _filePath = filePath;
        Load();
    }

    public StaffShiftEntry StartShift(
        string playerId,
        string role,
        int durationMinutes,
        string grantedBy,
        DateTimeOffset? nowOverride = null)
    {
        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        string cleanId = playerId.Trim();
        string cleanRole = role.Trim().ToLowerInvariant() is "admin" or "mod" or "vip" ? role.Trim().ToLowerInvariant() : "mod";
        int mins = Math.Clamp(durationMinutes, 1, 1440);

        var entry = new StaffShiftEntry
        {
            PlayerId = cleanId,
            Role = cleanRole,
            GrantedBy = string.IsNullOrWhiteSpace(grantedBy) ? "System" : grantedBy.Trim(),
            StartedUtc = now,
            ExpiresUtc = now.AddMinutes(mins),
        };

        lock (_gate)
        {
            _shifts.RemoveAll(s => s.PlayerId.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
            _shifts.Add(entry);
            SaveUnlocked();
        }
        return entry;
    }

    public bool EndShift(string playerId)
    {
        lock (_gate)
        {
            int removed = _shifts.RemoveAll(s => s.PlayerId.Equals(playerId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveUnlocked();
            return removed > 0;
        }
    }

    public string? GetActiveShiftRole(string playerId, DateTimeOffset? nowOverride = null)
    {
        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            int pruned = _shifts.RemoveAll(s => s.ExpiresUtc <= now);
            if (pruned > 0) SaveUnlocked();
            return _shifts.FirstOrDefault(s => s.PlayerId.Equals(playerId.Trim(), StringComparison.OrdinalIgnoreCase))?.Role;
        }
    }

    public IReadOnlyList<StaffShiftEntry> GetActiveShifts(DateTimeOffset? nowOverride = null)
    {
        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            int pruned = _shifts.RemoveAll(s => s.ExpiresUtc <= now);
            if (pruned > 0) SaveUnlocked();
            return _shifts.ToList();
        }
    }

    public StaffApprovalRequest CreateApproval(
        string action,
        string target,
        string reason,
        string requestedBy,
        Dictionary<string, string>? metadata = null)
    {
        var req = new StaffApprovalRequest
        {
            Action = action.Trim().ToLowerInvariant(),
            Target = target.Trim(),
            Reason = reason.Trim(),
            RequestedBy = string.IsNullOrWhiteSpace(requestedBy) ? "staff" : requestedBy.Trim(),
            Metadata = metadata ?? new Dictionary<string, string>(),
        };

        lock (_gate)
        {
            _approvals.Add(req);
            if (_approvals.Count > 200) _approvals.RemoveRange(0, _approvals.Count - 200);
            SaveUnlocked();
        }
        return req;
    }

    public (bool Ok, string Code, StaffApprovalRequest? Request) ResolveApproval(
        string requestId,
        bool approve,
        string reviewerId,
        string note = "",
        bool enforceDistinctReviewer = true)
    {
        string reviewer = string.IsNullOrWhiteSpace(reviewerId) ? "Admin" : reviewerId.Trim();
        lock (_gate)
        {
            StaffApprovalRequest? req = _approvals.FirstOrDefault(a => a.Id.Equals(requestId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (req is null) return (false, "not_found", null);
            if (!string.Equals(req.Status, "pending", StringComparison.OrdinalIgnoreCase))
                return (false, "already_resolved", req);

            if (enforceDistinctReviewer && string.Equals(req.RequestedBy, reviewer, StringComparison.OrdinalIgnoreCase))
                return (false, "self_approval_forbidden", req);

            req.Status = approve ? "approved" : "rejected";
            req.ReviewedBy = reviewer;
            req.ReviewNote = note.Trim();
            req.ResolvedUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return (true, req.Status, req);
        }
    }

    public IReadOnlyList<StaffApprovalRequest> GetApprovals(string? statusFilter = null)
    {
        lock (_gate)
        {
            return _approvals
                .Where(a => string.IsNullOrWhiteSpace(statusFilter) || a.Status.Equals(statusFilter, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.CreatedUtc)
                .ToList();
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            _shifts.Clear();
            _approvals.Clear();
            try
            {
                if (!File.Exists(_filePath)) return;
                StaffGovernanceFile? data = JsonSerializer.Deserialize<StaffGovernanceFile>(File.ReadAllText(_filePath), JsonOptions);
                if (data is null) return;
                _shifts.AddRange(data.Shifts);
                _approvals.AddRange(data.Approvals);
            }
            catch
            {
                // Ignore corrupt governance file.
            }
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new StaffGovernanceFile { Shifts = _shifts, Approvals = _approvals }, JsonOptions));
        File.Move(tmp, _filePath, overwrite: true);
    }
}
