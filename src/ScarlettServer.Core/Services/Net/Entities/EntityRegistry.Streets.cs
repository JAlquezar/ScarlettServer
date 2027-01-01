namespace ScarlettServer.Services.Net;

/// <summary>A place of a dimension without traffic or without people.</summary>
public readonly record struct StreetArea(int Bucket, double X, double Y, double Z, double Metres, bool NoTraffic, bool NoPeople);

/// <summary>Streets without traffic or people in some dimensions, and the traffic that stopped and does not go on by itself.</summary>
public sealed partial class EntityRegistry
{
    private const double StoodMeters = 4, QueueMeters = 14;
    private const int JamPassMs = 2000, QueueCars = 4;
    /// <summary>More than a red light. One alone may be waiting for something, and where nobody drives any more somebody may come back.</summary>
    private const int QueueMs = 60_000, AloneMs = 120_000, LeftMs = 300_000;

    private readonly HashSet<int> _noTraffic = [], _noPeople = [];
    private StreetArea[] _bare = [];
    private long _nextJamsMs;

    /// <summary>Removes the traffic that got stuck, only where nobody is near.</summary>
    public bool ClearsJams { get; set; }

    /// <summary>What the games make by themselves in that dimension is refused, and what there was goes away. The cars of the players stay.</summary>
    public void SetEmpty(int bucket, bool traffic, bool people)
    {
        lock (_gate)
        {
            if (traffic) _noTraffic.Add(bucket); else _noTraffic.Remove(bucket);
            if (people) _noPeople.Add(bucket); else _noPeople.Remove(bucket);
        }
    }

    /// <summary>The same in some places only. The ones of before no longer count.</summary>
    public void SetEmptyAreas(IEnumerable<StreetArea> areas)
    {
        lock (_gate) _bare = areas.Where(a => a.NoTraffic || a.NoPeople).ToArray();
    }

    /// <summary>Who travels in a car is part of the traffic.</summary>
    private bool IsUnwanted(int bucket, Snet2EntityKind kind, bool seated, double x, double y, double z)
    {
        bool car = kind == Snet2EntityKind.Vehicle || seated;
        if ((car ? _noTraffic : _noPeople).Contains(bucket)) return true;
        foreach (StreetArea a in _bare)
            if (a.Bucket == bucket && (car ? a.NoTraffic : a.NoPeople) && Distance(x, y, z, a.X, a.Y, a.Z) <= a.Metres) return true;
        return false;
    }

    private void EmptyStreets(EntityOutboundBatch batch)
    {
        if (_noTraffic.Count == 0 && _noPeople.Count == 0 && _bare.Length == 0) return;
        foreach (Entity e in _entities.Values.Where(e => e.IsAmbient && !e.IsPursuit && e.Parent == 0 && e.Players.Count == 0 && !Waits(e) && IsUnwanted(e.Bucket, e.Kind, seated: false, e.X, e.Y, e.Z)).ToList())
            if (_entities.ContainsKey(e.NetId)) DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch, "nobody wants it there");
    }

    private void ClearJams(long nowMs, EntityOutboundBatch batch)
    {
        if (!ClearsJams || (nowMs < _nextJamsMs && _nextJamsMs - nowMs <= JamPassMs)) return;
        _nextJamsMs = nowMs + JamPassMs;
        var stood = new List<Entity>();
        foreach (Entity e in _entities.Values)
        {
            if (!e.IsAmbient || e.IsPursuit || e.Kind != Snet2EntityKind.Vehicle || e.IsTrailer || e.Parent != 0) continue;
            e.Drove |= e.PedSeats.ContainsKey(0);
            bool stays = e.StoodSinceMs != 0 && e.Drove && e.Players.Count == 0 && !Waits(e) && nowMs - e.LastPoseMs <= _opt.OwnerSilentMs
                && Distance(e.X, e.Y, e.Z, e.StoodX, e.StoodY, e.StoodZ) <= StoodMeters;
            if (!stays) (e.StoodX, e.StoodY, e.StoodZ, e.StoodSinceMs) = (e.X, e.Y, e.Z, nowMs);
            else if (nowMs - e.StoodSinceMs >= QueueMs) stood.Add(e);
        }
        while (stood.Count > 0)
        {
            List<Entity> queue = TakeQueue(stood);
            // The one that stopped first is what the rest wait for: without it they may go on.
            Entity? first = queue.Where(e => nowMs - e.StoodSinceMs >= (!e.PedSeats.ContainsKey(0) ? LeftMs : queue.Count >= QueueCars ? QueueMs : AloneMs)
                    && !_peers.Values.Any(p => p.Capable && p.Bucket == e.Bucket && Distance(e, p) <= _opt.AmbientUnseenMeters))
                .OrderBy(e => e.StoodSinceMs).ThenBy(e => e.NetId).FirstOrDefault();
            if (first is null) continue;
            DeleteGroup(first, Snet2EntityDespawnReason.AmbientNoScope, batch, queue.Count >= QueueCars ? "a jam" : "stuck");
            _counters.Unstuck++;
        }
    }

    /// <summary>One and all that are one behind another with it.</summary>
    private static List<Entity> TakeQueue(List<Entity> stood)
    {
        var queue = new List<Entity> { stood[^1] };
        stood.RemoveAt(stood.Count - 1);
        for (int i = 0; i < queue.Count; i++)
        {
            Entity at = queue[i];
            List<Entity> close = stood.Where(e => e.Bucket == at.Bucket && Distance(e.X, e.Y, e.Z, at.X, at.Y, at.Z) <= QueueMeters).ToList();
            queue.AddRange(close);
            stood.RemoveAll(close.Contains);
        }
        return queue;
    }
}
