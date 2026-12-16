namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private static bool TrySetParent(
        Dictionary<uint, uint> parentMap, uint child, uint parent)
    {
        if (parentMap.TryGetValue(child, out uint existing) && existing != parent)
            return false;
        parentMap[child] = parent;
        return true;
    }

    private bool TryBuildParentMapUnlocked(
        uint overrideNetId,
        IReadOnlyList<Snet2SeatOccupant>? overrideSeats,
        uint? overrideLinkedNetId,
        bool requireReferences,
        out Dictionary<uint, uint> parentMap)
    {
        parentMap = new Dictionary<uint, uint>();
        foreach (EntityRecord entity in _entities.Values)
        {
            bool isOverride = overrideNetId != 0 && entity.NetId == overrideNetId;
            IReadOnlyList<Snet2SeatOccupant> seats =
                isOverride && overrideSeats is not null ? overrideSeats : entity.Seats;
            uint linked = isOverride && overrideLinkedNetId.HasValue
                ? overrideLinkedNetId.Value
                : entity.LinkedNetId;

            if (linked != 0)
            {
                if (linked == entity.NetId || !_entities.TryGetValue(linked, out EntityRecord? parent) ||
                    parent.Kind != Snet2EntityKind.Vehicle)
                {
                    if (requireReferences) return false;
                }
                else if (!TrySetParent(parentMap, entity.NetId, linked))
                {
                    return false;
                }
            }

            if (entity.Kind != Snet2EntityKind.Vehicle)
            {
                if (requireReferences && seats.Count > 0) return false;
                continue;
            }
            if (seats.Count > MaxSeatsPerEntity) return false;
            var usedSeats = new HashSet<int>();
            foreach (Snet2SeatOccupant seat in seats)
            {
                if (seat.Seat < 0 || seat.Seat >= MaxSeatsPerEntity || !usedSeats.Add(seat.Seat))
                    return false;
                if (seat.OccupantKind == 1)
                {
                    if (seat.EntityNetId == 0 || seat.EntityNetId == entity.NetId ||
                        !_entities.TryGetValue(seat.EntityNetId, out EntityRecord? child) ||
                        child.Kind != Snet2EntityKind.Ped)
                    {
                        if (requireReferences) return false;
                        continue;
                    }
                    if (!TrySetParent(parentMap, child.NetId, entity.NetId))
                        return false;
                }
                else if (seat.OccupantKind == 2)
                {
                    if (string.IsNullOrWhiteSpace(seat.PeerId)) return false;
                }
                else
                {
                    return false;
                }
            }
        }

        foreach (uint start in parentMap.Keys)
        {
            uint cur = start;
            var seen = new HashSet<uint>();
            while (parentMap.TryGetValue(cur, out uint parent))
            {
                if (!seen.Add(cur)) return false;
                cur = parent;
            }
        }
        return true;
    }

    private bool ValidateRelationshipsUnlocked(
        uint netId,
        IReadOnlyList<Snet2SeatOccupant> seats,
        uint linkedNetId,
        out Dictionary<uint, uint> parentMap) =>
        TryBuildParentMapUnlocked(netId, seats, linkedNetId, requireReferences: true, out parentMap);

    private static uint FindRootUnlocked(uint netId, Dictionary<uint, uint> parentMap)
    {
        uint cur = netId;
        while (parentMap.TryGetValue(cur, out uint parent)) cur = parent;
        return cur;
    }

    private void AlignGroupOwnershipUnlocked(
        uint startNetId,
        EntityOutboundBatch batch,
        long nowMs,
        Snet2OwnerTransferReason reason)
    {
        if (!TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
            return;
        uint rootId = FindRootUnlocked(startNetId, parentMap);
        if (!_entities.TryGetValue(rootId, out EntityRecord? root)) return;

        var children = new Dictionary<uint, List<uint>>();
        foreach (var kv in parentMap)
        {
            if (!children.TryGetValue(kv.Value, out List<uint>? list))
                children[kv.Value] = list = new List<uint>();
            list.Add(kv.Key);
        }

        var queue = new Queue<uint>();
        queue.Enqueue(rootId);
        var visited = new HashSet<uint> { rootId };
        while (queue.Count > 0)
        {
            uint parentId = queue.Dequeue();
            if (!children.TryGetValue(parentId, out List<uint>? list)) continue;
            foreach (uint childId in list)
            {
                if (!visited.Add(childId) || !_entities.TryGetValue(childId, out EntityRecord? child)) continue;
                bool ownerChanged = !string.Equals(child.OwnerPeerId, root.OwnerPeerId, StringComparison.OrdinalIgnoreCase);
                bool originChanged = child.Origin != root.Origin;
                if (ownerChanged || originChanged)
                {
                    child.OwnerPeerId = root.OwnerPeerId;
                    child.Origin = root.Origin;
                    child.OwnerEpoch++;
                    child.LastSequence = 0;
                    child.LastOwnerPeerId = root.OwnerPeerId;
                    child.LastOwnerChangeMs = nowMs;
                    child.OwnerOutOfRangeSinceMs = 0;
                    child.OrphanSinceMs = 0;
                    child.OrphanOwnerPeerId = "";
                    EmitOwnerTransfer(batch, child, reason);
                    _childTransferCount++;
                    LogEventUnlocked(
                        $"CHILD_TRANSFER parent=0x{parentId:x8} net=0x{child.NetId:x8} " +
                        $"owner={child.OwnerPeerId} epoch={child.OwnerEpoch} " +
                        $"origin={child.Origin} kind={child.Kind} reason={reason}");
                }
                queue.Enqueue(childId);
            }
        }
    }

    private void EnsureOwnerScopeUnlocked(
        EntityRecord entity, string newOwner, EntityOutboundBatch batch)
    {
        if (string.IsNullOrWhiteSpace(newOwner) || !_peers.TryGetValue(newOwner, out EntityPeerSample? peer))
            return;
        if (!peer.EntityCapable || peer.BucketId != entity.Bucket) return;
        if (DistSq(entity.X, entity.Y, entity.Z, peer.X, peer.Y, peer.Z) >
            EffectiveEnterMeters() * EffectiveEnterMeters())
            return;
        if (entity.InScopePeers.Add(newOwner))
            EmitCreate(batch, newOwner, entity);
    }

    private void SetRootOwnerUnlocked(
        EntityRecord root,
        string newOwner,
        Snet2EntityOrigin newOrigin,
        Snet2OwnerTransferReason reason,
        EntityOutboundBatch batch,
        long nowMs)
    {
        bool sameOwner = string.Equals(root.OwnerPeerId, newOwner, StringComparison.OrdinalIgnoreCase);
        if (sameOwner && root.Origin == newOrigin) return;

        string oldOwner = root.OwnerPeerId;
        uint oldEpoch = root.OwnerEpoch;
        EnsureOwnerScopeUnlocked(root, newOwner, batch);
        root.OwnerPeerId = newOwner;
        root.Origin = newOrigin;
        root.OwnerEpoch++;
        root.LastSequence = 0;
        root.LastOwnerPeerId = string.IsNullOrWhiteSpace(newOwner) ? oldOwner : newOwner;
        root.LastOwnerChangeMs = nowMs;
        root.OwnerOutOfRangeSinceMs = 0;
        root.OrphanSinceMs = 0;
        root.OrphanOwnerPeerId = "";
        EmitOwnerTransfer(batch, root, reason);
        AlignGroupOwnershipUnlocked(root.NetId, batch, nowMs, reason);
        _ownerTransferCount++;
        LogEventUnlocked(
            $"OWNER_TRANSFER net=0x{root.NetId:x8} owner={oldOwner}->{newOwner} " +
            $"epoch={oldEpoch}->{root.OwnerEpoch} origin={newOrigin} kind={root.Kind} reason={reason}");
    }

    private EntityPeerSample? FindBestOwnerCandidateUnlocked(EntityRecord entity, string? excludePeerId)
    {
        EntityPeerSample? best = null;
        double bestSq = EffectiveEnterMeters() * EffectiveEnterMeters();
        foreach (EntityPeerSample peer in _peers.Values)
        {
            if (!peer.EntityCapable || peer.BucketId != entity.Bucket) continue;
            if (!string.IsNullOrEmpty(excludePeerId) &&
                string.Equals(peer.PlayerId, excludePeerId, StringComparison.OrdinalIgnoreCase))
                continue;
            double d = DistSq(entity.X, entity.Y, entity.Z, peer.X, peer.Y, peer.Z);
            if (d > bestSq) continue;
            if (best is null || d < bestSq ||
                (Math.Abs(d - bestSq) < 0.001 &&
                 string.Compare(peer.PlayerId, best.PlayerId, StringComparison.Ordinal) < 0))
            {
                best = peer;
                bestSq = d;
            }
        }
        return best;
    }

    public EntityOutboundBatch HandleOwnerClaim(
        EntityPeerSample requester,
        Snet2OwnerClaimReq request,
        long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!requester.EntityCapable || string.IsNullOrWhiteSpace(requester.PlayerId)) return batch;
            EntityRecord? entity = FindUnlocked(request.NetId);
            if (entity is not null)
            {
                LogEventUnlocked(
                    $"OWNER_CLAIM_REQ req={request.RequestId} net=0x{request.NetId:x8} " +
                    $"owner={entity.OwnerPeerId} epoch={entity.OwnerEpoch} origin={entity.Origin} " +
                    $"kind={entity.Kind} reason={request.Reason} seat={request.RequestedSeat}");
            }
            if (entity is null)
            {
                LogEventUnlocked($"OWNER_CLAIM_REJECT req={request.RequestId} net=0x{request.NetId:x8} reason=unknown-entity requester={requester.PlayerId}");
                return batch;
            }
            if (entity.ServerOwned || entity.Origin == Snet2EntityOrigin.Script)
            {
                LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=server-owned requester={requester.PlayerId}");
                return batch;
            }
            if (request.Reason == Snet2OwnerClaimReason.Script)
            {
                LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=script-claim requester={requester.PlayerId}");
                return batch;
            }
            if (!entity.InScopePeers.Contains(requester.PlayerId) &&
                DistSq(entity.X, entity.Y, entity.Z, requester.X, requester.Y, requester.Z) > 9.0 * 9.0)
            {
                LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=not-in-scope requester={requester.PlayerId}");
                return batch;
            }
            if (!TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
                return batch;
            if (parentMap.ContainsKey(entity.NetId))
            {
                LogEventUnlocked(
                    $"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=parent-child owner={entity.OwnerPeerId}");
                return batch; // children follow their parent
            }

            if (request.Reason == Snet2OwnerClaimReason.DriverSeat)
            {
                if (entity.Kind != Snet2EntityKind.Vehicle || request.RequestedSeat != 0)
                {
                    LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=driver-seat-kind requester={requester.PlayerId}");
                    return batch;
                }
                string? denyReason = DriverSeatClaimDenyReasonUnlocked(entity, requester.PlayerId, nowMs);
                if (denyReason is not null)
                {
                    LogEventUnlocked(
                        $"OWNER_CLAIM_DENY net=0x{entity.NetId:x8} reason={denyReason} " +
                        $"requester={requester.PlayerId} owner={entity.OwnerPeerId}");
                    return batch;
                }
                bool seatConfirmed = _peerSeats.TryGetValue(requester.PlayerId, out PeerSeat seat) &&
                                     seat.NetId == entity.NetId && seat.Seat == 0;
                if (!seatConfirmed)
                {
                    // The claim is sent immediately after ENTER, frequently before the next
                    // NodeMovement seat packet reaches the relay. Do not silently ignore
                    // attempt=1: accept a nearby claimant and let attempt=2 reconfirm via seat.
                    if (DistSq(entity.X, entity.Y, entity.Z, requester.X, requester.Y, requester.Z) > 8.0 * 8.0)
                    {
                        LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=seat-not-confirmed requester={requester.PlayerId}");
                        return batch;
                    }
                    LogEventUnlocked($"OWNER_CLAIM_ACCEPT net=0x{entity.NetId:x8} reason=seat-fallback requester={requester.PlayerId}");
                }
                entity.LastDriverClaimMs = nowMs;
                entity.LastDriverClaimPeer = requester.PlayerId;
            }
            else if (request.Reason == Snet2OwnerClaimReason.Interaction)
            {
                if (DistSq(entity.X, entity.Y, entity.Z, requester.X, requester.Y, requester.Z) > 9.0)
                {
                    LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=interaction-distance requester={requester.PlayerId}");
                    return batch;
                }
            }
            else
            {
                LogEventUnlocked($"OWNER_CLAIM_REJECT net=0x{entity.NetId:x8} reason=unsupported reason={request.Reason} requester={requester.PlayerId}");
                return batch;
            }

            Snet2EntityOrigin newOrigin = entity.Origin == Snet2EntityOrigin.Ambient
                ? Snet2EntityOrigin.Player
                : entity.Origin;
            SetRootOwnerUnlocked(entity, requester.PlayerId, newOrigin,
                Snet2OwnerTransferReason.Claim, batch, nowMs);
        }
        return batch;
    }

    public EntityOutboundBatch RemovePeer(string playerId, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        if (string.IsNullOrWhiteSpace(playerId)) return batch;
        lock (_gate)
        {
            _peers.Remove(playerId);
            _peerSeats.Remove(playerId);
            _vehicleSpawnRates.Remove(playerId);
            _pedSpawnRates.Remove(playerId);
            RemovePeerFromSeatsUnlocked(playerId);
            foreach (EntityRecord entity in _entities.Values)
                entity.InScopePeers.Remove(playerId);

            if (!TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
                return batch;

            foreach (EntityRecord root in _entities.Values
                         .Where(e => !parentMap.ContainsKey(e.NetId)).ToList())
            {
                if (!string.Equals(root.OwnerPeerId, playerId, StringComparison.OrdinalIgnoreCase)) continue;
                EntityPeerSample? candidate = FindBestOwnerCandidateUnlocked(root, playerId);
                if (candidate is not null)
                {
                    SetRootOwnerUnlocked(root, candidate.PlayerId, root.Origin,
                        Snet2OwnerTransferReason.OwnerDisconnect, batch, nowMs);
                }
                else if (root.Origin == Snet2EntityOrigin.Ambient)
                {
                    DeleteGroupUnlocked(root, Snet2EntityDespawnReason.AmbientNoScope, batch, nowMs);
                }
                else
                {
                    SetRootOwnerUnlocked(root, "", root.Origin,
                        Snet2OwnerTransferReason.OwnerDisconnect, batch, nowMs);
                    if (root.Origin == Snet2EntityOrigin.Script)
                        root.ServerOwned = true;
                }
            }
            EvaluatePlayerOrphansUnlocked(nowMs, batch);
        }
        return batch;
    }

    private void EvaluateOwnerMigrationsUnlocked(long nowMs, EntityOutboundBatch batch)
    {
        if (!TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
            return;
        long holdMs = (long)Math.Round(_options.OwnerHysteresisSeconds * 1000.0);
        double exitSq = EffectiveExitMeters() * EffectiveExitMeters();
        foreach (EntityRecord root in _entities.Values
                     .Where(e => !parentMap.ContainsKey(e.NetId)).ToList())
        {
            if (root.ServerOwned || string.IsNullOrWhiteSpace(root.OwnerPeerId)) continue;
            bool ownerValid = _peers.TryGetValue(root.OwnerPeerId, out EntityPeerSample? owner) &&
                              owner.EntityCapable && owner.BucketId == root.Bucket &&
                              DistSq(root.X, root.Y, root.Z, owner.X, owner.Y, owner.Z) <= exitSq;
            if (ownerValid)
            {
                root.OwnerOutOfRangeSinceMs = 0;
                continue;
            }
            if (root.OwnerOutOfRangeSinceMs == 0)
                root.OwnerOutOfRangeSinceMs = nowMs;
            if (nowMs - root.OwnerOutOfRangeSinceMs < holdMs) continue;

            EntityPeerSample? candidate = FindBestOwnerCandidateUnlocked(root, root.OwnerPeerId);
            if (candidate is not null)
            {
                SetRootOwnerUnlocked(root, candidate.PlayerId, root.Origin,
                    Snet2OwnerTransferReason.OutOfRange, batch, nowMs);
                continue;
            }

            if (root.Origin == Snet2EntityOrigin.Ambient)
            {
                DeleteGroupUnlocked(root, Snet2EntityDespawnReason.AmbientNoScope, batch, nowMs);
            }
            else
            {
                SetRootOwnerUnlocked(root, "", root.Origin,
                    Snet2OwnerTransferReason.OutOfRange, batch, nowMs);
                if (root.Origin == Snet2EntityOrigin.Script)
                    root.ServerOwned = true;
            }
        }
    }
}
