namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private void DeleteEntityUnlocked(
        EntityRecord entity,
        Snet2EntityDespawnReason reason,
        EntityOutboundBatch batch)
    {
        if (!_entities.ContainsKey(entity.NetId)) return;
        EmitDespawn(batch, entity, reason);
        _despawnCount++;
        LogEventUnlocked(
            $"ENTITY_DESPAWN net=0x{entity.NetId:x8} owner={entity.OwnerPeerId} " +
            $"epoch={entity.OwnerEpoch} origin={entity.Origin} kind={entity.Kind} reason={reason}");
        uint netId = entity.NetId;

        foreach (EntityRecord other in _entities.Values)
        {
            if (other.NetId == netId) continue;
            other.Seats.RemoveAll(s => s.OccupantKind == 1 && s.EntityNetId == netId);
            if (other.LinkedNetId == netId) other.LinkedNetId = 0;
        }
        foreach (string peerId in _peerSeats.Where(kv => kv.Value.NetId == netId)
                     .Select(kv => kv.Key).ToList())
            _peerSeats.Remove(peerId);
        _entities.Remove(netId);
    }

    private void DeleteGroupUnlocked(
        EntityRecord root,
        Snet2EntityDespawnReason reason,
        EntityOutboundBatch batch,
        long nowMs)
    {
        if (!_entities.ContainsKey(root.NetId)) return;
        var targets = new List<uint> { root.NetId };
        if (TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
        {
            var children = new Dictionary<uint, List<uint>>();
            foreach (var kv in parentMap)
            {
                if (!children.TryGetValue(kv.Value, out List<uint>? list))
                    children[kv.Value] = list = new List<uint>();
                list.Add(kv.Key);
            }
            var queue = new Queue<uint>();
            queue.Enqueue(root.NetId);
            var seen = new HashSet<uint> { root.NetId };
            while (queue.Count > 0)
            {
                uint id = queue.Dequeue();
                if (!children.TryGetValue(id, out List<uint>? list)) continue;
                foreach (uint child in list)
                {
                    if (!seen.Add(child)) continue;
                    targets.Add(child);
                    queue.Enqueue(child);
                }
            }
        }
        foreach (uint netId in targets)
        {
            if (_entities.TryGetValue(netId, out EntityRecord? entity))
                DeleteEntityUnlocked(entity, reason, batch);
        }
        _ = nowMs;
    }

    private void EvaluatePlayerOrphansUnlocked(long nowMs, EntityOutboundBatch batch)
    {
        if (!TryBuildParentMapUnlocked(0, null, null, requireReferences: false, out Dictionary<uint, uint> parentMap))
            return;
        long timeoutMs = (long)Math.Round(Math.Max(0, _options.PlayerVehicleOrphanTimeoutSeconds) * 1000.0);
        int maxPerPeer = Math.Max(1, _options.MaxOrphanPlayerVehiclesPerPeer);

        foreach (EntityRecord entity in _entities.Values
                     .Where(e => !parentMap.ContainsKey(e.NetId)).ToList())
        {
            if (entity.Origin != Snet2EntityOrigin.Player || entity.Kind != Snet2EntityKind.Vehicle)
                continue;
            bool empty = entity.Seats.Count == 0;
            bool noScope = entity.InScopePeers.Count == 0;
            bool orphan = empty && noScope;
            if (!orphan)
            {
                entity.OrphanSinceMs = 0;
                entity.OrphanOwnerPeerId = "";
                continue;
            }

            if (entity.OrphanSinceMs == 0)
            {
                entity.OrphanSinceMs = nowMs;
                entity.OrphanOwnerPeerId = !string.IsNullOrWhiteSpace(entity.OwnerPeerId)
                    ? entity.OwnerPeerId
                    : entity.LastOwnerPeerId;
            }
            if (timeoutMs > 0 && nowMs - entity.OrphanSinceMs >= timeoutMs)
                DeleteGroupUnlocked(entity, Snet2EntityDespawnReason.Destroyed, batch, nowMs);
        }

        foreach (var group in _entities.Values
                     .Where(e => e.Origin == Snet2EntityOrigin.Player &&
                                 e.Kind == Snet2EntityKind.Vehicle &&
                                 e.OrphanSinceMs != 0 &&
                                 e.Seats.Count == 0 &&
                                 e.InScopePeers.Count == 0)
                     .GroupBy(e => e.OrphanOwnerPeerId, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > maxPerPeer)
                     .ToList())
        {
            foreach (EntityRecord oldest in group
                         .OrderBy(e => e.OrphanSinceMs)
                         .ThenBy(e => e.CreatedMs)
                         .Take(group.Count() - maxPerPeer)
                         .ToList())
            {
                DeleteGroupUnlocked(oldest, Snet2EntityDespawnReason.Destroyed, batch, nowMs);
            }
        }
    }
}
