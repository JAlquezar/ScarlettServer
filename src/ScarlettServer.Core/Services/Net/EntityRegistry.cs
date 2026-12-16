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
    double MaxEntityCoordinateMeters = 20000)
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
        cfg.MaxEntityCoordinateMeters);
}

public sealed record EntityPeerSample(
    string PlayerId,
    int BucketId,
    double X,
    double Y,
    double Z,
    bool EntityCapable = true);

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
    private readonly Dictionary<string, (long WindowStartMs, int Count)> _spawnRates = new(StringComparer.OrdinalIgnoreCase);
    private uint _nextNetId = 1;

    public EntityRegistry(EntityRegistryOptions options) => _options = options;
    public EntityRegistryOptions Options => _options;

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
