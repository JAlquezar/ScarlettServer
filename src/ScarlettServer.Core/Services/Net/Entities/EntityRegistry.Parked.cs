namespace ScarlettServer.Services.Net;

/// <summary>
/// The cars that somebody drove and left. They stay where they are for as long as the owner of the server wants, with a limit of
/// how many there are and how many are together: what the server never forgets, some game has to keep making.
/// </summary>
public sealed partial class EntityRegistry
{
    private const uint DeadFlag = 1u << 16;
    private const int ParkedPassMs = 5000;
    private long _keepMs, _nextParkedMs;

    /// <summary>Zero: they go a moment after nobody has them near.</summary>
    public void SetKeepCars(int minutes) { lock (_gate) _keepMs = Math.Max(0, minutes) * 60_000L; }

    /// <summary>One that is destroyed goes as always, and so do those of the bots and the ones that nobody ever drove.</summary>
    private bool IsKept(Entity e) =>
        _keepMs > 0 && e.Origin == Snet2EntityOrigin.Player && e.Kind == Snet2EntityKind.Vehicle && !e.IsTrailer && e.Bucket == 0 && e.LastDriver.Length > 0
        && e.Health > 0 && (e.StateFlags & DeadFlag) == 0 && !(_peers.TryGetValue(e.Creator, out Peer? p) && p.IsBot);

    private void TrimParked(long nowMs, EntityOutboundBatch batch)
    {
        foreach (Entity e in _entities.Values) if (e.Players.Count > 0) e.UsedMs = nowMs;
        if (_keepMs == 0 || (nowMs < _nextParkedMs && _nextParkedMs - nowMs <= ParkedPassMs)) return;
        _nextParkedMs = nowMs + ParkedPassMs;
        List<Entity> parked = _entities.Values.Where(e => e.Parent == 0 && IsKept(e) && nowMs - e.UsedMs >= _opt.PlayerOrphanMs).OrderByDescending(e => e.UsedMs).ThenByDescending(e => e.NetId).ToList();
        var stay = new List<Entity>();
        foreach (Entity e in parked)
        {
            bool over = nowMs - e.UsedMs >= _keepMs || stay.Count >= _opt.ParkedCars
                || stay.Count(s => Distance(s.X, s.Y, s.Z, e.X, e.Y, e.Z) <= _opt.ParkedTogetherMeters) >= _opt.ParkedNearby;
            if (!over || _peers.Values.Any(p => p.Bucket == e.Bucket && Distance(e, p) <= _opt.AmbientUnseenMeters)) stay.Add(e);
            else DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch, "nobody came back for it");
        }
    }

    /// <summary>What a script made stops being of the script: from now on it is like the car of any player.</summary>
    public bool LetGo(uint netId)
    {
        lock (_gate)
        {
            if (!_entities.TryGetValue(netId, out Entity? e) || !IsScripted(e)) return false;
            e.Origin = Snet2EntityOrigin.Player;
            e.Creator = e.LastDriver;
            return true;
        }
    }

    /// <summary>The ones to write down, as they are now.</summary>
    public IReadOnlyList<(uint NetId, ParkedCar Car)> Parked(long nowMs, DateTimeOffset nowUtc)
    {
        lock (_gate)
            return _entities.Values.Where(IsKept).OrderByDescending(e => e.Players.Count > 0 ? nowMs : e.UsedMs).Take(_opt.ParkedCars).Select(e => (e.NetId, new ParkedCar
            {
                Model = e.ModelHash, X = e.X, Y = e.Y, Z = e.Z, Yaw = e.Yaw, Pitch = e.Pitch, Roll = e.Roll, Health = e.Health, Creator = e.Creator, LastDriver = e.LastDriver,
                Look = e.Metadata, Damage = e.Damage, UsedUtc = e.Players.Count > 0 ? nowUtc : nowUtc.AddMilliseconds(e.UsedMs - nowMs),
            })).ToList();
    }

    /// <summary>The paint and the parts of a vehicle, four bytes each, after its preset. Empty until somebody has said them: as the game makes it.</summary>
    public byte[] LookOf(uint netId) { lock (_gate) return _entities.TryGetValue(netId, out Entity? e) && e.Kind == Snet2EntityKind.Vehicle ? e.Metadata : []; }

    /// <summary>From now on it is like that for whoever comes near, and when it is kept. A vehicle with parts is never left without any: its game was still making it.</summary>
    public bool SetLook(uint netId, byte[] look)
    {
        if (look.Length is < 4 or > Snet2EntityCodecs.MaxMetadataBytes || look.Length % 4 != 0) return false;
        lock (_gate)
        {
            if (!_entities.TryGetValue(netId, out Entity? e) || e.Kind != Snet2EntityKind.Vehicle || (look.Length == 4 && e.Metadata.Length > 4)) return false;
            e.Metadata = look;
            return true;
        }
    }

    /// <summary>Puts one back in its place, without anybody that moves it. Zero when it cannot be, or it was too long ago.</summary>
    public (uint NetId, EntityOutboundBatch Batch) Park(ParkedCar c, long nowMs, DateTimeOffset nowUtc)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            double ago = Math.Max(0, (nowUtc - c.UsedUtc).TotalMilliseconds);
            if (_mode == EntityAuthorityMode.Off || ago >= _keepMs || c.Model == 0 || c.Health <= 0 || !IsSane(c.X, c.Y, c.Z) || !double.IsFinite(c.Yaw + c.Pitch + c.Roll)
                || c.Look.Length > Snet2EntityCodecs.MaxMetadataBytes || c.LastDriver.Length == 0 || _entities.Count >= _opt.MaxEntities) return (0, batch);
            uint id = NextNetId();
            var e = new Entity
            {
                NetId = id, Bucket = 0, Kind = Snet2EntityKind.Vehicle, ModelHash = c.Model, CreatedMs = nowMs, IsTrailer = false, Origin = Snet2EntityOrigin.Player,
                Creator = c.Creator, LastDriver = c.LastDriver, OwnerSinceMs = nowMs, OrphanSinceMs = nowMs, LastPoseMs = nowMs, UnseatedSinceMs = nowMs, UsedMs = nowMs - (long)ago,
                X = c.X, Y = c.Y, Z = c.Z, Yaw = c.Yaw, Pitch = c.Pitch, Roll = c.Roll, Health = c.Health, Metadata = c.Look,
                Damage = c.Damage is { } d ? d with { VehNetId = id } : null,
            };
            _entities[id] = e;
            foreach (Peer viewer in _peers.Values)
                if (viewer.Capable && viewer.Bucket == 0 && Distance(e, viewer) <= _opt.PlayerEnterMeters && e.Scope.Add(viewer.Id)) SendCreate(e, viewer.Id, batch);
            return (id, batch);
        }
    }
}
