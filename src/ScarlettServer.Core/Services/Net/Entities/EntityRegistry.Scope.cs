namespace ScarlettServer.Services.Net;

/// <summary>Periodic work: who sees each entity, within a budget, and what is no longer needed.</summary>
public sealed partial class EntityRegistry
{
    private const int ScopePassMs = 250;
    private const int CellPassMs = 500;
    private long _nextScopeMs;
    private long _nextCellsMs;

    /// <summary>To be called several times per second.</summary>
    public EntityOutboundBatch Tick(long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (_mode == EntityAuthorityMode.Off) return batch;
            if (nowMs >= _nextCellsMs || _nextCellsMs - nowMs > CellPassMs)
            {
                _nextCellsMs = nowMs + CellPassMs;
                UpdateCells(batch);
            }
            if (nowMs >= _nextScopeMs || _nextScopeMs - nowMs > ScopePassMs)
            {
                _nextScopeMs = nowMs + ScopePassMs;
                CheckOwnership(nowMs, batch);
                EmptyStreets(batch);
                ClearJams(nowMs, batch);
                TrimOwners(batch);
                TrimParked(nowMs, batch);
                DropStrayPeds(nowMs, batch);
                foreach (Peer p in _peers.Values)
                    if (p.Capable) UpdateScope(p, nowMs, batch);
            }
            NoteView(nowMs);
        }
        return batch;
    }

    private void UpdateScope(Peer p, long nowMs, EntityOutboundBatch batch)
    {
        var wanted = new HashSet<uint>();
        var inSight = new HashSet<uint>();
        var ambientVehicles = new List<(double Key, Entity Root)>();
        var ambientPeds = new List<(double Key, Entity Root)>();
        int vehicles = 0, peds = 0, ownVehicles = 0, ownPeds = 0, pedRoom = _opt.AmbientPedsPerViewer;

        foreach (Entity e in _entities.Values)
        {
            if (e.Parent != 0 || e.Bucket != p.Bucket) continue;
            bool sees = e.Scope.Contains(p.Id);
            if (Same(e.Owner, p.Id) || p.SeatNetId == e.NetId)
            {
                Want(e);
                continue;
            }
            if (e.BlockedUntil.TryGetValue(p.Id, out long until))
            {
                if (nowMs < until) continue;
                e.BlockedUntil.Remove(p.Id);
            }
            double meters = SeenAt(e, p);
            if (!e.IsAmbient)
            {
                if (meters <= SightOf(e, p, sees)) Want(e);
                continue;
            }
            if (!SeesTraffic(e, p, sees, ref meters)) continue;
            inSight.Add(e.NetId);
            // Whatever is already there counts as closer, so two at the edge do not take turns.
            (e.Kind == Snet2EntityKind.Vehicle ? ambientVehicles : ambientPeds).Add((meters - (sees ? _opt.StickyBonusMeters : 0), e));
        }

        int vehicleRoom = RoomFor(_opt.AmbientVehiclesPerViewer, ownVehicles);
        pedRoom = RoomFor(_opt.AmbientPedsPerViewer, ownPeds);
        foreach ((_, Entity root) in ambientVehicles.OrderBy(c => c.Key).ThenBy(c => c.Root.NetId))
            if (vehicles < vehicleRoom) Want(root);
        foreach ((_, Entity root) in ambientPeds.OrderBy(c => c.Key).ThenBy(c => c.Root.NetId))
            if (peds < pedRoom) Want(root);

        int created = 0;
        foreach (Entity e in _entities.Values)
        {
            bool sees = e.Scope.Contains(p.Id);
            bool want = wanted.Contains(e.NetId);
            if (sees && !want)
            {
                e.Scope.Remove(p.Id);
                e.Ready.Remove(p.Id);
                SendDespawn(e, p.Id, Snet2EntityDespawnReason.ScopeExit, batch);
                Tell(Note("leave", e, p)?.Text("why", inSight.Contains(RootOf(e).NetId) ? "no room for it" : "far"));
            }
            else if (!sees && want && (!e.IsAmbient || created++ < _opt.CreatesPerPass))
            {
                e.Scope.Add(p.Id);
                Show(e, p, batch);
            }
        }

        int RoomFor(int budget, int own) => Math.Max(Math.Min(budget, _opt.AmbientCopiesMin), Math.Min(budget, _opt.AmbientPerGame - own));

        void Want(Entity root)
        {
            foreach (Entity m in GroupOf(root))
            {
                bool mine = Same(m.Owner, p.Id);
                if (m.IsAmbient && m.Kind == Snet2EntityKind.Ped)
                {
                    // Better one more pedestrian than a car that goes on its own.
                    bool drives = root.PedSeats.TryGetValue(0, out uint driver) && driver == m.NetId;
                    if (!mine && ((peds >= pedRoom && !drives) || (m.BlockedUntil.TryGetValue(p.Id, out long until) && nowMs < until))) continue;
                    if (mine) ownPeds++;
                    else peds++;
                }
                else if (m.IsAmbient && mine) ownVehicles++;
                else if (m.IsAmbient) vehicles++;
                wanted.Add(m.NetId);
            }
        }
    }

    /// <summary>With pedestrians out of the mode, one that got out of its vehicle has no place in the table.</summary>
    private void DropStrayPeds(long nowMs, EntityOutboundBatch batch)
    {
        if (_mode == EntityAuthorityMode.All) return;
        foreach (Entity e in _entities.Values
            .Where(e => e.Kind == Snet2EntityKind.Ped && e.IsAmbient && e.Parent == 0 && nowMs - e.UnseatedSinceMs >= _opt.UnseatedPedMs).ToList())
            Delete(e, Snet2EntityDespawnReason.AmbientNoScope, batch);
    }

    /// <summary>For the messages that travel beside the registry. False when that player does not simulate the entity.</summary>
    public bool TryGetAudience(uint netId, string ownerId, out EntityAudience audience)
    {
        lock (_gate)
        {
            audience = null!;
            if (!_entities.TryGetValue(netId, out Entity? e) || !Same(e.Owner, ownerId)) return false;
            audience = AudienceOf(e);
            return true;
        }
    }

    public bool TryGetAudience(uint netId, out EntityAudience audience)
    {
        lock (_gate)
        {
            bool there = _entities.TryGetValue(netId, out Entity? e);
            audience = there ? AudienceOf(e!) : null!;
            return there;
        }
    }

    private static EntityAudience AudienceOf(Entity e) =>
        new(e.Kind, e.Bucket, e.X, e.Y, e.Z, e.Owner, e.Epoch, e.Ready.Where(id => !Same(id, e.Owner)).ToArray());
}
