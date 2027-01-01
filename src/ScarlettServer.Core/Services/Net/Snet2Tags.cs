namespace ScarlettServer.Services.Net;

public enum Snet2PacketKind : byte
{
    ClientHello = 0x01,
    ServerChallenge = 0x02,
    ClientAuth = 0x03,
    ServerHello = 0x04,
    EncryptedData = 0x10,
    /// <summary>Same header and content as <see cref="EncryptedData"/>, closed with AES-256-GCM.</summary>
    EncryptedDataAes = 0x11,
}

[Flags]
public enum Snet2Caps : uint
{
    None = 0,
    EncryptedAead = 1u << 0,
    ReliableLanes = 1u << 1,
    QuantizedSync = 1u << 2,
    RoutingBuckets = 1u << 3,
    AreaHostAmbient = 1u << 4,
    VehicleDamageV2 = 1u << 5,
    ClockSync = 1u << 6,
    VoiceOpus48k = 1u << 7,
    // Bit 8 was the entity registry of 2026-12-16, with other rules. Do not reuse it.
    /// <summary>Only ScarlettNet v2.29.0 and v2.29.1 announce it. Later ones answer the offer, so nothing changes while the registry is off.</summary>
    EntityAuthority = 1u << 9,
    /// <summary>It can open and close packets with AES-256-GCM. The server chooses which cipher is used.</summary>
    AesGcm = 1u << 10,
    /// <summary>It understands the short movements, and the cards that go before them.</summary>
    ShortMotion = 1u << 11,
    /// <summary>It understands the real posture of the bodies, and the short numbers of the players.</summary>
    Posture = 1u << 12,
    /// <summary>It understands how far a voice goes, and that one came by a call.</summary>
    VoiceManners = 1u << 13,
    /// <summary>It understands the posture of the characters of the street, and the parts of the full synchronization past the first 32.</summary>
    NpcPosture = 1u << 14,
    AllImplemented = EncryptedAead | ReliableLanes | QuantizedSync | RoutingBuckets
        | AreaHostAmbient | VehicleDamageV2 | ClockSync | VoiceOpus48k | ShortMotion | Posture | VoiceManners | NpcPosture,
}

public enum Snet2Tag : byte
{
    Ping = 0x01,
    Pong = 0x02,
    ReliableFrame = 0x03,
    ReliableAck = 0x04,
    /// <summary>The player leaves now. Empty. The client sends it three times; the first one closes the session.</summary>
    Goodbye = 0x05,
    NodeMovement = 0x10,
    NodeVehicleDamage = 0x11,
    NodeAppearance = 0x12,
    BucketAssign = 0x13,
    VehicleOwnership = 0x14,
    VoiceOpusFrame = 0x15,
    EntitySpawnReq = 0x16,
    SpawnPermit = 0x17,
    EntityCreate = 0x18,
    EntityDespawn = 0x19,
    EntitySnapshot = 0x1A,
    OwnerClaimReq = 0x1B,
    OwnerTransfer = 0x1C,
    EntityRules = 0x1D,
    EntityState = 0x1E,
    EntityDamage = 0x1F,
    LegacyTextTunnel = 0x20,
    ScriptHello = 0x21,
    ScriptPart = 0x22,
    LiveHello = 0x23,
    PlayerAct = 0x24,
    WorldEvent = 0x25,
    NpcAct = 0x26,
    NpcHit = 0x27,
    VehicleAct = 0x28,
    VehicleShape = 0x29,
    ObjectMove = 0x2A,
    LoadScreen = 0x2B,
    /// <summary>How each bone of a player is turned. Only between those who have <see cref="Snet2Caps.Posture"/>.</summary>
    Posture = 0x2C,
    /// <summary>A movement in a third of the bytes. Only from the server, to those who have <see cref="Snet2Caps.ShortMotion"/>.</summary>
    NodeMotion = 0x2D,
    /// <summary>The short number of a player, and what almost never changes. Only the server says it, before using it.</summary>
    PlayerCard = 0x2E,
    /// <summary>How the line of a player is. Only the games say it.</summary>
    LinkReport = 0x2F,
    /// <summary>How each bone of a character of the street is turned: its number in the registry, and the same bytes as <see cref="Posture"/>.</summary>
    NpcPosture = 0x30,
}
