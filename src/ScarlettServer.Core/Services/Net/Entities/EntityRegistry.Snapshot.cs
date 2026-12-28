namespace ScarlettServer.Services.Net;

/// <summary>Poses from the owner and damage from the others.</summary>
public sealed partial class EntityRegistry
{
    private const double FullRateMeters = 100;
    private const double HalfRateMeters = 200;

    public EntityOutboundBatch HandleSnapshot(string playerId, Snet2EntitySnapshot s, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!TryActor(playerId, out Peer p) || !p.Poses.TryTake(nowMs, (int)(_opt.SnapshotsPerSecond * _rates.Load))
                || !_entities.TryGetValue(s.NetId, out Entity? e))
                return batch;
            if (!Same(e.Owner, p.Id)) { _counters.SnapshotsFromOthers++; return batch; }
            if (s.OwnerEpoch != e.Epoch || s.Sequence <= e.Sequence) { _counters.SnapshotsOutdated++; return batch; }
            if (!IsSane(s.X, s.Y, s.Z)) return batch;

            _counters.SnapshotsAccepted++;
            p.SilentUntilMs = 0;
            e.Sequence = s.Sequence;
            e.LastPoseMs = nowMs;
            e.X = s.X; e.Y = s.Y; e.Z = s.Z;
            e.Yaw = s.YawRaw; e.Pitch = s.PitchDeg; e.Roll = s.RollDeg;
            e.VelX = s.VelX; e.VelY = s.VelY; e.VelZ = s.VelZ;
            e.Health = s.Health; e.StateFlags = s.StateFlags; e.Scenario = s.Scenario;
            e.Steer = s.Steer; e.FwdSpeed = s.FwdSpeed;
            if (s.Metadata is { } meta && meta.Length <= Snet2EntityCodecs.MaxMetadataBytes) e.Metadata = meta;
            if (s.Damage is not null) e.Damage = s.Damage;
            // A bad relation is ignored on its own. Dropping the whole message used to freeze the copy.
            if (s.SeatOccupants is not null) ApplyPedSeats(e, s.SeatOccupants, nowMs);
            ApplyLink(e, s.LinkedNetId, nowMs, batch);

            byte[] payload = Snet2EntityCodecs.EncodeEntitySnapshot(s with
            {
                SeatOccupants = s.SeatOccupants is null ? null : PedSeatList(e).ToArray(),
                // A trailer names its truck and a pedestrian the vehicle that carries them.
                LinkedNetId = e.Parent,
            });
            bool hasDetails = s.SeatOccupants is not null || s.Metadata is not null || s.Damage is not null;
            foreach (string id in e.Scope)
            {
                if (Same(id, p.Id) || !_peers.TryGetValue(id, out Peer? viewer)) continue;
                double meters = SeenAt(e, viewer);
                uint every = meters <= FullRateMeters ? 1u : meters <= HalfRateMeters ? 2u : 4u;
                if (hasDetails) batch.Add(id, Snet2Tag.EntitySnapshot, payload, reliable: false);
                else if (s.Sequence % every == 0) batch.AddPose(id, e.NetId, meters, payload);
            }
        }
        return batch;
    }

    /// <summary>Whoever shoots asks, the server checks and the owner applies it in its game.</summary>
    public EntityOutboundBatch HandleDamage(string playerId, Snet2EntityDamage hit, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!TryActor(playerId, out Peer p)) return batch;
            bool allowed = p.Hits.TryTake(nowMs, _opt.DamagePerSecond)
                && _entities.TryGetValue(hit.NetId, out _) && hit.Amount > 0;
            Entity? e = allowed ? _entities[hit.NetId] : null;
            if (e is null || e.Bucket != p.Bucket || e.Owner.Length == 0 || Same(e.Owner, p.Id) || !e.Scope.Contains(p.Id)
                || Distance(e, p) > _opt.DamageReachMeters
                || (hit.Kind == Snet2EntityDamageKind.Health) != (e.Kind == Snet2EntityKind.Ped)
                || e.Players.Values.Any(id => !Same(id, p.Id) && (!PvpAllowed || MayHurt?.Invoke(p.Id, id) == false)))
            {
                _counters.DamageRefused++;
                return batch;
            }
            int max = hit.Kind == Snet2EntityDamageKind.Health ? 200 : 500;
            batch.Add(e.Owner, Snet2Tag.EntityDamage, Snet2EntityCodecs.EncodeEntityDamage(
                hit with { Amount = (ushort)Math.Min(hit.Amount, max), AttackerId = p.Id }), reliable: true);
            _counters.DamageForwarded++;
        }
        return batch;
    }

    private void ApplyPedSeats(Entity vehicle, Snet2SeatOccupant[] occupants, long nowMs)
    {
        var next = new Dictionary<int, uint>();
        foreach (Snet2SeatOccupant o in occupants)
        {
            if (o.OccupantKind == 2) continue; // players state their own seat
            bool valid = vehicle.Kind == Snet2EntityKind.Vehicle && o.Seat is >= 0 and < MaxSeats
                && !vehicle.Players.ContainsKey(o.Seat) && !next.ContainsKey(o.Seat) && !next.ContainsValue(o.EntityNetId)
                && _entities.TryGetValue(o.EntityNetId, out Entity? ped) && ped.Kind == Snet2EntityKind.Ped
                && Same(ped.Owner, vehicle.Owner) && (ped.Parent == 0 || ped.Parent == vehicle.NetId);
            if (valid) next[o.Seat] = o.EntityNetId;
            else _counters.RelationsIgnored++;
        }
        foreach (uint id in vehicle.PedSeats.Values.Except(next.Values).ToList())
            if (_entities.TryGetValue(id, out Entity? left)) Detach(left, nowMs);
        vehicle.PedSeats.Clear();
        foreach (var kv in next)
        {
            vehicle.PedSeats[kv.Key] = kv.Value;
            vehicle.Children.Add(kv.Value);
            _entities[kv.Value].Parent = vehicle.NetId;
        }
    }

    private void ApplyLink(Entity trailer, uint towedBy, long nowMs, EntityOutboundBatch batch)
    {
        if (trailer.Kind != Snet2EntityKind.Vehicle || trailer.Parent == towedBy) return;
        if (towedBy == 0)
        {
            Detach(trailer, nowMs);
            return;
        }
        if (!_entities.TryGetValue(towedBy, out Entity? truck) || truck.Kind != Snet2EntityKind.Vehicle || truck.Bucket != trailer.Bucket
            || GroupOf(trailer).Contains(truck) || DepthOf(truck) + 1 >= MaxGroupDepth || trailer.HasDriver || !CanTow(truck, trailer))
        {
            _counters.RelationsIgnored++;
            return;
        }
        if (trailer.Parent != 0) Detach(trailer, nowMs);
        trailer.Parent = truck.NetId;
        truck.Children.Add(trailer.NetId);
        if (truck.Owner.Length > 0 && !Same(truck.Owner, trailer.Owner)) SetOwner(trailer, truck.Owner, Snet2OwnerTransferReason.Claim, nowMs, batch);
    }

    /// <summary>
    /// A trailer goes to whoever simulates its truck only if that game has it. One that its game removed came back with each pose of
    /// its new owner, 30 times a second.
    /// </summary>
    private static bool CanTow(Entity truck, Entity trailer) =>
        truck.Owner.Length == 0 || Same(truck.Owner, trailer.Owner)
        || (trailer.Ready.Contains(truck.Owner) && (truck.HasDriver || !trailer.GivenUpBy.Contains(truck.Owner)));

    private int DepthOf(Entity e)
    {
        int depth = 0;
        while (depth < MaxGroupDepth && e.Parent != 0 && _entities.TryGetValue(e.Parent, out Entity? up)) { e = up; depth++; }
        return depth;
    }
}
