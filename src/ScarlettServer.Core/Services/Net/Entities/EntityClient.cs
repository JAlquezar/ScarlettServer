namespace ScarlettServer.Services.Net;

/// <summary>
/// Client side of the entity contract, without a game. Bots, the simulator and the load generator use it,
/// and it follows the same rules as EntityRules.h in ScarlettNet.
/// </summary>
public sealed class EntityClient(string selfId)
{
    public sealed class Copy
    {
        public required uint NetId { get; init; }
        public required Snet2EntityKind Kind { get; init; }
        public required ulong ModelHash { get; init; }
        public Snet2EntityOrigin Origin { get; set; }
        public string Owner { get; set; } = "";
        public uint Epoch { get; set; }
        public uint LastSequence { get; set; }
        public uint NextSequence { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double Yaw { get; set; }
        public double Pitch { get; set; }
        public double Roll { get; set; }
        public double VelX { get; set; }
        public double VelY { get; set; }
        public double VelZ { get; set; }
        public float Steer { get; set; }
        public uint StateFlags { get; set; } = 1;
        public uint Scenario { get; set; }
        public byte[] Metadata { get; set; } = [];
        public bool IsTrailer { get; set; }
        public int Health { get; set; } = 1000;
        public uint LinkedNetId { get; set; }
        public Snet2SeatOccupant[] PedSeats { get; set; } = [];
        /// <summary>Exists in this client's game and has been reported.</summary>
        public bool Ready { get; set; }
        public long ReadyAtMs { get; set; }
        public long LastPoseMs { get; set; }
        public long LastSentMs { get; set; } = -100_000;
        public long LastDetailsMs { get; set; } = -100_000;
        public int RestPosesSent { get; set; }
        public bool Confirmed { get; set; } = true;
        public bool Moving => VelX * VelX + VelY * VelY > 0.01;
    }

    private const int ParkedPoseMs = 1000;
    // A stop is told at the usual pace a few times: without it the others would see the car go past for a second.
    private const int StopPoses = 3;
    private const int DetailsMs = 2000;
    private const int ConfirmMs = 5000;

    private readonly Dictionary<uint, Copy> _copies = [];
    private readonly Dictionary<uint, Snet2EntitySpawnReq> _requests = [];
    private readonly List<(Snet2Tlv Tlv, bool Reliable)> _out = [];
    private readonly List<Snet2EntityStateItem> _states = [];
    // The server remembers recent requests, so a restarted game must not repeat the same numbers.
    private uint _nextRequest = (uint)Random.Shared.Next(1, int.MaxValue);
    private long _confirmUntilMs;
    private bool _rulesSeen;

    public string SelfId => selfId;
    public EntityAuthorityMode Mode { get; private set; }
    public uint Generation { get; private set; }
    public bool ShareAmbient { get; private set; }
    public SyncRates Rates { get; private set; } = SyncRates.Normal;
    public int CellSizeMeters { get; private set; } = 160;
    public IReadOnlyList<Snet2EntityCell> OwnCells { get; private set; } = [];
    public IReadOnlyDictionary<uint, Copy> Copies => _copies;
    /// <summary>Time that this game takes to create something.</summary>
    public int CreateDelayMs { get; set; } = 250;
    public long PosesReceived { get; private set; }
    public long PosesDropped { get; private set; }
    public Action<Snet2EntitySpawnReq, Snet2SpawnPermit>? OnPermit { get; set; }
    public Action<Copy, Snet2EntityDamage>? OnDamage { get; set; }
    public Action<uint>? OnDenied { get; set; }

    public bool Owns(uint netId) => _copies.TryGetValue(netId, out Copy? c) && IsMine(c);
    public bool IsMine(Copy c) => string.Equals(c.Owner, selfId, StringComparison.OrdinalIgnoreCase);

    /// <summary>After a new connection the server repeats what is still valid. The rest is removed a few seconds later.</summary>
    public void OnNewSession(long nowMs)
    {
        foreach (Copy c in _copies.Values) c.Confirmed = false;
        // Same number: if the first one did arrive, the server answers with the vehicle it already made.
        foreach (Snet2EntitySpawnReq req in _requests.Values)
            Emit(Snet2Tag.EntitySpawnReq, Snet2EntityCodecs.EncodeEntitySpawnReq(req), reliable: true);
        _rulesSeen = false;
        _confirmUntilMs = nowMs + ConfirmMs;
    }

    /// <summary>Returns false when the message does not belong to the registry.</summary>
    public bool OnMessage(Snet2Tlv tlv, long nowMs)
    {
        switch ((Snet2Tag)tlv.Tag)
        {
            case Snet2Tag.EntityRules:
                if (Snet2EntityCodecs.TryDecodeEntityRules(tlv.Payload, out Snet2EntityRules rules)) ApplyRules(rules);
                return true;
            case Snet2Tag.EntityCreate:
                if (Snet2EntityCodecs.TryDecodeEntityCreate(tlv.Payload, out Snet2EntityCreate create)) ApplyCreate(create, nowMs);
                return true;
            case Snet2Tag.EntityDespawn:
                if (Snet2EntityCodecs.TryDecodeEntityDespawn(tlv.Payload, out Snet2EntityDespawn gone)) _copies.Remove(gone.NetId);
                return true;
            case Snet2Tag.OwnerTransfer:
                if (Snet2EntityCodecs.TryDecodeOwnerTransfer(tlv.Payload, out Snet2OwnerTransfer transfer)) ApplyTransfer(transfer);
                return true;
            case Snet2Tag.SpawnPermit:
                if (Snet2EntityCodecs.TryDecodeSpawnPermit(tlv.Payload, out Snet2SpawnPermit permit)) ApplyPermit(permit, nowMs);
                return true;
            case Snet2Tag.EntitySnapshot:
                if (Snet2EntityCodecs.TryDecodeEntitySnapshot(tlv.Payload, out Snet2EntitySnapshot pose)) ApplyPose(pose, nowMs);
                return true;
            case Snet2Tag.EntityDamage:
                if (Snet2EntityCodecs.TryDecodeEntityDamage(tlv.Payload, out Snet2EntityDamage hit)
                    && _copies.TryGetValue(hit.NetId, out Copy? target) && IsMine(target)) OnDamage?.Invoke(target, hit);
                return true;
            default:
                return false;
        }
    }

    public uint RequestSpawn(
        ulong model, double x, double y, double z, double heading,
        Snet2EntityOrigin origin = Snet2EntityOrigin.Player, Snet2EntityKind kind = Snet2EntityKind.Vehicle,
        Snet2SpawnFlags flags = Snet2SpawnFlags.None, byte[]? metadata = null)
    {
        var req = new Snet2EntitySpawnReq
        {
            RequestId = ++_nextRequest, Kind = kind, Origin = origin, Flags = (ushort)flags, ModelHash = model,
            X = x, Y = y, Z = z, HeadingRad = heading, Health = kind == Snet2EntityKind.Vehicle ? 1000 : 200, Metadata = metadata ?? [],
        };
        _requests[req.RequestId] = req;
        Emit(Snet2Tag.EntitySpawnReq, Snet2EntityCodecs.EncodeEntitySpawnReq(req), reliable: true);
        return req.RequestId;
    }

    public void Claim(uint netId, Snet2OwnerClaimReason reason) =>
        Emit(Snet2Tag.OwnerClaimReq, Snet2EntityCodecs.EncodeOwnerClaimReq(
            new Snet2OwnerClaimReq { NetId = netId, RequestId = ++_nextRequest, Reason = reason, RequestedSeat = 0 }), reliable: true);

    public void SendDamage(uint netId, Snet2EntityDamageKind kind, int amount, uint weapon = 0) =>
        Emit(Snet2Tag.EntityDamage, Snet2EntityCodecs.EncodeEntityDamage(
            new Snet2EntityDamage { NetId = netId, Kind = kind, Amount = (ushort)Math.Clamp(amount, 0, ushort.MaxValue), WeaponHash = weapon }), reliable: true);

    /// <summary>The game removed it (too far away, destroyed) or could not create it.</summary>
    public void Report(uint netId, Snet2EntityStateKind state)
    {
        if (!_copies.Remove(netId, out Copy? c)) return;
        _states.Add(new Snet2EntityStateItem(netId, c.Epoch, state));
    }

    public void SetPose(uint netId, double x, double y, double z, double yaw, double vx, double vy)
    {
        if (!_copies.TryGetValue(netId, out Copy? c)) return;
        c.X = x; c.Y = y; c.Z = z; c.Yaw = yaw; c.VelX = vx; c.VelY = vy;
    }

    /// <summary>One frame: finishes creations and takes out what has to be sent.</summary>
    public List<(Snet2Tlv Tlv, bool Reliable)> Step(long nowMs)
    {
        if (_confirmUntilMs != 0 && nowMs >= _confirmUntilMs)
        {
            _confirmUntilMs = 0;
            if (!_rulesSeen) Mode = EntityAuthorityMode.Off;
            foreach (uint id in _copies.Values.Where(c => !c.Confirmed).Select(c => c.NetId).ToList()) _copies.Remove(id);
        }
        foreach (Copy c in _copies.Values)
        {
            if (!c.Ready && nowMs >= c.ReadyAtMs)
            {
                c.Ready = true;
                _states.Add(new Snet2EntityStateItem(c.NetId, c.Epoch, Snet2EntityStateKind.Ready));
            }
            if (c.Ready && c.Confirmed && IsMine(c)) SendPoseIfDue(c, nowMs);
        }
        for (int i = 0; i < _states.Count; i += Snet2EntityCodecs.MaxStateItems)
            Emit(Snet2Tag.EntityState, Snet2EntityCodecs.EncodeEntityState(_states.Skip(i).Take(Snet2EntityCodecs.MaxStateItems).ToList()), reliable: true);
        _states.Clear();
        var ready = new List<(Snet2Tlv, bool)>(_out);
        _out.Clear();
        return ready;
    }

    private void SendPoseIfDue(Copy c, long nowMs)
    {
        int every = !c.Moving && c.RestPosesSent >= StopPoses ? ParkedPoseMs : 1000 / (c.Origin == Snet2EntityOrigin.Ambient ? Rates.Traffic : Rates.Cars);
        if (nowMs - c.LastSentMs < every) return;
        c.LastSentMs = nowMs;
        c.RestPosesSent = c.Moving ? 0 : c.RestPosesSent + 1;
        bool details = nowMs - c.LastDetailsMs >= DetailsMs;
        if (details) c.LastDetailsMs = nowMs;
        Emit(Snet2Tag.EntitySnapshot, Snet2EntityCodecs.EncodeEntitySnapshot(new Snet2EntitySnapshot
        {
            NetId = c.NetId, OwnerEpoch = c.Epoch, Sequence = ++c.NextSequence, SentMs = (ushort)nowMs,
            X = c.X, Y = c.Y, Z = c.Z, YawRaw = c.Yaw, PitchDeg = c.Pitch, RollDeg = c.Roll,
            VelX = c.VelX, VelY = c.VelY, VelZ = c.VelZ, Health = c.Health, Steer = c.Steer,
            FwdSpeed = (float)Math.Sqrt(c.VelX * c.VelX + c.VelY * c.VelY), StateFlags = c.StateFlags, Scenario = c.Scenario,
            LinkedNetId = c.LinkedNetId, SeatOccupants = details && c.Kind == Snet2EntityKind.Vehicle ? c.PedSeats : null,
        }), reliable: false);
    }

    private void Emit(Snet2Tag tag, byte[] payload, bool reliable) => _out.Add((new Snet2Tlv((byte)tag, payload), reliable));

    private void ApplyRules(Snet2EntityRules r)
    {
        if (r.Generation != Generation || r.Mode == EntityAuthorityMode.Off)
        {
            _copies.Clear();
            _requests.Clear();
            _states.Clear();
        }
        _rulesSeen = true;
        Mode = r.Mode;
        Generation = r.Generation;
        if (Mode != EntityAuthorityMode.Off) _states.Add(new Snet2EntityStateItem(0, Generation, Snet2EntityStateKind.Ready)); // accepts the offer
        ShareAmbient = r.ShareAmbient;
        if (r.Rates != default) Rates = r.Rates;
        OwnCells = r.OwnCells;
        if (r.CellSizeMeters > 0) CellSizeMeters = r.CellSizeMeters;
    }

    private void ApplyCreate(Snet2EntityCreate m, long nowMs)
    {
        if (!_copies.TryGetValue(m.NetId, out Copy? c))
        {
            _copies[m.NetId] = c = new Copy { NetId = m.NetId, Kind = m.Kind, ModelHash = m.ModelHash, ReadyAtMs = nowMs + CreateDelayMs };
        }
        else if (c.Ready)
        {
            // The server forgot that we have it, for example after a new connection.
            c.Ready = false;
            c.ReadyAtMs = nowMs;
        }
        c.Confirmed = true;
        // A pose can overtake this message and bring a newer owner. The entity is still valid.
        if (m.OwnerEpoch < c.Epoch) return;
        bool kept = IsMine(c) && c.Epoch == m.OwnerEpoch;
        c.Origin = m.Origin;
        SetOwner(c, m.OwnerPeerId, m.OwnerEpoch);
        if (kept) return;
        c.X = m.X; c.Y = m.Y; c.Z = m.Z; c.Yaw = m.YawRaw; c.VelX = m.VelX; c.VelY = m.VelY; c.VelZ = m.VelZ;
        (c.Pitch, c.Roll, c.Steer, c.StateFlags, c.Scenario) = (m.PitchDeg, m.RollDeg, m.Steer, m.StateFlags, m.Scenario);
        c.Metadata = m.Metadata;
        c.IsTrailer = m.IsTrailer;
        c.Health = m.Health;
        c.LinkedNetId = m.LinkedNetId;
        c.PedSeats = m.SeatOccupants.Where(s => s.OccupantKind == 1).ToArray();
        c.LastPoseMs = nowMs;
    }

    private void ApplyTransfer(Snet2OwnerTransfer t)
    {
        if (t.Reason == Snet2OwnerTransferReason.Denied) OnDenied?.Invoke(t.NetId);
        if (!_copies.TryGetValue(t.NetId, out Copy? c))
        {
            // Our "gone" crossed with this change, so the server discarded it as old. Say it again.
            if (t.Reason != Snet2OwnerTransferReason.Denied) _states.Add(new Snet2EntityStateItem(t.NetId, t.OwnerEpoch, Snet2EntityStateKind.Gone));
            return;
        }
        if (t.OwnerEpoch < c.Epoch) return;
        c.Origin = t.Origin;
        SetOwner(c, t.OwnerPeerId, t.OwnerEpoch);
    }

    private static void SetOwner(Copy c, string owner, uint epoch)
    {
        if (c.Epoch != epoch)
        {
            c.LastSequence = 0;
            c.NextSequence = 0;
            c.LastSentMs = -100_000;
        }
        c.Epoch = epoch;
        c.Owner = owner;
    }

    private void ApplyPermit(Snet2SpawnPermit p, long nowMs)
    {
        if (!_requests.Remove(p.RequestId, out Snet2EntitySpawnReq? req)) return;
        if (p.Result == Snet2SpawnPermitResult.Granted)
        {
            _copies[p.NetId] = new Copy
            {
                NetId = p.NetId, Kind = req.Kind, ModelHash = req.ModelHash, Origin = req.Origin, Owner = selfId, Epoch = p.OwnerEpoch,
                X = req.X, Y = req.Y, Z = req.Z, Yaw = req.HeadingRad, Health = req.Health, Metadata = req.Metadata,
                IsTrailer = ((Snet2SpawnFlags)req.Flags).HasFlag(Snet2SpawnFlags.Trailer), Ready = true, LastPoseMs = nowMs,
            };
        }
        OnPermit?.Invoke(req, p);
    }

    private void ApplyPose(Snet2EntitySnapshot s, long nowMs)
    {
        if (!_copies.TryGetValue(s.NetId, out Copy? c) || s.OwnerEpoch < c.Epoch || (IsMine(c) && s.OwnerEpoch == c.Epoch))
        {
            PosesDropped++;
            return;
        }
        // The server already checked it: the notice of the new owner is still on its way.
        if (s.OwnerEpoch > c.Epoch) SetOwner(c, "?", s.OwnerEpoch);
        if (s.Sequence <= c.LastSequence) { PosesDropped++; return; }
        PosesReceived++;
        c.LastSequence = s.Sequence;
        c.X = s.X; c.Y = s.Y; c.Z = s.Z; c.Yaw = s.YawRaw; c.VelX = s.VelX; c.VelY = s.VelY; c.VelZ = s.VelZ;
        (c.Pitch, c.Roll, c.Steer, c.StateFlags, c.Scenario) = (s.PitchDeg, s.RollDeg, s.Steer, s.StateFlags, s.Scenario);
        if (s.Metadata is not null) c.Metadata = s.Metadata;
        c.Health = s.Health;
        c.LinkedNetId = s.LinkedNetId;
        if (s.SeatOccupants is not null) c.PedSeats = s.SeatOccupants;
        c.LastPoseMs = nowMs;
    }
}
