namespace ScarlettServer.Services.Net;

public enum Snet2EntityKind : byte
{
    Vehicle = 1,
    Ped = 2,
}

public enum Snet2EntityOrigin : byte
{
    Ambient = 1,
    Player = 2,
    Script = 3,
}

public enum Snet2SpawnPermitResult : byte
{
    Granted = 0,
    Quota = 1,
    NotSpawner = 2,
    Model = 3,
    Scope = 4,
    RateLimit = 5,
}

public enum Snet2EntityDespawnReason : byte
{
    ScopeExit = 1,
    AmbientNoScope = 2,
    Destroyed = 3,
    Script = 4,
}

public enum Snet2OwnerClaimReason : byte
{
    DriverSeat = 1,
    Interaction = 2,
    Script = 3,
    /// <summary>A car that is about to hit it: whoever drives simulates the crash.</summary>
    Impact = 4,
    /// <summary>The wheel of somebody who drives it: whoever asks pulls them out.</summary>
    Steal = 5,
}

public enum Snet2OwnerTransferReason : byte
{
    Claim = 1,
    OwnerDisconnect = 2,
    OutOfRange = 3,
    Spawn = 4,
    Script = 5,
    /// <summary>Only for whoever asked: the claim was refused and this is the current owner.</summary>
    Denied = 6,
    /// <summary>An entity without owner goes to a client that already has it.</summary>
    Adopted = 7,
    /// <summary>The owner is connected but stopped sending poses.</summary>
    OwnerSilent = 8,
    /// <summary>Another player takes it by force: whoever is at the wheel gets out.</summary>
    Stolen = 9,
}

/// <summary>What the registry takes care of. Each mode includes the previous ones.</summary>
public enum EntityAuthorityMode : byte
{
    Off = 0,
    Vehicles = 1,
    Traffic = 2,
    All = 3,
}

public enum Snet2EntityStateKind : byte
{
    /// <summary>The entity exists in the sender's game.</summary>
    Ready = 1,
    /// <summary>The sender gave up creating it.</summary>
    Failed = 2,
    /// <summary>It no longer exists in the sender's game.</summary>
    Gone = 3,
}

public enum Snet2EntityDamageKind : byte
{
    Health = 1,
    Body = 2,
    Engine = 3,
    Tyre = 4,
    Window = 5,
    /// <summary>It blew up in the game of whoever hit it. One message, however much was left to it.</summary>
    Wreck = 6,
}

[Flags]
public enum Snet2SpawnFlags : ushort
{
    None = 0,
    Trailer = 1,
    /// <summary>A pedestrian that travels inside a registered vehicle.</summary>
    Seated = 2,
    /// <summary>Police after this player: it is registered wherever it appears, also in a cell that belongs to somebody else.</summary>
    Pursuit = 4,
}

public readonly record struct Snet2EntityCell(short X, short Y);

/// <summary>Mode in force, and the map cells where the receiver registers the game's own population.</summary>
public sealed record Snet2EntityRules
{
    public const byte FlagShareAmbient = 1;
    public EntityAuthorityMode Mode { get; init; }
    public byte Flags { get; init; }
    public ushort CellSizeMeters { get; init; }
    public uint Generation { get; init; }
    public Snet2EntityCell[] OwnCells { get; init; } = [];
    /// <summary>Zeros when the server does not say them. They go at the end, where an older game does not look.</summary>
    public SyncRates Rates { get; init; }
    public bool ShareAmbient => (Flags & FlagShareAmbient) != 0;
}

public readonly record struct Snet2EntityStateItem(uint NetId, uint OwnerEpoch, Snet2EntityStateKind State);

public sealed record Snet2EntityDamage
{
    public uint NetId { get; init; }
    public uint WeaponHash { get; init; }
    public ushort Amount { get; init; }
    public Snet2EntityDamageKind Kind { get; init; }
    public byte Component { get; init; }
    /// <summary>Written by the server. Whatever the client puts here is discarded.</summary>
    public string AttackerId { get; init; } = "";
}

public sealed record Snet2SeatOccupant
{
    public sbyte Seat { get; init; }
    public byte OccupantKind { get; init; } // 1 = entity NetId, 2 = peer id
    public uint EntityNetId { get; init; }
    public string PeerId { get; init; } = "";
}

public sealed record Snet2EntitySpawnReq
{
    public uint RequestId { get; init; }
    public Snet2EntityKind Kind { get; init; }
    public Snet2EntityOrigin Origin { get; init; }
    public ushort Flags { get; init; }
    public ulong ModelHash { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double HeadingRad { get; init; }
    public int Health { get; init; }
    public byte[] Metadata { get; init; } = Array.Empty<byte>();
}

public sealed record Snet2SpawnPermit
{
    public uint RequestId { get; init; }
    public uint NetId { get; init; }
    public uint OwnerEpoch { get; init; }
    public Snet2SpawnPermitResult Result { get; init; }
    public Snet2EntityKind Kind { get; init; }
    public Snet2EntityOrigin Origin { get; init; }
}

public sealed record Snet2EntityCreate
{
    public uint NetId { get; init; }
    public int Bucket { get; init; }
    public byte SchemaVersion { get; init; } = 1;
    public Snet2EntityKind Kind { get; init; }
    public Snet2EntityOrigin Origin { get; init; }
    public ulong ModelHash { get; init; }
    public string OwnerPeerId { get; init; } = "";
    public uint OwnerEpoch { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double YawRaw { get; init; }
    public double PitchDeg { get; init; }
    public double RollDeg { get; init; }
    public double VelX { get; init; }
    public double VelY { get; init; }
    public double VelZ { get; init; }
    public int Health { get; init; }
    public uint StateFlags { get; init; }
    public uint Scenario { get; init; }
    public float Steer { get; init; }
    public float FwdSpeed { get; init; }
    public uint LinkedNetId { get; init; }
    public Snet2SeatOccupant[] SeatOccupants { get; init; } = Array.Empty<Snet2SeatOccupant>();
    public byte[] Metadata { get; init; } = Array.Empty<byte>();
    public Snet2VehicleDamageNode? Damage { get; init; }
    public bool IsTrailer { get; init; }
    public bool ServerOwned { get; init; }
}

public sealed record Snet2EntitySnapshot
{
    public uint NetId { get; init; }
    public uint OwnerEpoch { get; init; }
    public uint Sequence { get; init; }
    /// <summary>Low 16 bits of the sender's clock in milliseconds.</summary>
    public ushort SentMs { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double YawRaw { get; init; }
    public double PitchDeg { get; init; }
    public double RollDeg { get; init; }
    public double VelX { get; init; }
    public double VelY { get; init; }
    public double VelZ { get; init; }
    public int Health { get; init; }
    public uint StateFlags { get; init; }
    public uint Scenario { get; init; }
    public float Steer { get; init; }
    public float FwdSpeed { get; init; }
    public uint LinkedNetId { get; init; }
    public Snet2SeatOccupant[]? SeatOccupants { get; init; }
    public byte[]? Metadata { get; init; }
    public Snet2VehicleDamageNode? Damage { get; init; }
}

public sealed record Snet2EntityDespawn
{
    public uint NetId { get; init; }
    public Snet2EntityDespawnReason Reason { get; init; }
}

public sealed record Snet2OwnerClaimReq
{
    public uint NetId { get; init; }
    public uint RequestId { get; init; }
    public Snet2OwnerClaimReason Reason { get; init; }
    public sbyte RequestedSeat { get; init; } = -1;
}

public sealed record Snet2OwnerTransfer
{
    public uint NetId { get; init; }
    public uint OwnerEpoch { get; init; }
    public Snet2EntityOrigin Origin { get; init; }
    public Snet2OwnerTransferReason Reason { get; init; }
    public ushort Flags { get; init; }
    public string OwnerPeerId { get; init; } = "";
}
