using System.Collections.Concurrent;

namespace ScarlettServer.Services;

public sealed class QueueEntry
{
    public string PlayerId { get; init; } = "";
    public string Username { get; set; } = "Player";
    public string Role { get; set; } = "player";
    public int Priority { get; set; }
    public DateTimeOffset EnqueuedUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Handles sliding-window IP rate-limiting on <c>/api/join</c> and role-prioritized
/// waiting queues when a server reaches <c>MaxPlayers</c>.
/// </summary>
public sealed class QueueAndRateLimiter
{
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _ipHits = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, QueueEntry> _queue = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _rateGate = new();
    private readonly object _queueGate = new();

    public int QueueCount
    {
        get
        {
            lock (_queueGate)
            {
                PruneQueueUnlocked();
                return _queue.Count;
            }
        }
    }

    public (bool Allowed, int RetryAfterSeconds) TryConsumeJoinAttempt(string ip, int maxPerMinute)
    {
        if (maxPerMinute <= 0 || string.IsNullOrWhiteSpace(ip))
            return (true, 0);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        DateTimeOffset cutoff = now.AddMinutes(-1);
        Queue<DateTimeOffset> hits = _ipHits.GetOrAdd(ip.Trim(), _ => new Queue<DateTimeOffset>());

        lock (_rateGate)
        {
            while (hits.Count > 0 && hits.Peek() < cutoff)
                hits.Dequeue();

            if (hits.Count >= maxPerMinute)
            {
                DateTimeOffset oldest = hits.Peek();
                int retryAfter = Math.Max(1, (int)Math.Ceiling((oldest.AddMinutes(1) - now).TotalSeconds));
                return (false, retryAfter);
            }

            hits.Enqueue(now);
            return (true, 0);
        }
    }

    public (int Position, int Total) EnqueueOrRefresh(string playerId, string username, string role)
    {
        string id = playerId.Trim();
        string normRole = AccessControlService.NormalizeRole(role);
        int priority = AccessControlService.RolePriority(normRole);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        lock (_queueGate)
        {
            PruneQueueUnlocked();

            if (_queue.TryGetValue(id, out QueueEntry? existing))
            {
                existing.Username = username;
                existing.Role = normRole;
                existing.Priority = priority;
                existing.LastSeenUtc = now;
            }
            else
            {
                _queue[id] = new QueueEntry
                {
                    PlayerId = id,
                    Username = username,
                    Role = normRole,
                    Priority = priority,
                    EnqueuedUtc = now,
                    LastSeenUtc = now,
                };
            }

            List<QueueEntry> ordered = OrderedUnlocked();
            int idx = ordered.FindIndex(q => q.PlayerId.Equals(id, StringComparison.OrdinalIgnoreCase));
            return (idx >= 0 ? idx + 1 : ordered.Count, ordered.Count);
        }
    }

    public void Remove(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return;
        lock (_queueGate)
            _queue.TryRemove(playerId.Trim(), out _);
    }

    public void ClearQueue()
    {
        lock (_queueGate) _queue.Clear();
    }

    public IReadOnlyList<QueueEntry> Snapshot()
    {
        lock (_queueGate)
        {
            PruneQueueUnlocked();
            return OrderedUnlocked();
        }
    }

    private List<QueueEntry> OrderedUnlocked() =>
        _queue.Values
            .OrderByDescending(q => q.Priority)
            .ThenBy(q => q.EnqueuedUtc)
            .ToList();

    private void PruneQueueUnlocked()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddMinutes(-2);
        foreach (var kv in _queue)
        {
            if (kv.Value.LastSeenUtc < cutoff)
                _queue.TryRemove(kv.Key, out _);
        }
    }
}
