namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private bool AllowSpawnRateUnlocked(string peerId, Snet2EntityKind kind, long nowMs)
    {
        Dictionary<string, (long WindowStartMs, int Count)> rates =
            kind == Snet2EntityKind.Vehicle ? _vehicleSpawnRates : _pedSpawnRates;
        int limit = kind == Snet2EntityKind.Vehicle
            ? (_options.VehicleSpawnRequestsPerSecondPerPeer > 0
                ? _options.VehicleSpawnRequestsPerSecondPerPeer
                : _options.SpawnRequestsPerSecondPerPeer)
            : (_options.PedSpawnRequestsPerSecondPerPeer > 0
                ? _options.PedSpawnRequestsPerSecondPerPeer
                : _options.SpawnRequestsPerSecondPerPeer);
        if (!rates.TryGetValue(peerId, out var window) || nowMs - window.WindowStartMs >= 1000)
        {
            window = (nowMs, 0);
            rates[peerId] = window;
        }
        if (window.Count >= limit)
            return false;
        rates[peerId] = (window.WindowStartMs, window.Count + 1);
        return true;
    }

    private void AddSpawnPermit(
        EntityOutboundBatch batch,
        EntityPeerSample requester,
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
        Add(batch, requester.PlayerId, Snet2Tag.SpawnPermit, payload, reliable: true);
        switch (result)
        {
            case Snet2SpawnPermitResult.Granted: _spawnGrantedCount++; break;
            case Snet2SpawnPermitResult.Quota: _spawnQuotaCount++; break;
            case Snet2SpawnPermitResult.RateLimit: _spawnRateCount++; break;
            case Snet2SpawnPermitResult.NotSpawner: _spawnNotSpawnerCount++; break;
            case Snet2SpawnPermitResult.Model: _spawnModelCount++; break;
            case Snet2SpawnPermitResult.Scope: _spawnScopeCount++; break;
            default: _spawnOtherCount++; break;
        }
        LogEventUnlocked(
            $"SPAWN_PERMIT req={request.RequestId} net=0x{netId:x8} epoch={ownerEpoch} " +
            $"result={result} owner={requester.PlayerId} origin={request.Origin} kind={request.Kind}");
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

            _spawnReqCount++;
            LogEventUnlocked(
                $"SPAWN_REQ req={request.RequestId} net=0 owner={requester.PlayerId} " +
                $"origin={request.Origin} kind={request.Kind} model=0x{request.ModelHash:x16} " +
                $"pos=({request.X:0.00},{request.Y:0.00},{request.Z:0.00})");

            if (!AllowSpawnRateUnlocked(requester.PlayerId, request.Kind, nowMs))
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.RateLimit);
                return batch;
            }

            bool kindOk = request.Kind is Snet2EntityKind.Vehicle or Snet2EntityKind.Ped;
            bool originOk = request.Origin is Snet2EntityOrigin.Ambient or Snet2EntityOrigin.Player;
            if (!kindOk || !originOk)
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.NotSpawner);
                return batch;
            }

            if (request.ModelHash == 0 ||
                request.Metadata.Length > MaxMetadataBytes ||
                (request.Flags & ~1) != 0 ||
                !IsFinitePosition(request.X, request.Y, request.Z))
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.Model);
                return batch;
            }

            if (request.Origin == Snet2EntityOrigin.Ambient && !isSpawnPermitHolder)
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.NotSpawner);
                return batch;
            }

            double spawnDistSq = DistSq(requester.X, requester.Y, requester.Z, request.X, request.Y, request.Z);
            if (spawnDistSq > EffectiveEnterMeters() * EffectiveEnterMeters())
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.Scope);
                return batch;
            }

            if (request.Origin == Snet2EntityOrigin.Ambient)
            {
                int max = request.Kind == Snet2EntityKind.Vehicle
                    ? _options.AmbientMaxVehiclesPerArea
                    : _options.AmbientMaxPedsPerArea;
                if (CountAmbientInAreaUnlocked(requester.BucketId, request.Kind, request.X, request.Y) >= max)
                {
                    AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.Quota);
                    return batch;
                }
            }

            uint netId = AllocateNetIdUnlocked();
            if (netId == 0)
            {
                AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.RateLimit);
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

            AddSpawnPermit(batch, requester, request, Snet2SpawnPermitResult.Granted, netId, entity.OwnerEpoch);
            LogEventUnlocked(
                $"ENTITY_CREATE net=0x{entity.NetId:x8} owner={entity.OwnerPeerId} epoch={entity.OwnerEpoch} " +
                $"origin={entity.Origin} kind={entity.Kind} mode=new-spawn");
            UpdateNewEntityScopeUnlocked(entity, requester, nowMs, batch);
        }
        return batch;
    }
}
