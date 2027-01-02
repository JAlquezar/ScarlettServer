namespace ScarlettServer.Services.Net;

/// <summary>Who may add an entity, and how many.</summary>
public sealed partial class EntityRegistry
{
    private const int MaxRememberedRequests = 64;

    public EntityOutboundBatch HandleSpawn(string playerId, Snet2EntitySpawnReq req, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!TryActor(playerId, out Peer p)) return batch;
            // The same request twice (a retry after a cut) must not create two vehicles.
            if (p.Requests.TryGetValue(req.RequestId, out uint known) && _entities.TryGetValue(known, out Entity? done))
            {
                // Meanwhile it may have changed hands. Saying "granted" without giving it back would leave two owners.
                bool taken = !Same(done.Owner, p.Id);
                bool lost = taken && (done.IsAmbient || done.Players.Values.Any(id => !Same(id, p.Id)));
                if (taken && !lost) SetOwner(RootOf(done), p.Id, Snet2OwnerTransferReason.Spawn, nowMs, batch);
                SendPermit(p, req, lost ? Snet2SpawnPermitResult.Quota : Snet2SpawnPermitResult.Granted, lost ? null : done, batch);
                return batch;
            }

            Snet2SpawnPermitResult result = Judge(p, req, nowMs, batch);
            if (result != Snet2SpawnPermitResult.Granted)
            {
                _counters.Denied++;
                SendPermit(p, req, result, null, batch);
                NoteRequest(p, req, result, null);
                return batch;
            }

            Entity e = Create(p, req, nowMs);
            if (p.Requests.Count >= MaxRememberedRequests) p.Requests.Clear();
            p.Requests[req.RequestId] = e.NetId;
            _counters.Granted++;
            SendPermit(p, req, result, e, batch);
            NoteRequest(p, req, result, e);
            if (e.IsAmbient) return batch;
            Log?.Invoke($"vehicle net=0x{e.NetId:x8} owner={p.Id} model=0x{e.ModelHash:x}");
            // The others already see the driver: do not make them wait for the next pass.
            foreach (Peer viewer in _peers.Values)
                if (viewer.Capable && viewer.Bucket == e.Bucket && !Same(viewer.Id, p.Id) && Distance(e, viewer) <= _opt.PlayerEnterMeters
                    && e.Scope.Add(viewer.Id))
                    Show(e, viewer, batch);
        }
        return batch;
    }

    private Snet2SpawnPermitResult Judge(Peer p, Snet2EntitySpawnReq req, long nowMs, EntityOutboundBatch batch)
    {
        if (!p.Spawns.TryTake(nowMs, _opt.SpawnsPerSecond)) return Snet2SpawnPermitResult.RateLimit;
        if (req.ModelHash == 0 || req.Metadata.Length > Snet2EntityCodecs.MaxMetadataBytes) return Snet2SpawnPermitResult.Model;
        if (!IsSane(req.X, req.Y, req.Z)) return Snet2SpawnPermitResult.Scope;
        if (_entities.Count >= _opt.MaxEntities) return Snet2SpawnPermitResult.Quota;
        return req.Origin switch
        {
            Snet2EntityOrigin.Player => JudgePlayerVehicle(p, req, batch),
            Snet2EntityOrigin.Ambient => JudgeAmbient(p, req, batch),
            // Only the server's own bots, to test. A client cannot choose this origin.
            Snet2EntityOrigin.Script when p.IsBot => _entities.Values.Count(e => Same(e.Creator, p.Id)) < _opt.ScriptEntitiesPerBot
                ? Snet2SpawnPermitResult.Granted : Snet2SpawnPermitResult.Quota,
            _ => Snet2SpawnPermitResult.NotSpawner,
        };
    }

    private Snet2SpawnPermitResult JudgePlayerVehicle(Peer p, Snet2EntitySpawnReq req, EntityOutboundBatch batch)
    {
        if (req.Kind != Snet2EntityKind.Vehicle) return Snet2SpawnPermitResult.NotSpawner;
        if (Distance(req.X, req.Y, req.Z, p.X, p.Y, p.Z) > _opt.SpawnReachMeters) return Snet2SpawnPermitResult.Scope;
        List<Entity> own = _entities.Values
            .Where(e => e.Origin == Snet2EntityOrigin.Player && e.Kind == Snet2EntityKind.Vehicle && Same(e.Creator, p.Id))
            .OrderBy(e => e.CreatedMs).ThenBy(e => e.NetId).ToList();
        if (own.Count < _opt.PlayerVehiclesPerPeer) return Snet2SpawnPermitResult.Granted;
        Entity? oldest = own.FirstOrDefault(e => e.Players.Count == 0);
        if (oldest is null) return Snet2SpawnPermitResult.Quota;
        DeleteGroup(oldest, Snet2EntityDespawnReason.Destroyed, batch);
        return Snet2SpawnPermitResult.Granted;
    }

    private Snet2SpawnPermitResult JudgeAmbient(Peer p, Snet2EntitySpawnReq req, EntityOutboundBatch batch)
    {
        var flags = (Snet2SpawnFlags)req.Flags;
        bool onlyInAll = flags.HasFlag(Snet2SpawnFlags.Trailer)
            || (req.Kind == Snet2EntityKind.Ped && !flags.HasFlag(Snet2SpawnFlags.Seated));
        if (!p.CanSimulate || _mode < (onlyInAll ? EntityAuthorityMode.All : EntityAuthorityMode.Traffic)) return Snet2SpawnPermitResult.NotSpawner;
        if (flags.HasFlag(Snet2SpawnFlags.Pursuit)) return JudgePursuit(p, req);
        if (IsUnwanted(p.Bucket, req.Kind, flags.HasFlag(Snet2SpawnFlags.Seated), req.X, req.Y, req.Z)) return Snet2SpawnPermitResult.NotSpawner;
        (int, int, int) cell = CellOf(p.Bucket, req.X, req.Y);
        if (!_cells.TryGetValue(cell, out string? holder) || !Same(holder, p.Id)) return Snet2SpawnPermitResult.NotSpawner;

        bool vehicle = req.Kind == Snet2EntityKind.Vehicle;
        int owned = 0, here = 0;
        foreach (Entity e in _entities.Values)
        {
            if (!e.IsAmbient || e.IsPursuit || e.Kind != req.Kind) continue;
            if (Same(e.Owner, p.Id)) owned++;
            if (CellOf(e.Bucket, e.X, e.Y) == cell) here++;
        }
        bool cellFull = here >= (vehicle ? _opt.AmbientVehiclesPerCell : _opt.AmbientPedsPerCell);
        List<Peer> beside = vehicle ? Beside(p, req) : [], full = beside.FindAll(v => v.CarRoom <= 0);
        if (cellFull || full.Count > 0 || owned >= (vehicle ? _opt.AmbientVehiclesPerOwner : _opt.AmbientPedsPerOwner))
        {
            if (FarthestAmbient(p, req, cellFull ? cell : null, full) is not { } far) return Snet2SpawnPermitResult.Quota;
            foreach (Peer v in beside) if (HasInSight(v, far)) v.CarRoom++;
            DeleteGroup(far, Snet2EntityDespawnReason.AmbientNoScope, batch, "gave its place");
        }
        // Until the next pass counts them again.
        foreach (Peer v in beside) v.CarRoom--;
        return Snet2SpawnPermitResult.Granted;
    }

    /// <summary>
    /// What went away keeps its place in the quota until it is very far, and then the street around the players would have to wait
    /// for it. The one that everybody is farthest from gives its place to one that is clearly closer. Never one that somebody has near.
    /// At speed, what counts is where each one will be in a moment: what was left behind goes first, and what comes gets its place.
    /// </summary>
    /// <param name="full">Those with no room for it: what leaves has to be something that they have too.</param>
    private Entity? FarthestAmbient(Peer p, Snet2EntitySpawnReq req, (int, int, int)? cell, List<Peer> full)
    {
        List<Peer> people = _peers.Values.Where(o => o.Capable && o.Bucket == p.Bucket).ToList();
        double limit = Math.Max(_opt.AmbientUnseenMeters, people.Min(o => Soon(req.X, req.Y, req.Z, 0, 0, o)) + _opt.AmbientReplaceMeters);
        return _entities.Values
            .Where(e => e.IsAmbient && !e.IsPursuit && !Waits(e) && e.Kind == req.Kind && e.Parent == 0 && e.Players.Count == 0 && Same(e.Owner, p.Id)
                && (cell is null || CellOf(e.Bucket, e.X, e.Y) == cell) && full.TrueForAll(v => HasInSight(v, e)))
            .Select(e => (Entity: e, Soon: people.Min(o => Soon(e, o)), Meters: people.Min(o => Distance(e, o))))
            .Where(c => c.Soon > limit && c.Meters > (c.Soon > c.Meters + _opt.AmbientReplaceMeters ? _opt.AmbientPassedMeters : _opt.AmbientUnseenMeters))
            .OrderByDescending(c => c.Soon).ThenBy(c => c.Entity.NetId)
            .Select(c => c.Entity).FirstOrDefault();
    }

    /// <summary>The police of a player exists only in the game of that player, wherever the chase goes.</summary>
    private Snet2SpawnPermitResult JudgePursuit(Peer p, Snet2EntitySpawnReq req)
    {
        if (!AcceptPursuit || p.Wanted <= 0) return Snet2SpawnPermitResult.NotSpawner;
        if (Distance(req.X, req.Y, req.Z, p.X, p.Y, p.Z) > _opt.AmbientEnterMeters) return Snet2SpawnPermitResult.Scope;
        int owned = _entities.Values.Count(e => e.IsPursuit && e.Kind == req.Kind && Same(e.Owner, p.Id));
        return owned >= (req.Kind == Snet2EntityKind.Vehicle ? _opt.PursuitVehiclesPerOwner : _opt.PursuitPedsPerOwner)
            ? Snet2SpawnPermitResult.Quota : Snet2SpawnPermitResult.Granted;
    }

    private Entity Create(Peer p, Snet2EntitySpawnReq req, long nowMs)
    {
        var e = new Entity
        {
            NetId = NextNetId(), Bucket = p.Bucket, Kind = req.Kind, ModelHash = req.ModelHash, CreatedMs = nowMs,
            IsTrailer = ((Snet2SpawnFlags)req.Flags).HasFlag(Snet2SpawnFlags.Trailer),
            IsPursuit = req.Origin == Snet2EntityOrigin.Ambient && ((Snet2SpawnFlags)req.Flags).HasFlag(Snet2SpawnFlags.Pursuit),
            Origin = req.Origin, Creator = p.Id, MadeBy = req.Origin == Snet2EntityOrigin.Ambient ? p.Id : "", Owner = p.Id, OwnerSinceMs = nowMs, LastPoseMs = nowMs, UnseatedSinceMs = nowMs, UsedMs = nowMs,
            X = req.X, Y = req.Y, Z = req.Z, Yaw = req.HeadingRad, Health = req.Health, Metadata = req.Metadata,
        };
        e.Scope.Add(p.Id);
        e.Ready.Add(p.Id);
        _entities[e.NetId] = e;
        return e;
    }

    private uint NextNetId()
    {
        while (true)
        {
            uint id = _nextNetId++;
            if (_nextNetId < FirstNetId) _nextNetId = FirstNetId;
            if (!_entities.ContainsKey(id) && !_peers.Values.Any(p => p.OtherVehicleNetId == id)) return id;
        }
    }

    private static void SendPermit(Peer p, Snet2EntitySpawnReq req, Snet2SpawnPermitResult result, Entity? e, EntityOutboundBatch batch) =>
        batch.Add(p.Id, Snet2Tag.SpawnPermit, Snet2EntityCodecs.EncodeSpawnPermit(new Snet2SpawnPermit
        {
            RequestId = req.RequestId, NetId = e?.NetId ?? 0, OwnerEpoch = e?.Epoch ?? 0, Result = result, Kind = req.Kind, Origin = req.Origin,
        }), reliable: true);
}
