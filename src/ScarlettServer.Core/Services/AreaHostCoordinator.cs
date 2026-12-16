using System.Globalization;
using System.Text;

namespace ScarlettServer.Services;

public sealed record AreaPeerSample(
    string PlayerId,
    double X,
    double Y,
    double Z,
    DateTimeOffset LastSeenUtc,
    int BucketId = 0,
    double LatencyMs = 0.0);

public sealed record AreaHostAssignment(
    string PlayerId,
    bool IsHost,
    string HostPlayerId,
    int FollowerCount,
    int Epoch);

/// <summary>
/// Deterministic proximity-cluster Area Host coordinator (ScarlettSync Phase 3).
/// The Area Host is only the holder of the ambient spawn permit; it does not own
/// entities and never changes because a player enters a vehicle or changes seat.
/// Uses 160 m join / 220 m leave hysteresis and a sustained-latency failover so
/// the spawner stays stable while clusters merge or players roam near boundaries.
/// </summary>
public sealed class AreaHostCoordinator
{
    public const double JoinRadiusMeters = 160.0;
    public const double LeaveRadiusMeters = 220.0;
    public const double PeerStaleSeconds = 8.0;
    public const double HostLatencySoftLimitMs = 250.0;
    public const double HostLatencyHardLimitMs = 350.0;
    public const double HostLatencyImprovementMs = 80.0;
    public const double HostLatencyHoldSeconds = 3.0;

    private const double JoinRadiusSq = JoinRadiusMeters * JoinRadiusMeters;
    private const double LeaveRadiusSq = LeaveRadiusMeters * LeaveRadiusMeters;

    private readonly object _gate = new();
    private readonly Dictionary<string, string> _previousHostByPlayer = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _latencySevereSince = new(StringComparer.Ordinal);
    private Dictionary<string, AreaHostAssignment> _latest = new(StringComparer.Ordinal);
    private int _epoch = 1;

    public int CurrentEpoch
    {
        get { lock (_gate) return _epoch; }
    }

    public static bool IsBotPlayerId(string? playerId) =>
        !string.IsNullOrWhiteSpace(playerId) &&
        playerId.StartsWith("scarlett-bot", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, AreaHostAssignment> Evaluate(
        IReadOnlyList<AreaPeerSample> peers,
        DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            List<AreaPeerSample> active = peers
                .Where(p =>
                    !string.IsNullOrWhiteSpace(p.PlayerId) &&
                    !IsBotPlayerId(p.PlayerId) &&
                    double.IsFinite(p.X) &&
                    double.IsFinite(p.Y) &&
                    double.IsFinite(p.Z) &&
                    (nowUtc - p.LastSeenUtc).TotalSeconds <= PeerStaleSeconds)
                .OrderBy(p => p.PlayerId, StringComparer.Ordinal)
                .ToList();

            int n = active.Count;
            if (n == 0)
            {
                if (_previousHostByPlayer.Count > 0)
                    _epoch++;
                _previousHostByPlayer.Clear();
                _latencySevereSince.Clear();
                _latest = new Dictionary<string, AreaHostAssignment>(StringComparer.Ordinal);
                return _latest;
            }

            UpdateLatencyState(active, nowUtc);

            bool[] visited = new bool[n];
            var nextHostMap = new Dictionary<string, string>(n, StringComparer.Ordinal);
            var followerCounts = new Dictionary<string, int>(n, StringComparer.Ordinal);

            for (int i = 0; i < n; i++)
            {
                if (visited[i]) continue;
                var component = new List<int> { i };
                visited[i] = true;

                for (int q = 0; q < component.Count; q++)
                {
                    int cur = component[q];
                    AreaPeerSample a = active[cur];
                    for (int j = 0; j < n; j++)
                    {
                        if (visited[j]) continue;
                        if (AreConnected(a, active[j]))
                        {
                            visited[j] = true;
                            component.Add(j);
                        }
                    }
                }

                string chosenHost = ChooseComponentHost(active, component, nowUtc);
                int followers = Math.Max(0, component.Count - 1);
                followerCounts[chosenHost] = followers;
                foreach (int idx in component)
                    nextHostMap[active[idx].PlayerId] = chosenHost;
            }

            bool changed = nextHostMap.Count != _previousHostByPlayer.Count;
            if (!changed)
            {
                foreach (var kv in nextHostMap)
                {
                    if (!_previousHostByPlayer.TryGetValue(kv.Key, out string? prev) ||
                        !string.Equals(prev, kv.Value, StringComparison.Ordinal))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (changed)
                _epoch++;

            _previousHostByPlayer.Clear();
            foreach (var kv in nextHostMap)
                _previousHostByPlayer[kv.Key] = kv.Value;

            var result = new Dictionary<string, AreaHostAssignment>(n, StringComparer.Ordinal);
            foreach (AreaPeerSample p in active)
            {
                string hostId = nextHostMap[p.PlayerId];
                bool isHost = string.Equals(p.PlayerId, hostId, StringComparison.Ordinal);
                int count = isHost && followerCounts.TryGetValue(hostId, out int c) ? c : 0;
                result[p.PlayerId] = new AreaHostAssignment(p.PlayerId, isHost, hostId, count, _epoch);
            }

            _latest = result;
            return result;
        }
    }

    public bool TryGetAssignment(string? playerId, out AreaHostAssignment assignment)
    {
        assignment = default!;
        if (string.IsNullOrWhiteSpace(playerId))
            return false;
        lock (_gate)
            return _latest.TryGetValue(playerId.Trim(), out assignment!);
    }

    public IReadOnlyList<string> GetFollowersOf(string? hostPlayerId)
    {
        if (string.IsNullOrWhiteSpace(hostPlayerId))
            return Array.Empty<string>();
        lock (_gate)
        {
            string h = hostPlayerId.Trim();
            return _latest.Values
                .Where(a => !a.IsHost && string.Equals(a.HostPlayerId, h, StringComparison.Ordinal))
                .Select(a => a.PlayerId)
                .ToList();
        }
    }

    public (int ClusterCount, int PeerCount, int Epoch) GetClusterStats()
    {
        lock (_gate)
        {
            int clusters = _latest.Values.Count(a => a.IsHost);
            return (clusters, _latest.Count, _epoch);
        }
    }

    public string FormatSummary()
    {
        lock (_gate)
        {
            if (_latest.Count == 0)
                return $"AreaHost: 0 peers (epoch {_epoch})";

            var groups = _latest.Values
                .GroupBy(a => a.HostPlayerId, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal);
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"AreaHost epoch={_epoch}: ");
            bool first = true;
            foreach (var g in groups)
            {
                if (!first) sb.Append(" | ");
                first = false;
                int followers = g.Count(x => !x.IsHost);
                sb.Append(CultureInfo.InvariantCulture, $"Host {g.Key} (+{followers})");
            }
            return sb.ToString();
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _previousHostByPlayer.Clear();
            _latencySevereSince.Clear();
            _latest = new Dictionary<string, AreaHostAssignment>(StringComparer.Ordinal);
            _epoch = 1;
        }
    }

    private bool AreConnected(AreaPeerSample a, AreaPeerSample b)
    {
        if (a.BucketId != b.BucketId)
            return false;
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        double dz = a.Z - b.Z;
        double distSq = dx * dx + dy * dy + dz * dz;
        if (distSq <= JoinRadiusSq)
            return true;
        if (distSq > LeaveRadiusSq)
            return false;

        return _previousHostByPlayer.TryGetValue(a.PlayerId, out string? hostA) &&
               _previousHostByPlayer.TryGetValue(b.PlayerId, out string? hostB) &&
               string.Equals(hostA, hostB, StringComparison.Ordinal);
    }

    private void UpdateLatencyState(List<AreaPeerSample> active, DateTimeOffset nowUtc)
    {
        var activeIds = new HashSet<string>(active.Count, StringComparer.Ordinal);
        foreach (AreaPeerSample p in active)
        {
            activeIds.Add(p.PlayerId);
            if (p.LatencyMs >= HostLatencyHardLimitMs)
            {
                _latencySevereSince.TryAdd(p.PlayerId, nowUtc);
            }
            else if (p.LatencyMs < HostLatencySoftLimitMs)
            {
                _latencySevereSince.Remove(p.PlayerId);
            }
        }

        foreach (string id in _latencySevereSince.Keys.Where(id => !activeIds.Contains(id)).ToList())
            _latencySevereSince.Remove(id);
    }

    private bool IsLatencyStable(string playerId, DateTimeOffset nowUtc)
    {
        if (!_latencySevereSince.TryGetValue(playerId, out DateTimeOffset since))
            return true;
        return (nowUtc - since).TotalSeconds < HostLatencyHoldSeconds;
    }

    private string ChooseComponentHost(List<AreaPeerSample> active, List<int> component, DateTimeOffset nowUtc)
    {
        if (component.Count == 1)
            return active[component[0]].PlayerId;

        var memberIds = component.Select(i => active[i].PlayerId).ToHashSet(StringComparer.Ordinal);
        var prevSupport = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (int idx in component)
        {
            string memberId = active[idx].PlayerId;
            if (_previousHostByPlayer.TryGetValue(memberId, out string? previousHost) &&
                memberIds.Contains(previousHost))
            {
                prevSupport[previousHost] = prevSupport.GetValueOrDefault(previousHost) + 1;
            }
        }

        AreaPeerSample previous = default!;
        bool hasPrevious = false;
        if (prevSupport.Count > 0)
        {
            string previousHostId = prevSupport
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .First().Key;
            previous = active.First(p => string.Equals(p.PlayerId, previousHostId, StringComparison.Ordinal));
            hasPrevious = true;
            if (IsLatencyStable(previous.PlayerId, nowUtc))
                return previous.PlayerId;
        }

        AreaPeerSample best = component
            .Select(i => active[i])
            .OrderBy(p => p.LatencyMs)
            .ThenByDescending(p => prevSupport.GetValueOrDefault(p.PlayerId))
            .ThenBy(p => p.PlayerId, StringComparer.Ordinal)
            .First();

        // A host that has been severely lagged for the hold window yields only if
        // another peer is clearly better. Otherwise it stays to avoid churn.
        if (hasPrevious)
        {
            if (best.PlayerId == previous.PlayerId ||
                best.LatencyMs > HostLatencySoftLimitMs ||
                best.LatencyMs + HostLatencyImprovementMs >= previous.LatencyMs)
            {
                return previous.PlayerId;
            }
        }

        return best.PlayerId;
    }
}
