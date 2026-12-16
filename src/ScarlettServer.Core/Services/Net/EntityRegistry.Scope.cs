namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private double EffectiveEnterMeters() =>
        _options.HardScopeMeters > 0
            ? Math.Min(_options.ScopeEnterMeters, _options.HardScopeMeters)
            : _options.ScopeEnterMeters;

    private double EffectiveExitMeters() =>
        _options.HardScopeMeters > 0
            ? Math.Min(_options.ScopeExitMeters, _options.HardScopeMeters)
            : _options.ScopeExitMeters;

    public EntityOutboundBatch Tick(IReadOnlyList<EntityPeerSample> peers, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            _peers.Clear();
            foreach (EntityPeerSample p in peers)
            {
                if (!string.IsNullOrWhiteSpace(p.PlayerId) && p.EntityCapable)
                    _peers[p.PlayerId] = p;
            }

            UpdateScopeUnlocked(nowMs, batch);
            EvaluateOwnerMigrationsUnlocked(nowMs, batch);
            EvaluatePlayerOrphansUnlocked(nowMs, batch);
            EmitPeriodicUnlocked(nowMs);
        }
        return batch;
    }

    private void UpdateNewEntityScopeUnlocked(
        EntityRecord entity,
        EntityPeerSample requester,
        long nowMs,
        EntityOutboundBatch batch)
    {
        var peers = new Dictionary<string, EntityPeerSample>(_peers, StringComparer.OrdinalIgnoreCase)
        {
            [requester.PlayerId] = requester,
        };
        foreach (EntityPeerSample peer in peers.Values)
        {
            if (!peer.EntityCapable || peer.BucketId != entity.Bucket) continue;
            double limit = entity.InScopePeers.Contains(peer.PlayerId)
                ? EffectiveExitMeters()
                : EffectiveEnterMeters();
            if (DistSq(entity.X, entity.Y, entity.Z, peer.X, peer.Y, peer.Z) > limit * limit) continue;
            entity.InScopePeers.Add(peer.PlayerId);
            EmitCreate(batch, peer.PlayerId, entity);
        }
    }

    private void UpdateScopeUnlocked(long nowMs, EntityOutboundBatch batch)
    {
        foreach (EntityRecord entity in _entities.Values)
        {
            var desired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (EntityPeerSample peer in _peers.Values)
            {
                if (!peer.EntityCapable || peer.BucketId != entity.Bucket) continue;
                double limit = entity.InScopePeers.Contains(peer.PlayerId)
                    ? EffectiveExitMeters()
                    : EffectiveEnterMeters();
                if (DistSq(entity.X, entity.Y, entity.Z, peer.X, peer.Y, peer.Z) <= limit * limit)
                    desired.Add(peer.PlayerId);
            }

            foreach (string peerId in entity.InScopePeers.ToList())
            {
                if (desired.Contains(peerId)) continue;
                entity.InScopePeers.Remove(peerId);
                LogEventUnlocked(
                    $"SCOPE_EXIT peer={peerId} net=0x{entity.NetId:x8} owner={entity.OwnerPeerId}");
                byte[] payload = Snet2EntityCodecs.EncodeEntityDespawn(new Snet2EntityDespawn
                {
                    NetId = entity.NetId,
                    Reason = Snet2EntityDespawnReason.ScopeExit,
                });
                Add(batch, peerId, Snet2Tag.EntityDespawn, payload, reliable: true);
            }

            foreach (string peerId in desired)
            {
                if (!entity.InScopePeers.Add(peerId)) continue;
                EmitCreate(batch, peerId, entity);
            }
        }
    }
}
