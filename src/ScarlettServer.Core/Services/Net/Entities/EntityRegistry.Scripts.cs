namespace ScarlettServer.Services.Net;

/// <summary>
/// Entities that a script of the server creates. They are born without an owner: the first player nearby that has its copy
/// takes care of it, and from then on they follow the same rules as the rest. Only the script, or damage, ends them.
/// </summary>
public sealed partial class EntityRegistry
{
    private const string ScriptCreator = "script:", ParkedCreator = ScriptCreator + "*";  // no resource has that in its name

    /// <summary>An entity is gone, for whatever reason. It is called with the registry locked: only take note.</summary>
    public Action<uint>? Removed { get; set; }

    private static bool IsScripted(Entity e) => e.Origin == Snet2EntityOrigin.Script && e.Creator.StartsWith(ScriptCreator, StringComparison.Ordinal);

    /// <summary>With nobody to take care of it, it stays where it was until somebody comes.</summary>
    private static bool Waits(Entity e) => e.Orphan == EntityOrphanMode.Stays || IsScripted(e) && e.Orphan == EntityOrphanMode.Usual;

    public bool SetOrphanMode(uint netId, EntityOrphanMode mode)
    {
        lock (_gate)
        {
            if (!_entities.TryGetValue(netId, out Entity? e)) return false;
            e.Orphan = mode;
            return true;
        }
    }
    public EntityOrphanMode OrphanModeOf(uint netId) { lock (_gate) return _entities.TryGetValue(netId, out Entity? e) ? e.Orphan : EntityOrphanMode.Usual; }

    /// <summary>Zero when it is not possible.</summary>
    public (uint NetId, EntityOutboundBatch Batch) CreateScripted(
        string resource, Snet2EntityKind kind, ulong model, double x, double y, double z, double yawRadians, int bucket, long nowMs, bool parked = false)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            // The parked ones come and go by themselves, so they do not take the room of what the scripts make.
            string creator = (parked ? ParkedCreator : ScriptCreator) + resource;
            int most = parked ? _opt.ScriptParked : _opt.ScriptEntities, mostOfOne = parked ? _opt.ScriptParked : _opt.ScriptEntitiesPerResource;
            if (_mode == EntityAuthorityMode.Off || model <= uint.MaxValue || !IsSane(x, y, z) || !double.IsFinite(yawRadians) || _entities.Count >= _opt.MaxEntities
                || (kind == Snet2EntityKind.Ped && _mode != EntityAuthorityMode.All)
                || _entities.Values.Count(e => IsScripted(e) && e.Creator.StartsWith(ParkedCreator, StringComparison.Ordinal) == parked) >= most || _entities.Values.Count(e => Same(e.Creator, creator)) >= mostOfOne)
            {
                _counters.Denied++;
                return (0, batch);
            }
            var e = new Entity
            {
                NetId = NextNetId(), Bucket = bucket, Kind = kind, ModelHash = model, CreatedMs = nowMs, IsTrailer = false,
                Origin = Snet2EntityOrigin.Script, Creator = creator, OwnerSinceMs = nowMs, OrphanSinceMs = nowMs, LastPoseMs = nowMs, UnseatedSinceMs = nowMs, UsedMs = nowMs,
                X = x, Y = y, Z = z, Yaw = Math.IEEERemainder(yawRadians, Math.Tau), Health = kind == Snet2EntityKind.Vehicle ? 1000 : 200,
            };
            _entities[e.NetId] = e;
            _counters.Granted++;
            Log?.Invoke($"script net=0x{e.NetId:x8} by={resource} model=0x{model:x}");
            foreach (Peer viewer in _peers.Values)
                if (viewer.Capable && viewer.Bucket == bucket && Distance(e, viewer) <= _opt.PlayerEnterMeters && e.Scope.Add(viewer.Id))
                    SendCreate(e, viewer.Id, batch);
            return (e.NetId, batch);
        }
    }

    /// <summary>A script may remove anything of the registry, also what the players brought.</summary>
    public EntityOutboundBatch Remove(uint netId)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate) if (_entities.TryGetValue(netId, out Entity? e)) DeleteGroup(e, Snet2EntityDespawnReason.Script, batch);
        return batch;
    }

    public EntityOutboundBatch RemoveAllOf(string resource)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
            foreach (Entity e in _entities.Values.Where(e => Same(e.Creator, ScriptCreator + resource) || Same(e.Creator, ParkedCreator + resource)).ToList())
                Delete(e, Snet2EntityDespawnReason.Script, batch);
        return batch;
    }
}
