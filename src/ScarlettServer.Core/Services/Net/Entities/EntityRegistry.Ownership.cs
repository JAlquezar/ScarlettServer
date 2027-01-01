namespace ScarlettServer.Services.Net;

/// <summary>Changes of owner and removal. The only reasons to change are the ones listed in the contract.</summary>
public sealed partial class EntityRegistry
{
    private const int TrimPerPass = 12;

    /// <summary>A client asks for a vehicle that nobody drives, because it pushes it or hooks it.</summary>
    public EntityOutboundBatch HandleClaim(string playerId, Snet2OwnerClaimReq claim, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!TryActor(playerId, out Peer p) || !p.CanSimulate || !p.Claims.TryTake(nowMs, _opt.ClaimsPerSecond)
                || !_entities.TryGetValue(claim.NetId, out Entity? e) || e.Bucket != p.Bucket)
                return batch;
            if (claim.Reason == Snet2OwnerClaimReason.Steal)
            {
                string? no = Steal(e, p, nowMs, batch);
                Tell(Note("steal", e, p)?.Text("why", no ?? "yes"));
                if (no is null) return batch;
                Log?.Invoke($"steal net=0x{e.NetId:x8} by={p.Id} refused: {no}");
                p.LastDeniedMs = 0;
                Deny(e, p, nowMs, batch);
                return batch;
            }
            if (Same(e.Owner, p.Id)) return batch;

            bool wheelTaken = e.HasDriver || e.PedSeats.ContainsKey(0);
            bool impact = claim.Reason == Snet2OwnerClaimReason.Impact;
            double reach = claim.Reason == Snet2OwnerClaimReason.DriverSeat ? _opt.SeatReachMeters : impact && !wheelTaken ? _opt.ImpactReachMeters : impact ? _opt.SeatReachMeters : _opt.InteractReachMeters;
            bool wait = claim.Reason != Snet2OwnerClaimReason.DriverSeat && nowMs - e.OwnerSinceMs < (impact ? _opt.ImpactCooldownMs : _opt.TransferCooldownMs);
            // Whoever is about to hit it with a car simulates the crash. With a driver of the game inside, only whoever is already
            // beside it: that driver does not go on driving in another game.
            bool allowed = claim.Reason is Snet2OwnerClaimReason.DriverSeat ? !e.HasDriver
                : impact ? p.SeatNetId != 0 && p.Seat == 0 && p.SeatNetId != e.NetId && e.Players.Count == 0 && !wait
                : claim.Reason is Snet2OwnerClaimReason.Interaction && !wheelTaken && e.Players.Count == 0 && !wait;
            // While a thief gets in, the car waits for them.
            if (HeldFor(e, nowMs) && !Same(e.Thief, p.Id)) allowed = false;
            if (allowed && e.Kind == Snet2EntityKind.Vehicle && e.Ready.Contains(p.Id) && Distance(e, p) <= reach)
                SetOwner(e, p.Id, Snet2OwnerTransferReason.Claim, nowMs, batch);
            else
                Deny(e, p, nowMs, batch);
        }
        return batch;
    }

    /// <summary>What a client says about its own copy: created, impossible to create, or gone from its game.</summary>
    public EntityOutboundBatch HandleState(string playerId, IReadOnlyList<Snet2EntityStateItem> items, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            // "Ready" for no entity in particular, with the generation: the client understood the offer.
            if (_mode != EntityAuthorityMode.Off && _peers.TryGetValue(playerId, out Peer? asked) && asked.Offer
                && items.Any(i => i.NetId == 0 && i.State == Snet2EntityStateKind.Ready && i.OwnerEpoch == _generation))
                asked.Accepted = asked.Capable = true;
            if (!TryActor(playerId, out Peer p) || !p.States.TryTake(nowMs, _opt.StatesPerSecond)) return batch;
            foreach (Snet2EntityStateItem item in items)
            {
                if (!_entities.TryGetValue(item.NetId, out Entity? e) || !e.Scope.Contains(p.Id)) continue;
                bool isOwner = Same(e.Owner, p.Id);
                // A late notice about a previous ownership says nothing about the current one.
                if (item.State != Snet2EntityStateKind.Ready && isOwner && item.OwnerEpoch != e.Epoch) continue;
                switch (item.State)
                {
                    case Snet2EntityStateKind.Ready:
                        if (e.Ready.Add(p.Id)) Tell(Note("ready", e, p));
                        if (e.Owner.Length == 0 && e.Parent == 0) TryAdopt(e, nowMs, batch);
                        break;
                    case Snet2EntityStateKind.Failed:
                        Tell(Note("failed", e, p));
                        DropView(e, p, nowMs + _opt.FailedRetryMs, batch);
                        if (isOwner) OwnerLostIt(e, nowMs, batch);
                        break;
                    case Snet2EntityStateKind.Gone:
                        Tell(Note("gone", e, p)?.Int("mine", isOwner ? 1 : 0));
                        DropView(e, p, nowMs + _opt.FailedRetryMs / 12, batch);
                        if (isOwner) OwnerLostIt(e, nowMs, batch);
                        break;
                }
            }
        }
        return batch;
    }

    private bool TryActor(string playerId, out Peer peer)
    {
        peer = null!;
        if (_mode == EntityAuthorityMode.Off || !_peers.TryGetValue(playerId, out Peer? p) || !p.Capable) return false;
        peer = p;
        return true;
    }

    private static void DropView(Entity e, Peer p, long untilMs, EntityOutboundBatch batch)
    {
        e.Ready.Remove(p.Id);
        e.Scope.Remove(p.Id);
        e.BlockedUntil[p.Id] = untilMs;
        SendDespawn(e, p.Id, Snet2EntityDespawnReason.ScopeExit, batch);
    }

    /// <summary>The owner's game no longer has it. Passengers travel on their own from now on.</summary>
    private void OwnerLostIt(Entity e, long nowMs, EntityOutboundBatch batch)
    {
        Entity? parent = _entities.GetValueOrDefault(e.Parent);
        if (parent is not null) Detach(e, nowMs);
        // A test bot removes its cars on purpose. Handing them over would leave a duplicate in the player's game for good.
        if (_peers.TryGetValue(e.Owner, out Peer? owner) && owner.IsBot && Same(e.Creator, e.Owner) && e.Players.Values.All(id => Same(id, e.Owner)))
        {
            DeleteGroup(e, Snet2EntityDespawnReason.Destroyed, batch);
            return;
        }
        if (e.IsAmbient) e.GivenUpBy.Add(e.Owner);
        double reach = e.IsAmbient ? _opt.InheritMeters : _opt.PlayerEnterMeters;
        if (FindCandidate(e, reach, e.Owner, nowMs, evenIfGivenUp: false) is { } next)
            SetOwner(e, next.Id, Snet2OwnerTransferReason.OutOfRange, nowMs, batch);
        // With somebody else inside it waits without an owner: that player takes it as soon as their game has it.
        else if (e.IsAmbient && !Waits(e) && e.Players.Values.All(id => Same(id, e.Owner)))
        {
            foreach (uint id in e.Children.ToList()) if (_entities.TryGetValue(id, out Entity? child)) Detach(child, nowMs);
            Delete(e, Snet2EntityDespawnReason.Destroyed, batch, "its game removed it");
        }
        else
            SetOwner(e, "", Snet2OwnerTransferReason.OutOfRange, nowMs, batch);
    }

    private void CheckOwnership(long nowMs, EntityOutboundBatch batch)
    {
        foreach (Entity e in _entities.Values.Where(e => e.Parent == 0).ToList())
        {
            if (!_entities.ContainsKey(e.NetId)) continue;
            if (e.Owner.Length == 0)
            {
                if (!TryAdopt(e, nowMs, batch) && !Waits(e) && !IsKept(e) && e.Players.Count == 0 && nowMs - e.OrphanSinceMs >= _opt.PlayerOrphanMs)
                    DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch);
                continue;
            }
            if (!_peers.TryGetValue(e.Owner, out Peer? owner) || owner.Bucket != e.Bucket)
            {
                ReleaseOwner(e, Snet2OwnerTransferReason.OwnerDisconnect, nowMs, batch);
                continue;
            }
            // Somebody at the wheel never loses the vehicle, not even with the game paused or lagging.
            if (e.Players.TryGetValue(0, out string? driver) && Same(driver, e.Owner)) continue;
            if (nowMs - e.OwnerSinceMs < _opt.TransferCooldownMs || JoinCompany(e, nowMs, batch)) continue;

            long silence = nowMs - e.LastPoseMs;
            if (silence >= _opt.OwnerSilentMs)
            {
                if (FindCandidate(e, TakeMeters(e), e.Owner, nowMs) is { } awake)
                {
                    owner.SilentUntilMs = nowMs + _opt.AmbientAbandonedMs;
                    SetOwner(e, awake.Id, Snet2OwnerTransferReason.OwnerSilent, nowMs, batch);
                }
                else if (e.IsAmbient && silence >= _opt.AmbientAbandonedMs && e.Players.Count == 0 && !Waits(e))
                    DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch);
                continue;
            }
            if (Distance(e, owner) > (e.IsAmbient ? _opt.AmbientExitMeters : _opt.PlayerExitMeters) && !owner.IsBot)
                ReleaseOwner(e, Snet2OwnerTransferReason.OutOfRange, nowMs, batch);
        }
    }

    /// <summary>
    /// Whoever inherits the traffic of somebody that went silent can end up with more than fits in a game, which then refuses to
    /// make anything else. What nobody has near goes away first, a few at a time.
    /// </summary>
    private void TrimOwners(EntityOutboundBatch batch)
    {
        foreach (var group in _entities.Values.Where(e => e.IsAmbient && !e.IsPursuit && !Waits(e) && e.Owner.Length > 0).GroupBy(e => (e.Owner, e.Kind)).ToList())
        {
            int over = group.Count() - (group.Key.Kind == Snet2EntityKind.Vehicle ? _opt.AmbientVehiclesPerOwner : _opt.AmbientPedsPerOwner);
            if (over <= 0) continue;
            var unseen = group.Where(e => e.Parent == 0 && e.Players.Count == 0)
                .Select(e => (Entity: e, Meters: _peers.Values.Where(p => p.Capable && p.Bucket == e.Bucket).Select(p => Distance(e, p)).DefaultIfEmpty(double.MaxValue).Min()))
                .Where(c => c.Meters > _opt.AmbientUnseenMeters).OrderByDescending(c => c.Meters).ThenBy(c => c.Entity.NetId).Take(Math.Min(over, TrimPerPass)).ToList();
            foreach ((Entity e, _) in unseen) DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch, "too many for one game");
        }
    }

    private double TakeMeters(Entity e) => e.IsAmbient ? _opt.AmbientEnterMeters : _opt.PlayerEnterMeters;

    /// <summary>
    /// The nearest client that already has the entity. Whoever travels inside goes first. Whoever went silent a moment ago is skipped, except when the entity has nobody at all: with nothing of its
    /// own it cannot send the pose that would clear it, and if it is still silent nothing is lost.
    /// Whoever gave it up before is the last choice, so that it does not vanish in front of them.
    /// </summary>
    /// <param name="evenIfGivenUp">False when its owner has just given it up too: two games that do not want it would pass it on without end.</param>
    private Peer? FindCandidate(Entity e, double reachMeters, string exceptId, long nowMs, bool evenIfGivenUp = true) =>
        _peers.Values
            .Where(p => p.CanSimulate && p.Bucket == e.Bucket && (p.SilentUntilMs <= nowMs || e.Owner.Length == 0) && e.Ready.Contains(p.Id) && !Same(p.Id, exceptId)
                && (evenIfGivenUp || !GaveUp(e, p)))
            .Select(p => (Peer: p, Meters: p.SeatNetId == e.NetId ? 0 : Distance(e, p)))
            .Where(c => c.Meters <= reachMeters)
            .OrderBy(c => c.Peer.SilentUntilMs > nowMs).ThenBy(c => GaveUp(e, c.Peer)).ThenBy(c => !Same(c.Peer.Id, e.Company)).ThenBy(c => c.Meters).ThenBy(c => c.Peer.Id, StringComparer.Ordinal)
            .Select(c => c.Peer).FirstOrDefault();

    private static bool GaveUp(Entity e, Peer p) => e.IsAmbient && p.SeatNetId != e.NetId && e.GivenUpBy.Contains(p.Id);

    private bool TryAdopt(Entity e, long nowMs, EntityOutboundBatch batch)
    {
        if (FindCandidate(e, TakeMeters(e), "", nowMs) is not { } next) return false;
        SetOwner(e, next.Id, Snet2OwnerTransferReason.Adopted, nowMs, batch);
        return true;
    }

    private void ReleaseOwner(Entity e, Snet2OwnerTransferReason reason, long nowMs, EntityOutboundBatch batch)
    {
        if (e.Orphan == EntityOrphanMode.GoesWithOwner && e.Players.Count == 0 && !_peers.ContainsKey(e.Owner)) DeleteGroup(e, Snet2EntityDespawnReason.Script, batch, "its owner left");
        else if (FindCandidate(e, TakeMeters(e), e.Owner, nowMs) is { } next) SetOwner(e, next.Id, reason, nowMs, batch);
        else if (e.IsAmbient && e.Players.Count == 0 && !Waits(e)) DeleteGroup(e, Snet2EntityDespawnReason.AmbientNoScope, batch);
        else SetOwner(e, "", reason, nowMs, batch);
    }

    private void SetOwner(Entity e, string newOwner, Snet2OwnerTransferReason reason, long nowMs, EntityOutboundBatch batch)
    {
        string before = e.Owner;
        foreach (Entity m in GroupOf(e))
        {
            m.Owner = newOwner;
            m.Epoch++;
            m.Sequence = 0;
            m.OwnerSinceMs = nowMs;
            m.LastPoseMs = nowMs;
            m.OrphanSinceMs = newOwner.Length == 0 ? nowMs : 0;
            if (newOwner.Length > 0 && m.Scope.Add(newOwner)) SendCreate(m, newOwner, batch);
            byte[] payload = TransferPayload(m, reason);
            foreach (string id in m.Scope) batch.Add(id, Snet2Tag.OwnerTransfer, payload, reliable: true);
        }
        _counters.Transfers++;
        Tell(Note("owner", e, _peers.GetValueOrDefault(newOwner))?.Id("before", before).Text("why", reason.ToString()));
        Log?.Invoke($"owner net=0x{e.NetId:x8} {(before.Length == 0 ? "-" : before)} -> {(newOwner.Length == 0 ? "-" : newOwner)} epoch={e.Epoch} reason={reason}");
    }

    private void Detach(Entity child, long nowMs)
    {
        if (child.Parent != 0 && _entities.TryGetValue(child.Parent, out Entity? parent))
        {
            parent.Children.Remove(child.NetId);
            foreach (int seat in parent.PedSeats.Where(kv => kv.Value == child.NetId).Select(kv => kv.Key).ToList()) parent.PedSeats.Remove(seat);
        }
        child.Parent = 0;
        child.UnseatedSinceMs = nowMs;
    }

    /// <param name="why">For the log, when it says more than the reason.</param>
    private void DeleteGroup(Entity root, Snet2EntityDespawnReason reason, EntityOutboundBatch batch, string? why = null)
    {
        foreach (Entity e in GroupOf(root)) Delete(e, reason, batch, why);
    }

    private void Delete(Entity e, Snet2EntityDespawnReason reason, EntityOutboundBatch batch, string? why = null)
    {
        if (!_entities.Remove(e.NetId)) return;
        Tell(Note("despawn", e, _peers.GetValueOrDefault(e.Owner))?.Text("why", why ?? reason.ToString()).Int("copies", e.Ready.Count(id => !Same(id, e.Owner))));
        Removed?.Invoke(e.NetId);
        foreach (string id in e.Scope) SendDespawn(e, id, reason, batch);
        if (e.Parent != 0 && _entities.TryGetValue(e.Parent, out Entity? parent))
        {
            parent.Children.Remove(e.NetId);
            foreach (int seat in parent.PedSeats.Where(kv => kv.Value == e.NetId).Select(kv => kv.Key).ToList()) parent.PedSeats.Remove(seat);
        }
        foreach (uint id in e.Children) if (_entities.TryGetValue(id, out Entity? child)) child.Parent = 0;
        foreach (Peer p in _peers.Values)
        {
            if (p.SeatNetId != e.NetId) continue;
            p.SeatNetId = 0;
            p.Seat = -1;
        }
        _counters.Despawns++;
        if (!e.IsAmbient) Log?.Invoke($"despawn net=0x{e.NetId:x8} owner={e.Owner} reason={reason}");
    }
}
