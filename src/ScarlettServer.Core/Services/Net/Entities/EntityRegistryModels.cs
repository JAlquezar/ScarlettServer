namespace ScarlettServer.Services.Net;

/// <summary>What happens to an entity when nobody takes care of it, with the numbers that the scripts of FiveM use.</summary>
public enum EntityOrphanMode
{
    /// <summary>What a script made waits; what the game of a player made goes away.</summary>
    Usual = 0,
    /// <summary>It goes away when the player that has it leaves the server.</summary>
    GoesWithOwner = 1,
    Stays = 2,
}

/// <summary>Limits of the entity registry. Distances in meters, times in milliseconds.</summary>
public sealed record EntityRegistryOptions
{
    public const int NormalTraffic = 90;
    public const int NormalKeepMinutes = 1440, MostKeepMinutes = 43200;

    public double PlayerEnterMeters { get; init; } = 340;
    public double PlayerExitMeters { get; init; } = 400;
    public double AmbientEnterMeters { get; init; } = 220;
    public double AmbientExitMeters { get; init; } = 270;
    /// <summary>However fast it comes, traffic is not told from farther away than this.</summary>
    public double AmbientFarMeters { get; init; } = 330;
    /// <summary>Server scope radius. It can only shrink the distances above; 0 means no limit.</summary>
    public double ScopeRadiusMeters { get; init; }
    public double SpawnReachMeters { get; init; } = 25;
    public double SeatReachMeters { get; init; } = 15;
    public double InteractReachMeters { get; init; } = 8;
    public double ImpactReachMeters { get; init; } = 45;
    public double DamageReachMeters { get; init; } = 250;
    /// <summary>How far another client may be to inherit an entity that its owner's game removed.</summary>
    public double InheritMeters { get; init; } = 120;
    public double StickyBonusMeters { get; init; } = 30;
    public double MaxCoordinateMeters { get; init; } = 20000;

    public int MaxEntities { get; init; } = 2048;
    public int PlayerVehiclesPerPeer { get; init; } = 6;
    public int ScriptEntitiesPerBot { get; init; } = 24;
    public int ScriptEntities { get; init; } = 512;
    public int ScriptEntitiesPerResource { get; init; } = 128;
    /// <summary>Of ScarlettParkVehicle, that only exist while somebody is near.</summary>
    public int ScriptParked { get; init; } = 384;
    /// <summary>In the fifth game the quota of 64 refused two of each three cars that the game made while driving. See /trafficlimit.</summary>
    public int AmbientVehiclesPerOwner { get; init; } = NormalTraffic;
    public int AmbientPedsPerOwner { get; init; } = 64;
    public int PursuitVehiclesPerOwner { get; init; } = 10;
    public int PursuitPedsPerOwner { get; init; } = 20;
    public int AmbientVehiclesPerCell { get; init; } = 40;
    public int AmbientPedsPerCell { get; init; } = 40;
    /// <summary>How much farther than the new one something has to be to give it its place in a full quota.</summary>
    public double AmbientReplaceMeters { get; init; } = 40;
    /// <summary>Closer than this to anybody, a vehicle or a pedestrian never leaves to make room.</summary>
    public double AmbientUnseenMeters { get; init; } = 100;
    /// <summary>The same for what everybody is leaving behind at speed.</summary>
    public double AmbientPassedMeters { get; init; } = 60;
    /// <summary>Copies of what others simulate. What a player simulates does not count.</summary>
    public int AmbientVehiclesPerViewer { get; init; } = NormalTraffic;
    public int AmbientPedsPerViewer { get; init; } = 60;
    /// <summary>Own and copies together.</summary>
    public int AmbientPedsPerGame { get; init; } = 110;
    /// <summary>
    /// Cars that one game has and did not make by itself: copies, what it took over from another one and those of players and resources.
    /// The game refuses the 101st, its copies of the traffic wait from 86 on, and it always has three or four of its own missions.
    /// </summary>
    public int GuestCarsPerGame { get; init; } = 76;
    /// <summary>Of each kind. Somebody whose own traffic fills the budget must still see what the others have nearby.</summary>
    public int AmbientCopiesMin { get; init; } = 16;
    public int CreatesPerPass { get; init; } = 12;

    public int CellSizeMeters { get; init; } = 160;
    public double CellTakeMeters { get; init; } = 200;
    public double CellKeepMeters { get; init; } = 280;
    public double AudienceMeters { get; init; } = 450;

    public int TransferCooldownMs { get; init; } = 2000;
    public int ImpactCooldownMs { get; init; } = 800;
    public int OwnerSilentMs { get; init; } = 4000;
    /// <summary>A character goes to the game of who it is with from this near. Well inside of what they keep, so that it does not come and go.</summary>
    public double CompanyMeters { get; init; } = 150;
    public int AmbientAbandonedMs { get; init; } = 10_000;
    public int PlayerOrphanMs { get; init; } = 90_000;
    /// <summary>Cars that somebody left and that wait for somebody to come back: all of them, and how many in one place. See /keepcars.</summary>
    public int ParkedCars { get; init; } = 256;
    public int ParkedNearby { get; init; } = 12;
    public double ParkedTogetherMeters { get; init; } = 60;
    public int FailedRetryMs { get; init; } = 60_000;
    /// <summary>A game removed its own car behind its player, and another game goes on with it. Until this player has it again, as a copy.</summary>
    public int GoneRetryMs { get; init; } = 1500;
    public int UnseatedPedMs { get; init; } = 5000;

    /// <summary>Metres per second. Nobody is pulled out of a car that goes faster.</summary>
    public double StealMostSpeed { get; init; } = 6;
    /// <summary>How long the wheel waits for whoever takes it, and how long whoever drove has to get out.</summary>
    public int StealHoldMs { get; init; } = 8000;
    public int GetOutMs { get; init; } = 4000;
    /// <summary>In the fifth game a player whose network went down kept the wheel for 25 seconds.</summary>
    public int SeatSilentMs { get; init; } = 5000;

    /// <summary>A game asks for 12 vehicles and 12 of those inside every 0.4 seconds, and every 0.25 at speed.</summary>
    public int SpawnsPerSecond { get; init; } = 100;
    public int ClaimsPerSecond { get; init; } = 10;
    /// <summary>One explosion among parked cars is many hits at the same time.</summary>
    public int DamagePerSecond { get; init; } = 60;
    public int StatesPerSecond { get; init; } = 40;
    /// <summary>64 vehicles, half of them fast (20 poses per second each), and as many pedestrians.</summary>
    public int SnapshotsPerSecond { get; init; } = 2500;
}

/// <summary>What the relay knows about a player after each movement.</summary>
/// <param name="Capable">It already said that it understands the registry.</param>
/// <param name="Offer">It may understand it: the server tells it the mode and waits for its answer.</param>
/// <param name="Sequence">Number of the movement, 0 when it has none. One that arrives late is ignored.</param>
public sealed record EntityPeerUpdate(
    string PlayerId, int Bucket, double X, double Y, double Z, int Seat, uint VehicleNetId, bool Capable, bool IsBot = false, bool Offer = false, uint Sequence = 0, int Wanted = 0);

/// <param name="PoseOf">Entity of a pose, or player of a posture, that the next one makes useless. Zero for what nobody repeats.</param>
/// <param name="Meters">From that entity to the player that receives it.</param>
public sealed record EntityOutboundMessage(string PlayerId, byte Tag, byte[] Payload, bool Reliable, uint PoseOf = 0, double Meters = 0);

/// <summary>Messages produced by one registry operation. The caller sends them once the registry lock is free.</summary>
public sealed class EntityOutboundBatch
{
    public List<EntityOutboundMessage> Messages { get; } = [];
    public bool IsEmpty => Messages.Count == 0;

    internal void Add(string playerId, Snet2Tag tag, byte[] payload, bool reliable) =>
        Messages.Add(new EntityOutboundMessage(playerId, (byte)tag, payload, reliable));

    internal void AddPose(string playerId, uint netId, double meters, byte[] payload) =>
        Messages.Add(new EntityOutboundMessage(playerId, (byte)Snet2Tag.EntitySnapshot, payload, Reliable: false, netId, meters));

    internal void AddPosture(string playerId, ushort slot, double meters, byte[] payload) =>
        Messages.Add(new EntityOutboundMessage(playerId, (byte)Snet2Tag.Posture, payload, Reliable: false, slot, meters));

    internal void AddNpcPosture(string playerId, uint netId, double meters, byte[] payload) =>
        Messages.Add(new EntityOutboundMessage(playerId, (byte)Snet2Tag.NpcPosture, payload, Reliable: false, netId, meters));
}

public sealed record EntityView(
    uint NetId, int Bucket, Snet2EntityKind Kind, Snet2EntityOrigin Origin, ulong ModelHash,
    string Owner, uint OwnerEpoch, uint Sequence, double X, double Y, double Z, int Health,
    uint ParentNetId, IReadOnlyDictionary<int, string> Players, IReadOnlyList<Snet2SeatOccupant> PedSeats,
    IReadOnlyCollection<string> Scope, IReadOnlyCollection<string> Ready, bool IsTrailer, double Yaw, double Pitch, double Roll)
{
    /// <summary>As the game that moves it says: a body may still have some health.</summary>
    public bool Dead { get; init; }
    /// <summary>Police that the game of a player sends after that player.</summary>
    public bool Pursuit { get; init; }
}

/// <param name="Viewers">Who already created its copy, without the owner.</param>
public sealed record EntityAudience(Snet2EntityKind Kind, int Bucket, double X, double Y, double Z, string Owner, uint Epoch, string[] Viewers);

public sealed record EntityRegistryCounters
{
    public long Granted { get; internal set; }
    public long Denied { get; internal set; }
    public long Transfers { get; internal set; }
    public long Despawns { get; internal set; }
    public long SnapshotsAccepted { get; internal set; }
    public long SnapshotsFromOthers { get; internal set; }
    public long SnapshotsOutdated { get; internal set; }
    public long RelationsIgnored { get; internal set; }
    public long Unstuck { get; internal set; }
    public long DamageForwarded { get; internal set; }
    public long DamageRefused { get; internal set; }
}
