namespace ScarlettServer.Services.Net;

/// <summary>
/// Table of shared vehicles, pedestrians and trailers: who simulates each one, who sees it and when it goes away.
/// It decides, but never simulates and never touches the network: each operation returns the messages to send.
/// </summary>
public sealed partial class EntityRegistry
{
    /// <summary>Clear of the ids that clients make up for vehicles outside the registry.</summary>
    public const uint FirstNetId = 0xE0000001u;
    private const int MaxSeats = 8;
    private const int MaxGroupDepth = 4;

    private sealed class Entity
    {
        public required uint NetId { get; init; }
        public required int Bucket { get; set; }
        public required Snet2EntityKind Kind { get; init; }
        public required ulong ModelHash { get; init; }
        public required bool IsTrailer { get; init; }
        public bool IsPursuit { get; init; }
        public required long CreatedMs { get; init; }
        public Snet2EntityOrigin Origin;
        public string Creator = "";
        /// <summary>Whose game made it by itself and still has it. Empty: in every game it is a copy, made by a script.</summary>
        public string MadeBy = "";
        public string Owner = "";
        public string LastDriver = "";
        public string Thief = "", Robbed = "";
        public long StolenMs;
        public uint Epoch = 1;
        public uint Sequence;
        public long OwnerSinceMs;
        public long LastPoseMs;
        public long OrphanSinceMs;
        /// <summary>The last moment with somebody inside.</summary>
        public long UsedMs;
        public long UnseatedSinceMs;
        public double X, Y, Z, Yaw, Pitch, Roll, VelX, VelY, VelZ;
        /// <summary>Where it stopped, and since when. A parked one never had anybody at the wheel.</summary>
        public double StoodX, StoodY, StoodZ;
        public long StoodSinceMs;
        public bool Drove;
        public int Health;
        public uint StateFlags, Scenario;
        public float Steer, FwdSpeed;
        public byte[] Metadata = [];
        public Snet2VehicleDamageNode? Damage;
        /// <summary>Vehicle that carries this pedestrian or tows this trailer.</summary>
        public uint Parent;
        public double SeenFrom;
        public readonly HashSet<uint> Children = [];
        public readonly Dictionary<int, string> Players = [];
        public readonly Dictionary<int, uint> PedSeats = [];
        public readonly HashSet<string> Scope = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Ready = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, long> BlockedUntil = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Whose game already got rid of it. Handing it back would only make it change hands for ever.</summary>
        public readonly HashSet<string> GivenUpBy = new(StringComparer.OrdinalIgnoreCase);
        public EntityOrphanMode Orphan;
        public string Company = "";
        public bool IsAmbient => Origin == Snet2EntityOrigin.Ambient;
        public bool HasDriver => Players.ContainsKey(0);
    }

    private sealed class Peer
    {
        public required string Id { get; init; }
        public int Bucket;
        public double X, Y, Z;
        public double VelX, VelY, MeasuredX, MeasuredY;
        public long MeasuredMs;
        public double Speed => Math.Sqrt(VelX * VelX + VelY * VelY);
        public bool Capable, Offer, Accepted, IsBot;
        public uint SeatNetId;
        public int Seat = -1;
        public int Wanted;
        public uint MoveSequence;
        public uint OtherVehicleNetId;
        public long LastDeniedMs, SilentUntilMs, HeardMs;
        public string SentRules = "";
        /// <summary>Cars of the traffic that still fit in this game. Below zero, some of those around it are not there.</summary>
        public int CarRoom = int.MaxValue;
        public double SeesTo;
        public string? Watched;
        public RateWindow Spawns, Claims, Hits, States, Poses;
        public readonly Dictionary<uint, uint> Requests = [];
        public bool CanSimulate => Capable && !IsBot;
    }

    private struct RateWindow
    {
        private long _startMs;
        private int _count;

        public bool TryTake(long nowMs, int perSecond)
        {
            if (nowMs - _startMs >= 1000) { _startMs = nowMs; _count = 0; }
            return ++_count <= perSecond;
        }
    }

    private readonly object _gate = new();
    private EntityRegistryOptions _base;
    private readonly Dictionary<uint, Entity> _entities = [];
    private readonly Dictionary<string, Peer> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly EntityRegistryCounters _counters = new();
    private EntityRegistryOptions _opt;
    private EntityAuthorityMode _mode;
    private SyncRates _rates = SyncRates.Normal;
    private uint _generation;
    private uint _nextNetId = FirstNetId;

    /// <param name="options">Limits. The defaults are the ones in the contract.</param>
    /// <param name="generationSeed">Must differ between server runs, so a client never mixes two tables.</param>
    public EntityRegistry(EntityRegistryOptions? options = null, uint generationSeed = 0)
    {
        _base = options ?? new EntityRegistryOptions();
        _opt = _base;
        _generation = generationSeed;
    }

    public Action<string>? Log { get; set; }
    /// <summary>With PvP off nobody can damage a vehicle that carries another player.</summary>
    public bool PvpAllowed { get; set; } = true;
    /// <summary>(attacker, somebody inside the vehicle). Null: only PvpAllowed counts.</summary>
    public Func<string, string, bool>? MayHurt { get; set; }
    /// <summary>Lets the game of a wanted player register its police outside its cells.</summary>
    public bool AcceptPursuit { get; set; }
    public EntityAuthorityMode Mode { get { lock (_gate) return _mode; } }
    public uint Generation { get { lock (_gate) return _generation; } }
    public EntityRegistryCounters Counters { get { lock (_gate) return _counters with { }; } }
    public int Count { get { lock (_gate) return _entities.Count; } }

    /// <summary>Changes what the registry takes care of. Everything registered so far is dropped.</summary>
    public EntityOutboundBatch SetMode(EntityAuthorityMode mode)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (mode == _mode) return batch;
            _mode = mode;
            _generation++;
            if (Removed is { } removed) foreach (uint id in _entities.Keys) removed(id);
            _entities.Clear();
            _cells.Clear();
            foreach (Peer p in _peers.Values)
            {
                p.SeatNetId = 0;
                p.Seat = -1;
                p.Requests.Clear();
                p.SentRules = "";
                SendRules(p, batch);
            }
            Log?.Invoke($"mode={mode} generation={_generation}");
        }
        return batch;
    }

    /// <summary>The configured player scope can only shorten the registry distances.</summary>
    public void SetScopeRadius(double meters)
    {
        lock (_gate)
        {
            double cap = meters > 0 && double.IsFinite(meters) ? meters : double.MaxValue;
            _opt = _base with
            {
                PlayerEnterMeters = Math.Min(_base.PlayerEnterMeters, cap),
                PlayerExitMeters = Math.Min(_base.PlayerExitMeters, cap * 1.15),
                AmbientEnterMeters = Math.Min(_base.AmbientEnterMeters, cap),
                AmbientExitMeters = Math.Min(_base.AmbientExitMeters, cap * 1.15),
                AmbientFarMeters = Math.Min(_base.AmbientFarMeters, cap),
            };
        }
    }

    /// <summary>Cars of the traffic that one game may give to the others, and that may be shown to it.</summary>
    public void SetTrafficLimit(int cars)
    {
        lock (_gate)
        {
            _base = _base with { AmbientVehiclesPerOwner = cars, AmbientVehiclesPerViewer = cars };
            _opt = _opt with { AmbientVehiclesPerOwner = cars, AmbientVehiclesPerViewer = cars };
        }
    }

    public bool TryGet(uint netId, out EntityView view)
    {
        lock (_gate)
        {
            bool found = _entities.TryGetValue(netId, out Entity? e);
            view = found ? ViewOf(e!) : null!;
            return found;
        }
    }

    public IReadOnlyList<EntityView> GetAll()
    {
        lock (_gate) return _entities.Values.OrderBy(e => e.NetId).Select(ViewOf).ToList();
    }

    public string FormatSummary()
    {
        lock (_gate)
        {
            if (_mode == EntityAuthorityMode.Off) return "entities: off";
            int ambient = _entities.Values.Count(e => e.IsAmbient);
            int peds = _entities.Values.Count(e => e.Kind == Snet2EntityKind.Ped);
            int ownerless = _entities.Values.Count(e => e.Owner.Length == 0);
            EntityRegistryCounters c = _counters;
            return $"entities: mode={_mode.ToString().ToLowerInvariant()} total={_entities.Count} ambient={ambient} peds={peds} " +
                   $"ownerless={ownerless} copies={_entities.Values.Sum(e => e.Ready.Count(id => !Same(id, e.Owner)))} cells={_cells.Count} " +
                   $"players={_peers.Values.Count(p => p.Capable)} granted={c.Granted} denied={c.Denied} transfers={c.Transfers} " +
                   $"despawns={c.Despawns} poses={c.SnapshotsAccepted} notOwner={c.SnapshotsFromOthers} old={c.SnapshotsOutdated} " +
                   $"hits={c.DamageForwarded}/{c.DamageRefused} unstuck={c.Unstuck}";
        }
    }

    private static EntityView ViewOf(Entity e) => new(
        e.NetId, e.Bucket, e.Kind, e.Origin, e.ModelHash, e.Owner, e.Epoch, e.Sequence, e.X, e.Y, e.Z, e.Health, e.Parent,
        new Dictionary<int, string>(e.Players), PedSeatList(e), e.Scope.ToArray(), e.Ready.ToArray(), e.IsTrailer, e.Yaw, e.Pitch, e.Roll)
    { Dead = e.Health <= 0 || (e.StateFlags & DeadFlag) != 0, Pursuit = e.IsPursuit };

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static double Distance(Entity e, Peer p) => Distance(e.X, e.Y, e.Z, p.X, p.Y, p.Z);

    private static double Distance(double ax, double ay, double az, double bx, double by, double bz)
    {
        double dx = ax - bx, dy = ay - by, dz = az - bz;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private bool IsSane(double x, double y, double z) =>
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)
        && Math.Abs(x) <= _opt.MaxCoordinateMeters && Math.Abs(y) <= _opt.MaxCoordinateMeters && Math.Abs(z) <= _opt.MaxCoordinateMeters;

    /// <summary>The entity plus everything it carries or tows.</summary>
    private List<Entity> GroupOf(Entity e)
    {
        var group = new List<Entity> { e };
        for (int i = 0; i < group.Count; i++)
        {
            foreach (uint id in group[i].Children)
                if (_entities.TryGetValue(id, out Entity? child) && !group.Contains(child)) group.Add(child);
        }
        return group;
    }

    private Entity RootOf(Entity e)
    {
        for (int i = 0; i < MaxGroupDepth && e.Parent != 0 && _entities.TryGetValue(e.Parent, out Entity? up); i++) e = up;
        return e;
    }

    private static List<Snet2SeatOccupant> PedSeatList(Entity e) =>
        e.PedSeats.OrderBy(kv => kv.Key)
            .Select(kv => new Snet2SeatOccupant { Seat = (sbyte)kv.Key, OccupantKind = 1, EntityNetId = kv.Value }).ToList();

    private void Show(Entity e, Peer viewer, EntityOutboundBatch batch)
    {
        SendCreate(e, viewer.Id, batch);
        Tell(Note("create", e, viewer));
    }

    private void SendCreate(Entity e, string playerId, EntityOutboundBatch batch)
    {
        List<Snet2SeatOccupant> seats = PedSeatList(e);
        seats.AddRange(e.Players.OrderBy(kv => kv.Key)
            .Select(kv => new Snet2SeatOccupant { Seat = (sbyte)kv.Key, OccupantKind = 2, PeerId = kv.Value }));
        batch.Add(playerId, Snet2Tag.EntityCreate, Snet2EntityCodecs.EncodeEntityCreate(new Snet2EntityCreate
        {
            NetId = e.NetId, Bucket = e.Bucket, Kind = e.Kind, Origin = e.Origin, ModelHash = e.ModelHash,
            OwnerPeerId = e.Owner, OwnerEpoch = e.Epoch, IsTrailer = e.IsTrailer,
            X = e.X, Y = e.Y, Z = e.Z, YawRaw = e.Yaw, PitchDeg = e.Pitch, RollDeg = e.Roll,
            VelX = e.VelX, VelY = e.VelY, VelZ = e.VelZ, Health = e.Health, StateFlags = e.StateFlags, Scenario = e.Scenario,
            Steer = e.Steer, FwdSpeed = e.FwdSpeed, LinkedNetId = e.Parent,
            SeatOccupants = seats.Take(MaxSeats).ToArray(), Metadata = e.Metadata, Damage = e.Damage,
        }), reliable: true);
    }

    private static void SendDespawn(Entity e, string playerId, Snet2EntityDespawnReason reason, EntityOutboundBatch batch) =>
        batch.Add(playerId, Snet2Tag.EntityDespawn, Snet2EntityCodecs.EncodeEntityDespawn(
            new Snet2EntityDespawn { NetId = e.NetId, Reason = reason }), reliable: true);

    private static byte[] TransferPayload(Entity e, Snet2OwnerTransferReason reason) =>
        Snet2EntityCodecs.EncodeOwnerTransfer(new Snet2OwnerTransfer
        {
            NetId = e.NetId, OwnerEpoch = e.Epoch, Origin = e.Origin, Reason = reason, OwnerPeerId = e.Owner,
        });
}
