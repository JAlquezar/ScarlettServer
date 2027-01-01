namespace ScarlettServer.Services.Net;

/// <summary>What a script changes of who sees what: the instance of an entity, how far it is seen from and who watches somebody else.</summary>
public sealed partial class EntityRegistry
{
    /// <summary>Farther than this no game has the ground loaded.</summary>
    private const double MostSight = 2000, SightExit = 50;

    /// <summary>The whole group: a vehicle does not leave its pedestrians or its trailer behind. The next pass tells each game.</summary>
    public bool SetBucket(uint netId, int bucket)
    {
        lock (_gate)
        {
            if (!_entities.TryGetValue(netId, out Entity? e)) return false;
            while (e.Parent != 0 && _entities.TryGetValue(e.Parent, out Entity? up)) e = up;
            foreach (Entity member in GroupOf(e)) member.Bucket = bucket;
            return true;
        }
    }

    /// <summary>At once, and not with their next movement: a car that goes with its driver would be without an owner for a moment.</summary>
    public bool MovePeer(string playerId, int bucket)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(playerId, out Peer? p)) return false;
            if (p.Bucket != bucket) MoveTo(p, bucket);
            return true;
        }
    }

    public void SetEntitySight(uint netId, double meters) { lock (_gate) if (_entities.TryGetValue(netId, out Entity? e)) e.SeenFrom = Sight(meters); }
    public void SetPlayerSight(string playerId, double meters) { lock (_gate) if (_peers.TryGetValue(playerId, out Peer? p)) p.SeesTo = Sight(meters); }
    /// <summary>With null they go back to seeing only what is around them.</summary>
    public void Watch(string playerId, string? watched) { lock (_gate) if (_peers.TryGetValue(playerId, out Peer? p)) p.Watched = watched; }

    private static double Sight(double meters) => double.IsFinite(meters) && meters > 0 ? Math.Min(meters, MostSight) : 0;

    /// <summary>From the player, or from whoever they watch when that one is nearer.</summary>
    private double SeenAt(Entity e, Peer p)
    {
        double own = Distance(e, p);
        return p.Watched is { } id && _peers.TryGetValue(id, out Peer? other) && other.Bucket == p.Bucket ? Math.Min(own, Distance(e, other)) : own;
    }

    /// <summary>
    /// What comes at speed is told earlier, so that it is there when the player arrives; what was passed is forgotten sooner, and
    /// leaves its place. "meters" becomes what it is chosen by.
    /// </summary>
    private bool SeesTraffic(Entity e, Peer p, bool sees, ref double meters)
    {
        if (e.SeenFrom > 0 || p.SeesTo > 0) return meters <= SightOf(e, p, sees);
        double now = meters, soon = meters = SeenSoonAt(e, p);
        if (!sees) return soon <= _opt.AmbientEnterMeters && now <= _opt.AmbientFarMeters;
        return now <= Math.Min(_opt.AmbientUnseenMeters, _opt.AmbientExitMeters)
            || (soon <= _opt.AmbientExitMeters && now <= Math.Max(_opt.AmbientFarMeters, _opt.AmbientExitMeters) + SightExit);
    }

    private double SightOf(Entity e, Peer p, bool sees)
    {
        double set = e.SeenFrom > 0 ? e.SeenFrom : p.SeesTo;
        if (set > 0) return sees ? set + SightExit : set;
        return e.IsAmbient ? (sees ? _opt.AmbientExitMeters : _opt.AmbientEnterMeters) : (sees ? _opt.PlayerExitMeters : _opt.PlayerEnterMeters);
    }
}
