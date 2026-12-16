namespace ScarlettServer.Services.Net;

public sealed record EntityRegistryOptions(
    int AmbientMaxVehiclesPerArea = 24,
    int AmbientMaxPedsPerArea = 32,
    double ScopeEnterMeters = 400,
    double ScopeExitMeters = 450,
    double OwnerHysteresisSeconds = 2,
    int PlayerVehicleOrphanTimeoutSeconds = 90,
    int MaxOrphanPlayerVehiclesPerPeer = 4,
    int SpawnRequestsPerSecondPerPeer = 12,
    double MaxEntityCoordinateMeters = 20000,
    double HardScopeMeters = 0,
    int VehicleSpawnRequestsPerSecondPerPeer = -1,
    int PedSpawnRequestsPerSecondPerPeer = -1)
{
    public static EntityRegistryOptions FromConfig(ScarlettServer.ServerConfig cfg) => new(
        cfg.AmbientMaxVehiclesPerArea,
        cfg.AmbientMaxPedsPerArea,
        cfg.ScopeEnterMeters,
        cfg.ScopeExitMeters,
        cfg.OwnerHysteresisSeconds,
        cfg.PlayerVehicleOrphanTimeoutSeconds,
        cfg.MaxOrphanPlayerVehiclesPerPeer,
        cfg.EntitySpawnRequestsPerSecondPerPeer,
        cfg.MaxEntityCoordinateMeters,
        cfg.ScopeRadiusMeters,
        cfg.EntitySpawnVehicleRequestsPerSecondPerPeer,
        cfg.EntitySpawnPedRequestsPerSecondPerPeer);
}

public sealed record EntityPeerSample(
    string PlayerId,
    int BucketId,
    double X,
    double Y,
    double Z,
    bool EntityCapable = true,
    double LatencyMs = 0.0);

public sealed record EntityOutboundMessage(
    string PlayerId,
    byte Tag,
    byte[] Payload,
    bool Reliable);

public sealed class EntityOutboundBatch
{
    public List<EntityOutboundMessage> Messages { get; } = new();
    public bool IsEmpty => Messages.Count == 0;
}

public sealed record EntityRegistryView(
    uint NetId,
    int Bucket,
    Snet2EntityKind Kind,
    Snet2EntityOrigin Origin,
    string OwnerPeerId,
    uint OwnerEpoch,
    IReadOnlyList<Snet2SeatOccupant> Seats,
    uint LinkedNetId,
    uint LastSequence,
    bool ServerOwned,
    int InScopePeerCount,
    string LastOwnerPeerId,
    long OrphanSinceMs);

/// <summary>
/// Server-authoritative entity table: one global NetId space, per-entity owner/epoch,
/// scope, spawn gives, orphan TTL and in-memory locking. It never performs network I/O;
/// every public operation returns an EntityOutboundBatch to be dispatched by the relay
/// after the lock is released.
/// </summary>
public sealed partial class EntityRegistry
{
    private const int MaxSeatsPerEntity = 8;
    private const int MaxMetadataBytes = 4096;
    private const double AmbientCellSizeMeters = 256.0;

    private sealed class EntityRecord
    {
        public uint NetId;
        public int Bucket;
        public Snet2EntityKind Kind;
        public Snet2EntityOrigin Origin;
        public ulong ModelHash;
        public string OwnerPeerId = "";
        public uint OwnerEpoch = 1;
        public double X, Y, Z, YawRad, PitchDeg, RollDeg;
        public double VelX, VelY, VelZ;
        public int Health;
        public uint StateFlags;
        public uint Scenario;
        public float Steer;
        public float FwdSpeed;
        public uint LinkedNetId;
        public List<Snet2SeatOccupant> Seats = new();
        public byte[] Metadata = Array.Empty<byte>();
        public Snet2VehicleDamageNode? Damage;
        public bool IsTrailer;
        public bool ServerOwned;
        public uint LastSequence;
        public long CreatedMs;
        public long LastUpdateMs;
        public long LastOwnerChangeMs;
        public long LastDriverClaimMs;
        public string LastDriverClaimPeer = "";
        public long OwnerOutOfRangeSinceMs;
        public long OrphanSinceMs;
        public string LastOwnerPeerId = "";
        public string OrphanOwnerPeerId = "";
        public readonly HashSet<string> InScopePeers = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly record struct PeerSeat(uint NetId, int Seat);

    private readonly object _gate = new();
    private readonly EntityRegistryOptions _options;
    private readonly Dictionary<uint, EntityRecord> _entities = new();
    private readonly Dictionary<string, EntityPeerSample> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PeerSeat> _peerSeats = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long WindowStartMs, int Count)> _vehicleSpawnRates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long WindowStartMs, int Count)> _pedSpawnRates = new(StringComparer.OrdinalIgnoreCase);
    private uint _nextNetId = 1;
    private long _spawnReqCount;
    private long _spawnGrantedCount;
    private long _spawnQuotaCount;
    private long _spawnRateCount;
    private long _spawnNotSpawnerCount;
    private long _spawnModelCount;
    private long _spawnScopeCount;
    private long _spawnOtherCount;
    private long _ownerTransferCount;
    private long _childTransferCount;
    private long _despawnCount;
    private long _snapDropOwnerCount;
    private long _snapDropEpochCount;
    private long _snapDropSeqCount;
    private long _snapDropOtherCount;
    private long _snapDropWinOwner;
    private long _snapDropWinEpoch;
    private long _snapDropWinSeq;
    private long _snapDropWinOther;
    private long _lastDiscardSummaryMs;
    private long _nextSummaryMs;

    public Action<string>? Log { get; set; }

    public EntityRegistry(EntityRegistryOptions options) => _options = options;
    public EntityRegistryOptions Options => _options;

    private void LogEventUnlocked(string message) => Log?.Invoke("[ENTREG] " + message);

    private void NoteSnapshotDiscardUnlocked(
        int category, string reason, Snet2EntitySnapshot snapshot)
    {
        bool first;
        switch (category)
        {
            case 0:
                first = _snapDropOwnerCount == 0;
                _snapDropOwnerCount++;
                _snapDropWinOwner++;
                break;
            case 1:
                first = _snapDropEpochCount == 0;
                _snapDropEpochCount++;
                _snapDropWinEpoch++;
                break;
            case 2:
                first = _snapDropSeqCount == 0;
                _snapDropSeqCount++;
                _snapDropWinSeq++;
                break;
            default:
                first = _snapDropOtherCount == 0;
                _snapDropOtherCount++;
                _snapDropWinOther++;
                break;
        }
        if (first)
        {
            LogEventUnlocked(
                $"SNAP_DROP first reason={reason} net=0x{snapshot.NetId:x8} " +
                $"ownerEpoch={snapshot.OwnerEpoch} seq={snapshot.Sequence}");
        }
    }

    private void EmitPeriodicUnlocked(long nowMs)
    {
        if (_lastDiscardSummaryMs == 0) _lastDiscardSummaryMs = nowMs;
        if (nowMs >= _lastDiscardSummaryMs + 5000)
        {
            long windowTotal = _snapDropWinOwner + _snapDropWinEpoch + _snapDropWinSeq + _snapDropWinOther;
            if (windowTotal > 0)
            {
                LogEventUnlocked(
                    $"SNAP_DROP summary 5s owner={_snapDropWinOwner} epoch={_snapDropWinEpoch} " +
                    $"sequence={_snapDropWinSeq} other={_snapDropWinOther} " +
                    $"totals=({_snapDropOwnerCount},{_snapDropEpochCount},{_snapDropSeqCount},{_snapDropOtherCount})");
                _snapDropWinOwner = _snapDropWinEpoch = _snapDropWinSeq = _snapDropWinOther = 0;
            }
            _lastDiscardSummaryMs = nowMs;
        }

        if (_nextSummaryMs == 0) _nextSummaryMs = nowMs + 10_000;
        if (nowMs < _nextSummaryMs) return;
        _nextSummaryMs = nowMs + 10_000;
        if (_peers.Count == 0 && _entities.Count == 0) return;

        int ambient = 0, player = 0, script = 0, owners = 0, ownerless = 0, clones = 0;
        foreach (EntityRecord e in _entities.Values)
        {
            switch (e.Origin)
            {
                case Snet2EntityOrigin.Ambient: ambient++; break;
                case Snet2EntityOrigin.Player: player++; break;
                case Snet2EntityOrigin.Script: script++; break;
            }
            if (string.IsNullOrWhiteSpace(e.OwnerPeerId)) ownerless++;
            else owners++;
            foreach (string peerId in e.InScopePeers)
            {
                if (!string.Equals(peerId, e.OwnerPeerId, StringComparison.OrdinalIgnoreCase))
                    clones++;
            }
        }
        double srtt = 0.0;
        int latencySamples = 0;
        foreach (EntityPeerSample p in _peers.Values)
        {
            if (p.LatencyMs <= 0 || !double.IsFinite(p.LatencyMs)) continue;
            srtt += p.LatencyMs;
            latencySamples++;
        }
        if (latencySamples > 0) srtt /= latencySamples;
        long denied = _spawnQuotaCount + _spawnRateCount + _spawnNotSpawnerCount +
                      _spawnModelCount + _spawnScopeCount + _spawnOtherCount;
        LogEventUnlocked(
            $"SUMMARY 10s entities={_entities.Count} ambient={ambient} player={player} script={script} " +
            $"owners={owners} clones={clones} ownerless={ownerless} spawnReq={_spawnReqCount} permits=(G:{_spawnGrantedCount} " +
            $"Q:{_spawnQuotaCount} R:{_spawnRateCount} NS:{_spawnNotSpawnerCount} M:{_spawnModelCount} " +
            $"S:{_spawnScopeCount} O:{_spawnOtherCount}) denied={denied} snapDrop=({_snapDropOwnerCount}," +
            $"{_snapDropEpochCount},{_snapDropSeqCount},{_snapDropOtherCount}) " +
            $"transfers={_ownerTransferCount} children={_childTransferCount} despawns={_despawnCount} srtt={srtt:0}ms");
    }

    public bool TryGetEntity(uint netId, out EntityRegistryView view)
    {
        lock (_gate)
        {
            if (!_entities.TryGetValue(netId, out EntityRecord? e))
            {
                view = default!;
                return false;
            }
            view = new EntityRegistryView(
                e.NetId, e.Bucket, e.Kind, e.Origin, e.OwnerPeerId, e.OwnerEpoch,
                CloneSeats(e.Seats), e.LinkedNetId, e.LastSequence, e.ServerOwned,
                e.InScopePeers.Count, e.LastOwnerPeerId, e.OrphanSinceMs);
            return true;
        }
    }

    internal static void Add(
        EntityOutboundBatch batch, string peerId, Snet2Tag tag, byte[] payload, bool reliable)
    {
        if (!string.IsNullOrWhiteSpace(peerId))
            batch.Messages.Add(new EntityOutboundMessage(peerId, (byte)tag, payload, reliable));
    }

    private EntityRecord? FindUnlocked(uint netId) =>
        _entities.TryGetValue(netId, out EntityRecord? record) ? record : null;

    private uint AllocateNetIdUnlocked()
    {
        for (int i = 0; i < 1_000_000; i++)
        {
            uint id = _nextNetId++;
            if (_nextNetId == 0) _nextNetId = 1;
            if (id != 0 && !_entities.ContainsKey(id)) return id;
        }
        return 0;
    }

    private bool IsFinitePosition(double x, double y, double z) =>
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) &&
        Math.Abs(x) <= _options.MaxEntityCoordinateMeters &&
        Math.Abs(y) <= _options.MaxEntityCoordinateMeters &&
        Math.Abs(z) <= _options.MaxEntityCoordinateMeters;

    private static double DistSq(double ax, double ay, double az, double bx, double by, double bz)
    {
        double dx = ax - bx, dy = ay - by, dz = az - bz;
        return dx * dx + dy * dy + dz * dz;
    }

    private static bool IsValidSeatCount(int count) => count >= 0 && count <= MaxSeatsPerEntity;

    private static byte[] CloneBytes(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return Array.Empty<byte>();
        byte[] copy = new byte[bytes.Length];
        Buffer.BlockCopy(bytes, 0, copy, 0, bytes.Length);
        return copy;
    }

    private static List<Snet2SeatOccupant> CloneSeats(IReadOnlyList<Snet2SeatOccupant>? seats)
    {
        if (seats is null || seats.Count == 0) return new List<Snet2SeatOccupant>();
        var copy = new List<Snet2SeatOccupant>(seats.Count);
        foreach (Snet2SeatOccupant s in seats)
        {
            copy.Add(new Snet2SeatOccupant
            {
                Seat = s.Seat,
                OccupantKind = s.OccupantKind,
                EntityNetId = s.EntityNetId,
                PeerId = s.PeerId ?? "",
            });
        }
        return copy;
    }

    private static Snet2EntityCreate CreateMessage(EntityRecord e) => new()
    {
        NetId = e.NetId,
        Bucket = e.Bucket,
        SchemaVersion = 1,
        Kind = e.Kind,
        Origin = e.Origin,
        ModelHash = e.ModelHash,
        OwnerPeerId = e.ServerOwned ? "" : e.OwnerPeerId,
        OwnerEpoch = e.OwnerEpoch,
        X = e.X, Y = e.Y, Z = e.Z,
        YawRaw = e.YawRad,
        PitchDeg = e.PitchDeg,
        RollDeg = e.RollDeg,
        VelX = e.VelX, VelY = e.VelY, VelZ = e.VelZ,
        Health = e.Health,
        StateFlags = e.StateFlags,
        Scenario = e.Scenario,
        Steer = e.Steer,
        FwdSpeed = e.FwdSpeed,
        LinkedNetId = e.LinkedNetId,
        SeatOccupants = CloneSeats(e.Seats).ToArray(),
        Metadata = CloneBytes(e.Metadata),
        Damage = e.Damage,
        IsTrailer = e.IsTrailer,
        ServerOwned = e.ServerOwned,
    };

    private static Snet2OwnerTransfer OwnerTransferMessage(EntityRecord e, Snet2OwnerTransferReason reason) => new()
    {
        NetId = e.NetId,
        OwnerEpoch = e.OwnerEpoch,
        Origin = e.Origin,
        Reason = reason,
        Flags = e.ServerOwned ? (ushort)1 : (ushort)0,
        OwnerPeerId = e.ServerOwned ? "" : e.OwnerPeerId,
    };

    private static byte[] EncodeCreate(EntityRecord e) =>
        Snet2EntityCodecs.EncodeEntityCreate(CreateMessage(e));

    private static byte[] EncodeOwnerTransfer(EntityRecord e, Snet2OwnerTransferReason reason) =>
        Snet2EntityCodecs.EncodeOwnerTransfer(OwnerTransferMessage(e, reason));

    private void EmitCreate(EntityOutboundBatch batch, string peerId, EntityRecord e) =>
        Add(batch, peerId, Snet2Tag.EntityCreate, EncodeCreate(e), reliable: true);

    private void EmitOwnerTransfer(
        EntityOutboundBatch batch, EntityRecord e, Snet2OwnerTransferReason reason, IEnumerable<string>? targets = null)
    {
        byte[] payload = EncodeOwnerTransfer(e, reason);
        IEnumerable<string> peers = targets ?? e.InScopePeers;
        foreach (string peerId in peers)
            Add(batch, peerId, Snet2Tag.OwnerTransfer, payload, reliable: true);
    }

    private static void EmitDespawn(EntityOutboundBatch batch, EntityRecord e, Snet2EntityDespawnReason reason, IEnumerable<string>? targets = null)
    {
        byte[] payload = Snet2EntityCodecs.EncodeEntityDespawn(new Snet2EntityDespawn
        {
            NetId = e.NetId,
            Reason = reason,
        });
        IEnumerable<string> peers = targets ?? e.InScopePeers;
        foreach (string peerId in peers)
            Add(batch, peerId, Snet2Tag.EntityDespawn, payload, reliable: true);
    }
}
