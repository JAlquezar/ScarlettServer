namespace ScarlettServer.Services.Scripting;

public sealed record EventRatePolicy(
    double MaxPerSecond = 20.0,
    int BurstCapacity = 40,
    int MaxPayloadBytes = EventRateLimiter.MaxEventBytes);

public sealed record EventRateDecision(
    bool Allowed,
    string Reason,
    int RetryAfterMs,
    long TotalRejected);

/// <summary>
/// Clean-room Apache-2.0 sliding token-bucket and payload-size guard protecting client->server
/// scripted events from floods without porting external GPL/LGPL rate-limiter implementations.
/// </summary>
public sealed class EventRateLimiter
{
    /// <summary>The biggest event of a client. The game checks the same number before sending: kMaxClientEvent in ScriptWorld.h.</summary>
    public const int MaxEventBytes = 60 << 10;

    private sealed class BucketState
    {
        public double Tokens;
        public long LastRefillMs;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, EventRatePolicy> _policies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BucketState> _buckets = new(StringComparer.OrdinalIgnoreCase);

    public EventRatePolicy DefaultPolicy { get; private set; } = new();
    public long TotalAllowed { get; private set; }
    public long TotalRejected { get; private set; }

    public void ConfigureEvent(string eventName, EventRatePolicy policy)
    {
        if (string.IsNullOrWhiteSpace(eventName)) return;
        lock (_gate)
            _policies[eventName.Trim()] = policy;
    }

    /// <summary>The event goes back to the limit of all of them.</summary>
    public void ForgetEvent(string eventName)
    {
        lock (_gate) _policies.Remove(eventName.Trim());
    }

    public EventRateDecision TryConsume(string playerId, string eventName, int payloadBytes, long nowMs)
    {
        string pid = string.IsNullOrWhiteSpace(playerId) ? "anon" : playerId.Trim();
        string ev = string.IsNullOrWhiteSpace(eventName) ? "*" : eventName.Trim();

        lock (_gate)
        {
            EventRatePolicy policy = _policies.TryGetValue(ev, out EventRatePolicy? custom) ? custom : DefaultPolicy;
            if (payloadBytes < 0 || payloadBytes > policy.MaxPayloadBytes)
            {
                TotalRejected++;
                return new EventRateDecision(false, "payload_too_large", 1000, TotalRejected);
            }

            string key = $"{pid}\n{ev}";
            if (!_buckets.TryGetValue(key, out BucketState? b))
            {
                b = new BucketState { Tokens = policy.BurstCapacity, LastRefillMs = nowMs };
                _buckets[key] = b;
            }

            if (nowMs > b.LastRefillMs)
            {
                double elapsedSec = (nowMs - b.LastRefillMs) / 1000.0;
                b.Tokens = Math.Min(policy.BurstCapacity, b.Tokens + elapsedSec * policy.MaxPerSecond);
                b.LastRefillMs = nowMs;
            }

            if (b.Tokens < 1.0)
            {
                TotalRejected++;
                int waitMs = policy.MaxPerSecond > 0
                    ? Math.Clamp((int)Math.Ceiling(((1.0 - b.Tokens) / policy.MaxPerSecond) * 1000.0), 10, 60_000)
                    : 1000;
                return new EventRateDecision(false, "rate_limit_exceeded", waitMs, TotalRejected);
            }

            b.Tokens -= 1.0;
            TotalAllowed++;
            return new EventRateDecision(true, "ok", 0, TotalRejected);
        }
    }

    public void RemovePlayer(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        string prefix = playerId.Trim() + "\n";
        lock (_gate)
        {
            foreach (string k in _buckets.Keys.Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
                _buckets.Remove(k);
        }
    }
}
