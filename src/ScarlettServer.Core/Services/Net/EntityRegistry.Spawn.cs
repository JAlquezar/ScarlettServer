namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private bool AllowSpawnRateUnlocked(string peerId, long nowMs)
    {
        if (!_spawnRates.TryGetValue(peerId, out var window) || nowMs - window.WindowStartMs >= 1000)
        {
            window = (nowMs, 0);
            _spawnRates[peerId] = window;
        }
        if (window.Count >= _options.SpawnRequestsPerSecondPerPeer)
            return false;
        _spawnRates[peerId] = (window.WindowStartMs, window.Count + 1);
        return true;
    }

    private void AddSpawnPermit(
        EntityOutboundBatch batch,
        string peerId,
        Snet2EntitySpawnReq request,
        Snet2SpawnPermitResult result,
        uint netId = 0,
        uint ownerEpoch = 0)
    {
        byte[] payload = Snet2EntityCodecs.EncodeSpawnPermit(new Snet2SpawnPermit
        {
            RequestId = request.RequestId,
            NetId = netId,
            OwnerEpoch = ownerEpoch,
            Result = result,
            Kind = request.Kind,
            Origin = request.Origin,
        });
        Add(batch, peerId, Snet2Tag.SpawnPermit, payload, reliable: true);
    }

    private int CountAmbientInAreaUnlocked(
        int bucket, Snet2EntityKind kind, double x, double y)
    {
        int cx = (int)Math.Floor(x / AmbientCellSizeMeters);
        int cy = (int)Math.Floor(y / AmbientCellSizeMeters);
        int count = 0;
        foreach (EntityRecord e in _entities.Values)
        {
            if (e.Origin != Snet2EntityOrigin.Ambient || e.Kind != kind || e.Bucket != bucket)
                continue;
            int ex = (int)Math.Floor(e.X / AmbientCellSizeMeters);
            int ey = (int)Math.Floor(e.Y / AmbientCellSizeMeters);
            if (Math.Abs(ex - cx) <= 1 && Math.Abs(ey - cy) <= 1) count++;
        }
        return count;
    }

    public EntityOutboundBatch HandleSpawnRequest(
        EntityPeerSample requester,
        Snet2EntitySpawnReq request,
        bool isSpawnPermitHolder,
        long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!requester.EntityCapable || string.IsNullOrWhiteSpace(requester.PlayerId))
                return batch;

            if (!AllowSpawnRateUnlocked(requester.PlayerId, nowMs))
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.RateLimit);
                return batch;
            }

            bool kindOk = request.Kind is Snet2EntityKind.Vehicle or Snet2EntityKind.Ped;
            bool originOk = request.Origin is Snet2EntityOrigin.Ambient or Snet2EntityOrigin.Player;
            if (!kindOk || !originOk)
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.NotSpawner);
                return batch;
            }

            if (request.ModelHash == 0 ||
                request.Metadata.Length > MaxMetadataBytes ||
                (request.Flags & ~1) != 0 ||
                !IsFinitePosition(request.X, request.Y, request.Z))
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.Model);
                return batch;
            }

            if (request.Origin == Snet2EntityOrigin.Ambient && !isSpawnPermitHolder)
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.NotSpawner);
                return batch;
            }

            double spawnDistSq = DistSq(requester.X, requester.Y, requester.Z, request.X, request.Y, request.Z);
            if (spawnDistSq > _options.ScopeEnterMeters * _options.ScopeEnterMeters)
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.Scope);
                return batch;
            }

            if (request.Origin == Snet2EntityOrigin.Ambient)
            {
                int max = request.Kind == Snet2EntityKind.Vehicle
                    ? _options.AmbientMaxVehiclesPerArea
                    : _options.AmbientMaxPedsPerArea;
                if (CountAmbientInAreaUnlocked(requester.BucketId, request.Kind, request.X, request.Y) >= max)
                {
                    AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.Quota);
                    return batch;
                }
            }

            uint netId = AllocateNetIdUnlocked();
            if (netId == 0)
            {
                AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.RateLimit);
                return batch;
            }

            var entity = new EntityRecord
            {
                NetId = netId,
                Bucket = requester.BucketId,
                Kind = request.Kind,
                Origin = request.Origin,
                ModelHash = request.ModelHash,
                OwnerPeerId = requester.PlayerId,
                OwnerEpoch = 1,
                X = request.X,
                Y = request.Y,
                Z = request.Z,
                YawRad = request.HeadingRad,
                Health = request.Health,
                Metadata = CloneBytes(request.Metadata),
                IsTrailer = (request.Flags & 1) != 0,
                ServerOwned = false,
                CreatedMs = nowMs,
                LastUpdateMs = nowMs,
                LastOwnerChangeMs = nowMs,
                LastOwnerPeerId = requester.PlayerId,
            };
            _entities[netId] = entity;

            AddSpawnPermit(batch, requester.PlayerId, request, Snet2SpawnPermitResult.Granted, netId, entity.OwnerEpoch);
            UpdateNewEntityScopeUnlocked(entity, requester, nowMs, batch);
        }
        return batch;
    }
}
