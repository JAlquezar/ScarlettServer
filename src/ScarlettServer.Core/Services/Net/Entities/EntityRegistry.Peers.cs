namespace ScarlettServer.Services.Net;

/// <summary>Players: where they are, which seat they hold and what happens when they leave.</summary>
public sealed partial class EntityRegistry
{
    private const int MaxLateMoves = 600;

    /// <summary>
    /// Called with every movement. The seat comes from here and not from a separate request,
    /// so a lost packet is corrected by the next one.
    /// </summary>
    public EntityOutboundBatch UpdatePeer(EntityPeerUpdate u, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        if (string.IsNullOrWhiteSpace(u.PlayerId) || !IsSane(u.X, u.Y, u.Z)) return batch;
        lock (_gate)
        {
            if (!_peers.TryGetValue(u.PlayerId, out Peer? p)) _peers[u.PlayerId] = p = new Peer { Id = u.PlayerId, Bucket = u.Bucket };
            if (IsLate(p, u.Sequence)) return batch;
            if (p.Bucket != u.Bucket) MoveTo(p, u.Bucket);
            Measure(p, u.X, u.Y, nowMs);
            p.HeardMs = nowMs;
            p.X = u.X; p.Y = u.Y; p.Z = u.Z;
            p.Offer = u.Offer;
            p.Capable = u.Capable || p.Accepted;
            p.IsBot = u.IsBot;
            p.Wanted = u.Wanted;
            p.OtherVehicleNetId = u.VehicleNetId;
            if (_mode == EntityAuthorityMode.Off) return batch;
            if (p.SentRules.Length == 0) SendRules(p, batch);
            if (p.Capable) SyncSeat(p, u.Seat, u.VehicleNetId, nowMs, batch);
        }
        return batch;
    }

    /// <summary>
    /// A movement that was overtaken by a newer one. Without this, one from before sitting down took the player
    /// out of the car on the server. A big jump back means that the client started counting again.
    /// </summary>
    private static bool IsLate(Peer p, uint sequence)
    {
        if (sequence == 0) return false;
        int ahead = unchecked((int)(sequence - p.MoveSequence));
        if (p.MoveSequence != 0 && ahead <= 0 && ahead > -MaxLateMoves) return true;
        p.MoveSequence = sequence;
        return false;
    }

    /// <summary>The player opened a new connection: everything has to be told again.</summary>
    public EntityOutboundBatch ResetPeer(string playerId)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!_peers.TryGetValue(playerId, out Peer? p)) return batch;
            p.MoveSequence = 0;
            if (_mode == EntityAuthorityMode.Off) return batch;
            ForgetView(p);
            p.SentRules = "";
            SendRules(p, batch);
        }
        return batch;
    }

    public EntityOutboundBatch RemovePeer(string playerId, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!_peers.Remove(playerId, out Peer? p)) return batch;
            LeaveSeat(p);
            ForgetView(p);
            // If they come back, it is with another game.
            foreach (Entity e in _entities.Values) if (Same(e.MadeBy, p.Id)) e.MadeBy = "";
            foreach ((int, int, int) key in _cells.Where(kv => Same(kv.Value, p.Id)).Select(kv => kv.Key).ToList()) _cells.Remove(key);
            foreach (Entity e in _entities.Values.Where(e => e.Parent == 0 && Same(e.Owner, p.Id)).ToList())
            {
                if (p.IsBot && e.Players.Count == 0) DeleteGroup(e, Snet2EntityDespawnReason.Script, batch);
                else ReleaseOwner(e, Snet2OwnerTransferReason.OwnerDisconnect, nowMs, batch);
            }
        }
        return batch;
    }

    /// <summary>What they had around stays written down as seen, and the next pass takes it away from their game.</summary>
    private void MoveTo(Peer p, int bucket)
    {
        p.Bucket = bucket;
        if (!_entities.TryGetValue(p.SeatNetId, out Entity? under) || under.Bucket != bucket) LeaveSeat(p);
    }

    private void ForgetView(Peer p)
    {
        foreach (Entity e in _entities.Values)
        {
            e.Scope.Remove(p.Id);
            e.Ready.Remove(p.Id);
            e.BlockedUntil.Remove(p.Id);
        }
    }

    private void LeaveSeat(Peer p)
    {
        if (p.SeatNetId != 0 && _entities.TryGetValue(p.SeatNetId, out Entity? old)
            && old.Players.TryGetValue(p.Seat, out string? id) && Same(id, p.Id))
            old.Players.Remove(p.Seat);
        p.SeatNetId = 0;
        p.Seat = -1;
    }

    private void SyncSeat(Peer p, int seat, uint vehicleNetId, long nowMs, EntityOutboundBatch batch)
    {
        Entity? vehicle = seat is >= 0 and < MaxSeats && _entities.TryGetValue(vehicleNetId, out Entity? v)
            && v.Kind == Snet2EntityKind.Vehicle && v.Bucket == p.Bucket ? v : null;

        if (vehicle is not null && p.SeatNetId == vehicle.NetId && p.Seat == seat)
        {
            // Covers an owner that was replaced while away and comes back still at the wheel.
            if (seat == 0 && !Same(vehicle.Owner, p.Id)) TakeWheel(vehicle, p, nowMs, batch);
            return;
        }

        if (vehicle is not null && KeptForThief(vehicle, p, seat, nowMs, batch)) return;
        bool sameVehicle = vehicle is not null && p.SeatNetId == vehicle.NetId;
        LeaveSeat(p);
        if (vehicle is null) return;
        bool foreignWheel = p.IsBot && seat == 0 && !Same(vehicle.Owner, p.Id);
        // After a cut the car went on in the driver's game: nobody else used it, so its position is the good one.
        bool ownCar = seat == 0 && vehicle.Players.Count == 0 && Same(vehicle.LastDriver, p.Id);
        bool tooFar = !sameVehicle && !ownCar && Distance(vehicle, p) > _opt.SeatReachMeters;
        if (!foreignWheel && !tooFar) FreeSilentSeat(vehicle, seat, nowMs);
        if (foreignWheel || tooFar || vehicle.Players.ContainsKey(seat))
        {
            Deny(vehicle, p, nowMs, batch);
            return;
        }
        vehicle.Players[seat] = p.Id;
        vehicle.OrphanSinceMs = vehicle.Owner.Length == 0 ? nowMs : 0;
        p.SeatNetId = vehicle.NetId;
        p.Seat = seat;
        if (seat == 0) TakeWheel(vehicle, p, nowMs, batch);
        if (vehicle.PedSeats.Remove(seat, out uint pedId) && _entities.TryGetValue(pedId, out Entity? ped)) Detach(ped, nowMs);
    }

    private void TakeWheel(Entity vehicle, Peer p, long nowMs, EntityOutboundBatch batch)
    {
        bool promoted = vehicle.Origin == Snet2EntityOrigin.Ambient;
        if (promoted)
        {
            vehicle.Origin = Snet2EntityOrigin.Player;
            vehicle.Creator = p.Id;
        }
        vehicle.LastDriver = p.Id;
        if (promoted || !Same(vehicle.Owner, p.Id)) SetOwner(vehicle, p.Id, Snet2OwnerTransferReason.Claim, nowMs, batch);
    }

    private static void Deny(Entity e, Peer p, long nowMs, EntityOutboundBatch batch)
    {
        if (nowMs - p.LastDeniedMs < 1000 && p.LastDeniedMs != 0) return;
        p.LastDeniedMs = nowMs;
        batch.Add(p.Id, Snet2Tag.OwnerTransfer, TransferPayload(e, Snet2OwnerTransferReason.Denied), reliable: true);
    }
}
