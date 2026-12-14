namespace ScarlettServer.Services.Security;

public readonly record struct PoseSample(
    double X,
    double Y,
    double Z,
    int BucketId,
    long TimestampMs);

/// <summary>
/// Per-player pose ring buffer allowing server-side lag compensation (rewinding victim
/// coordinates by attacker one-way RTT up to MaxRewindMs = 350 ms) during HIT validation.
/// </summary>
public sealed class LagCompensationService
{
    public const int DefaultHistoryCapacity = 40;
    public const int MaxRewindMs = 350;

    private readonly object _gate = new();
    private readonly Dictionary<string, List<PoseSample>> _history = new(StringComparer.OrdinalIgnoreCase);

    public int TrackedPlayers
    {
        get { lock (_gate) return _history.Count; }
    }

    public void RecordPose(string playerId, double x, double y, double z, int bucketId, long timestampMs)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        string id = playerId.Trim();

        lock (_gate)
        {
            if (!_history.TryGetValue(id, out List<PoseSample>? list))
            {
                list = new List<PoseSample>(DefaultHistoryCapacity);
                _history[id] = list;
            }

            if (list.Count > 0 && timestampMs < list[^1].TimestampMs)
                return;

            list.Add(new PoseSample(x, y, z, bucketId, timestampMs));
            if (list.Count > DefaultHistoryCapacity)
                list.RemoveAt(0);
        }
    }

    public bool TryRewindPose(string playerId, long targetTimestampMs, out PoseSample rewound)
    {
        rewound = default;
        if (string.IsNullOrWhiteSpace(playerId)) return false;

        lock (_gate)
        {
            if (!_history.TryGetValue(playerId.Trim(), out List<PoseSample>? list) || list.Count == 0)
                return false;

            long latestMs = list[^1].TimestampMs;
            long minAllowedMs = latestMs - MaxRewindMs;
            long clampedTarget = Math.Clamp(targetTimestampMs, minAllowedMs, latestMs);

            if (clampedTarget <= list[0].TimestampMs)
            {
                rewound = list[0];
                return true;
            }
            if (clampedTarget >= latestMs)
            {
                rewound = list[^1];
                return true;
            }

            for (int i = list.Count - 2; i >= 0; i--)
            {
                PoseSample a = list[i];
                PoseSample b = list[i + 1];
                if (a.TimestampMs <= clampedTarget && clampedTarget <= b.TimestampMs)
                {
                    if (a.BucketId != b.BucketId)
                    {
                        rewound = b;
                        return true;
                    }
                    long span = Math.Max(1L, b.TimestampMs - a.TimestampMs);
                    double t = (double)(clampedTarget - a.TimestampMs) / span;
                    rewound = new PoseSample(
                        a.X + (b.X - a.X) * t,
                        a.Y + (b.Y - a.Y) * t,
                        a.Z + (b.Z - a.Z) * t,
                        b.BucketId,
                        clampedTarget);
                    return true;
                }
            }

            rewound = list[^1];
            return true;
        }
    }

    public bool ValidateHitRange(
        string attackerId,
        string victimId,
        long nowMs,
        int attackerRttMs,
        double maxRangeMeters,
        out double effectiveDistanceMeters)
    {
        effectiveDistanceMeters = 0;
        int rewindMs = Math.Clamp(attackerRttMs / 2, 0, MaxRewindMs);
        long evalTimeMs = nowMs - rewindMs;

        lock (_gate)
        {
            if (!_history.TryGetValue(attackerId.Trim(), out List<PoseSample>? attList) || attList.Count == 0)
                return true; // Fallback if no pose history yet
            PoseSample att = attList[^1];

            if (!TryRewindUnlocked(victimId, evalTimeMs, out PoseSample vic))
                return true;

            if (att.BucketId != vic.BucketId)
                return false;

            double dx = att.X - vic.X, dy = att.Y - vic.Y, dz = att.Z - vic.Z;
            effectiveDistanceMeters = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return effectiveDistanceMeters <= maxRangeMeters;
        }
    }

    public void RemovePlayer(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        lock (_gate) _history.Remove(playerId.Trim());
    }

    private bool TryRewindUnlocked(string playerId, long targetTimestampMs, out PoseSample rewound)
    {
        rewound = default;
        if (!_history.TryGetValue(playerId.Trim(), out List<PoseSample>? list) || list.Count == 0)
            return false;

        long latestMs = list[^1].TimestampMs;
        long clamped = Math.Clamp(targetTimestampMs, latestMs - MaxRewindMs, latestMs);
        if (clamped <= list[0].TimestampMs) { rewound = list[0]; return true; }
        if (clamped >= latestMs) { rewound = list[^1]; return true; }

        for (int i = list.Count - 2; i >= 0; i--)
        {
            PoseSample a = list[i], b = list[i + 1];
            if (a.TimestampMs <= clamped && clamped <= b.TimestampMs)
            {
                long span = Math.Max(1L, b.TimestampMs - a.TimestampMs);
                double t = (double)(clamped - a.TimestampMs) / span;
                rewound = new PoseSample(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t, b.BucketId, clamped);
                return true;
            }
        }
        rewound = list[^1];
        return true;
    }
}
