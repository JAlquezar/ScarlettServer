namespace ScarlettServer.Services.Net;

/// <summary>Limits of the full synchronization. Distances in meters, times in milliseconds.</summary>
public sealed record LiveOptions
{
    public double ScopeMeters { get; init; } = 350;
    /// <summary>How far from its author an event may happen: a rocket flies far.</summary>
    public double EventReachMeters { get; init; } = 400;
    public double AnchorReachMeters { get; init; } = 40;
    public double AimReachMeters { get; init; } = 600;
    public double NpcReachMeters { get; init; } = 200;
    public int ActsPerSecond { get; init; } = 40;
    public int EventsPerSecond { get; init; } = 60;
    public int NpcActsPerSecond { get; init; } = 250;
    public int NpcHitsPerSecond { get; init; } = 20;
    public int VehicleActsPerSecond { get; init; } = 80;
    public int MaxNpcHit { get; init; } = 80;
    /// <summary>All the characters of one player together against one victim.</summary>
    public int NpcDamagePerSecond { get; init; } = 160;
    /// <summary>Two players that see the same explosion both tell it. Later than this it is another one.</summary>
    public double SameBlastMeters { get; init; } = 3;
    public int SameBlastMs { get; init; } = 700;
    public int BrokenObjects { get; init; } = 256;
    public double BrokenShowMeters { get; init; } = 120;
    public double BrokenForgetMeters { get; init; } = 220;
    public int BrokenKeepMs { get; init; } = 600_000;
    /// <summary>Pieces of shapes of vehicles: a crash among several cars is a few of them.</summary>
    public int ShapePartsPerSecond { get; init; } = 120;
    public int ObjectMovesPerSecond { get; init; } = 120;
    /// <summary>How far from its author a pushed object may be, and how far from its place.</summary>
    public double PushReachMeters { get; init; } = 80;
    public double PushedAwayMeters { get; init; } = 400;
    /// <summary>While somebody moves an object, nobody else says where it is.</summary>
    public int PushTurnMs { get; init; } = 700;
    public double RideReachMeters { get; init; } = 40;
    public double BoardReachMeters { get; init; } = 30;
    /// <summary>A game says twenty-two each second.</summary>
    public int PosesPerSecond { get; init; } = 30;
    /// <summary>How far a posture may be from where its player is known to be: a movement may come later than it.</summary>
    public double PoseReachMeters { get; init; } = 25;
    /// <summary>All of them up to here, one of each two up to there, one of each four further on, and none beyond.</summary>
    public double PoseNearMeters { get; init; } = 15;
    public double PoseMidMeters { get; init; } = 35;
    public double PoseMeters { get; init; } = 60;
    /// <summary>How many players around one are seen with every posture. With more, the same total is shared out.</summary>
    public int PosesWhole { get; init; } = 6;
    /// <summary>A game says ten characters, eleven times each second.</summary>
    public int NpcPosesPerSecond { get; init; } = 130;
    /// <summary>The same for the characters of the street: all of them up to here, one of each two further on, and none beyond.</summary>
    public double NpcPoseNearMeters { get; init; } = 20;
    public double NpcPoseMeters { get; init; } = 45;
    /// <summary>With more characters around one than these, the same total is shared out. Past the most, the ones that were already seen go on.</summary>
    public int NpcPosesWhole { get; init; } = 10;
    public int NpcPosesMost { get; init; } = 24;
}

/// <summary>
/// What players do, the fights of the characters, the extra state of vehicles and what happens in the world.
/// It checks who may say each thing and decides who hears it. It never touches the network: it returns the messages.
/// </summary>
public sealed partial class LiveHub(EntityRegistry entities, LiveOptions? options = null)
{
    private sealed class Peer
    {
        public required string Id { get; init; }
        public int Bucket;
        public double X, Y, Z;
        public bool HasPos, Listens, Poses, NpcPoses;
        public uint LastSeq, PoseSeq;
        public LivePlayerAct? LastAct;
        public Window Acts, Events, NpcActs, NpcHits, VehicleActs, ShapeParts, ObjectMoves, Postures, NpcPostures;
        public readonly Dictionary<string, Window> Hurt = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Which version of each vehicle it was told.</summary>
        public readonly Dictionary<uint, int> Vehicles = [];
        public readonly HashSet<int> Broken = [];
        /// <summary>The same for their shapes and for the pushed objects, and the shapes of its own that are still arriving.</summary>
        public readonly Dictionary<uint, int> Shapes = [];
        public readonly Dictionary<int, int> Moved = [];
        public readonly Dictionary<uint, LiveShapeBuilder> Building = [];
        /// <summary>Whose short numbers it knows, and when it was last told a posture of each one.</summary>
        public readonly HashSet<ushort> Named = [];
        public readonly Dictionary<ushort, long> PosesMs = [];
        /// <summary>The same of each character of the street.</summary>
        public readonly Dictionary<uint, long> NpcPosesMs = [];

        public void ForgetAll()
        {
            Vehicles.Clear(); Broken.Clear(); Shapes.Clear(); Moved.Clear(); Building.Clear();
        }
    }

    private struct Window
    {
        private long _startMs;
        private int _used;

        public bool TryTake(long nowMs, int perSecond, int amount = 1)
        {
            if (nowMs - _startMs >= 1000) { _startMs = nowMs; _used = 0; }
            if (_used + amount > perSecond) return false;
            _used += amount;
            return true;
        }
    }

    private sealed record Car(int Version, uint Seq, string Owner, uint Epoch, byte[] Payload);
    private sealed record Blast(string Player, int Bucket, uint What, double X, double Y, double Z, long AtMs);
    private sealed record Broken(int Number, int Bucket, ulong Model, double X, double Y, double Z, long AtMs, byte[] Payload);

    private readonly LiveOptions _opt = options ?? new LiveOptions();
    private readonly object _gate = new();
    private readonly Dictionary<string, Peer> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, Car> _cars = [];
    private readonly List<Blast> _blasts = [];
    private readonly List<Broken> _broken = [];
    private int _versions, _numbers;
    private long _nextTickMs;
    private long _acts, _events, _npcActs, _npcHits, _vehicleActs, _refused;

    public double? ScopeOverride { get; set; }
    private double Scope => ScopeOverride ?? _opt.ScopeMeters;

    public void UpdatePeer(string id, int bucket, double x, double y, double z)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(id, out Peer? p)) _peers[id] = p = new Peer { Id = id };
            if (p.Bucket != bucket) p.ForgetAll();
            p.Bucket = bucket; p.X = x; p.Y = y; p.Z = z;
            p.HasPos = true;
        }
    }

    /// <summary>The client understands these messages. It knows nothing yet.</summary>
    /// <param name="poses">It also understands postures.</param>
    /// <param name="npcPoses">And the ones of the characters of the street.</param>
    public void Listen(string id, bool poses = false, bool npcPoses = false)
    {
        lock (_gate)
        {
            if (!_peers.TryGetValue(id, out Peer? p)) _peers[id] = p = new Peer { Id = id };
            p.Listens = true;
            p.Poses = poses;
            p.NpcPoses = npcPoses;
            p.LastSeq = p.PoseSeq = 0;
            p.ForgetAll();
            p.Named.Clear();
            p.PosesMs.Clear();
            p.NpcPosesMs.Clear();
            // It may count again from the beginning, and its first news would seem old.
            foreach ((uint netId, Car car) in _cars.ToList()) if (car.Owner == id) _cars[netId] = car with { Owner = "" };
            foreach ((uint netId, Shape shape) in _shapes.ToList()) if (shape.Owner == id) _shapes[netId] = shape with { Owner = "" };
            foreach (Moved o in _moved) if (o.Author == id) o.Author = "";
        }
    }

    public void RemovePeer(string id) { lock (_gate) _peers.Remove(id); }

    /// <summary>The last thing that somebody said of that vehicle. Null when nobody has said anything.</summary>
    public LiveVehicleAct? StateOf(uint netId)
    {
        lock (_gate) return _cars.TryGetValue(netId, out Car? car) && Snet2LiveWire.TryDecode(car.Payload, out LiveVehicleAct m) ? m : null;
    }

    public void Clear()
    {
        lock (_gate)
        {
            _peers.Clear(); _cars.Clear(); _blasts.Clear(); _broken.Clear(); _shapes.Clear(); _moved.Clear();
        }
    }

    public bool Listens(string id) { lock (_gate) return _peers.TryGetValue(id, out Peer? p) && p.Listens; }

    public string Format()
    {
        lock (_gate)
            return $"players={_peers.Values.Count(p => p.Listens)} acts={_acts} npcs={_npcActs} npcHits={_npcHits} vehicles={_vehicleActs}/{_cars.Count} events={_events} broken={_broken.Count} shapes={_shapesTold}/{_shapes.Count} moved={_objectMoves}/{_moved.Count} postures={_poses}/{_posesTold} people={_npcPoses}/{_npcPosesTold} refused={_refused}";
    }

    public EntityOutboundBatch Handle(string playerId, Snet2Tlv tlv, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (!_peers.TryGetValue(playerId, out Peer? p) || !p.Listens || !p.HasPos) return batch;
            bool taken = (Snet2Tag)tlv.Tag switch
            {
                Snet2Tag.PlayerAct => p.Acts.TryTake(nowMs, _opt.ActsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LivePlayerAct act) && OnAct(p, act, batch),
                Snet2Tag.WorldEvent => p.Events.TryTake(nowMs, _opt.EventsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveWorldEvent e) && OnEvent(p, e, nowMs, batch),
                Snet2Tag.NpcAct => p.NpcActs.TryTake(nowMs, _opt.NpcActsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveNpcAct npc) && OnNpc(p, npc, batch),
                Snet2Tag.NpcHit => p.NpcHits.TryTake(nowMs, _opt.NpcHitsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveNpcHit hit) && OnNpcHit(p, hit, nowMs, batch),
                Snet2Tag.VehicleAct => p.VehicleActs.TryTake(nowMs, _opt.VehicleActsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleAct car) && OnVehicle(p, car, batch),
                Snet2Tag.VehicleShape => p.ShapeParts.TryTake(nowMs, _opt.ShapePartsPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleShape piece) && OnShape(p, piece, batch),
                Snet2Tag.ObjectMove => p.ObjectMoves.TryTake(nowMs, _opt.ObjectMovesPerSecond) && Snet2LiveWire.TryDecode(tlv.Payload, out LiveObjectMove push) && OnObject(p, push, nowMs, batch),
                Snet2Tag.Posture => p.Postures.TryTake(nowMs, _opt.PosesPerSecond) && OnPose(p, tlv.Payload, nowMs, batch),
                Snet2Tag.NpcPosture => p.NpcPostures.TryTake(nowMs, _opt.NpcPosesPerSecond) && OnNpcPose(p, tlv.Payload, nowMs, batch),
                _ => false,
            };
            if (!taken) _refused++;
        }
        return batch;
    }

    private bool OnAct(Peer p, LivePlayerAct m, EntityOutboundBatch batch)
    {
        // Wraps around. An older one arrives when the network changes their order.
        if (p.LastSeq != 0 && unchecked((int)(m.Seq - p.LastSeq)) <= 0) return false;
        if (m.Move != LiveMove.Normal && Distance(p, m.X, m.Y, m.Z) > _opt.AnchorReachMeters) return false;
        if (Distance(p, m.AimX, m.AimY, m.AimZ) > _opt.AimReachMeters) m = m with { AimX = 0, AimY = 0, AimZ = 0, Flags = m.Flags & ~LivePlayerFlags.DriveBy };
        if (m.Ride != 0 && (!entities.TryGetAudience(m.Ride, out EntityAudience under) || under.Kind != Snet2EntityKind.Vehicle || under.Bucket != p.Bucket
            || Distance(p, under.X, under.Y, under.Z) > _opt.RideReachMeters)) m = m with { Ride = 0 };
        if (m.Board != LiveBoard.None && (!entities.TryGetAudience(m.BoardCar, out EntityAudience door) || door.Kind != Snet2EntityKind.Vehicle || door.Bucket != p.Bucket
            || Distance(p, door.X, door.Y, door.Z) > _opt.BoardReachMeters)) m = m with { Board = LiveBoard.None };
        p.LastSeq = m.Seq;
        _acts++;
        byte[] wire = Snet2LiveWire.Encode(m with { Player = p.Id });
        int told = 0;
        foreach (Peer v in ViewersOf(p, p.X, p.Y, p.Z))
        {
            batch.Add(v.Id, Snet2Tag.PlayerAct, wire, reliable: false);
            told++;
        }
        NoteAct(p, m, told);
        return true;
    }

    /// <summary>In the log of the world, once for each action: the same is repeated several times in case it is lost.</summary>
    private void NoteAct(Peer p, LivePlayerAct m, int told)
    {
        LivePlayerAct? before = p.LastAct;
        p.LastAct = m;
        if (entities.Journal is not { } j) return;
        if (before is not null && (before.Move, before.Jumps, before.Climbs, before.Strikes, before.Reloads) == (m.Move, m.Jumps, m.Climbs, m.Strikes, m.Reloads)) return;
        j.Write(j.Begin("act", "relayed").Id("who", p.Id).Int("move", (int)m.Move).Int("jumps", m.Jumps).Int("climbs", m.Climbs)
            .Int("strikes", m.Strikes).Int("reloads", m.Reloads).Int("flags", (int)m.Flags)
            .Num("x", p.X, "F2").Num("y", p.Y, "F2").Num("z", p.Z, "F2").Int("to", told));
    }

    private bool OnNpc(Peer p, LiveNpcAct m, EntityOutboundBatch batch)
    {
        if (!entities.TryGetAudience(m.NetId, p.Id, out EntityAudience who) || who.Kind != Snet2EntityKind.Ped) return false;
        _npcActs++;
        byte[] wire = Snet2LiveWire.Encode(m);
        foreach (string id in who.Viewers) if (Hears(id, who.Bucket)) batch.Add(id, Snet2Tag.NpcAct, wire, reliable: false);
        return true;
    }

    private bool OnNpcHit(Peer p, LiveNpcHit m, long nowMs, EntityOutboundBatch batch)
    {
        if (!entities.TryGetAudience(m.NetId, p.Id, out EntityAudience who) || who.Kind != Snet2EntityKind.Ped) return false;
        if (!Hears(m.Victim, who.Bucket) || !_peers.TryGetValue(m.Victim, out Peer? victim) || ReferenceEquals(victim, p)
            || Distance(victim, who.X, who.Y, who.Z) > _opt.NpcReachMeters) return false;
        int amount = Math.Clamp((int)m.Amount, 1, _opt.MaxNpcHit);
        Window spent = p.Hurt.GetValueOrDefault(victim.Id);
        bool allowed = spent.TryTake(nowMs, _opt.NpcDamagePerSecond, amount);
        p.Hurt[victim.Id] = spent;
        if (!allowed) return false;
        _npcHits++;
        batch.Add(victim.Id, Snet2Tag.NpcHit, Snet2LiveWire.Encode(m with { Victim = victim.Id, Amount = (ushort)amount }), reliable: true);
        return true;
    }

    private bool OnVehicle(Peer p, LiveVehicleAct m, EntityOutboundBatch batch)
    {
        if (!entities.TryGetAudience(m.NetId, p.Id, out EntityAudience who) || who.Kind != Snet2EntityKind.Vehicle) return false;
        if (_cars.TryGetValue(m.NetId, out Car? before) && before.Owner == p.Id && unchecked((int)(m.Seq - before.Seq)) <= 0) return false;
        if (before is not null && Unheard(who, before.Epoch, before.Version, p.Vehicles.GetValueOrDefault(m.NetId))) { Tell(p, m.NetId, before, batch); return true; }
        var car = new Car(++_versions, m.Seq, p.Id, who.Epoch, Snet2LiveWire.Encode(m));
        _cars[m.NetId] = car;
        p.Vehicles[m.NetId] = car.Version;
        _vehicleActs++;
        foreach (string id in who.Viewers) if (Hears(id, who.Bucket)) Tell(_peers[id], m.NetId, car, batch);
        return true;
    }

    private static void Tell(Peer viewer, uint netId, Car car, EntityOutboundBatch batch)
    {
        viewer.Vehicles[netId] = car.Version;
        batch.Add(viewer.Id, Snet2Tag.VehicleAct, car.Payload, reliable: true);
    }

    private bool Hears(string id, int bucket) => _peers.TryGetValue(id, out Peer? p) && p.Listens && p.HasPos && p.Bucket == bucket;

    private IEnumerable<Peer> ViewersOf(Peer author, double x, double y, double z) =>
        _peers.Values.Where(v => v.Listens && v.HasPos && !ReferenceEquals(v, author) && v.Bucket == author.Bucket
            && (Scope <= 0 || Distance(v, x, y, z) <= Scope));

    private static double Distance(Peer p, double x, double y, double z)
    {
        double dx = p.X - x, dy = p.Y - y, dz = p.Z - z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
