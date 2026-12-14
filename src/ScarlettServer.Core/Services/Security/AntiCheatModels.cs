namespace ScarlettServer.Services.Security;

public sealed record AntiCheatPolicy(
    double MaxOnFootSpeedMps = 14.5,
    double MaxGroundVehicleSpeedMps = 105.0,
    double MaxAirVehicleSpeedMps = 220.0,
    double ExitVehicleGraceSeconds = 2.0,
    double SnapBackGraceSeconds = 3.5,
    double ParkedObserverProtectMeters = 160.0,
    int GodmodeHitThreshold = 5,
    int StrikeKickThreshold = 5);

public sealed record MovementCheckResult(
    bool Accepted,
    string Reason,
    double ObservedSpeedMps,
    double LimitMps,
    bool UsedGrace,
    bool ConsumedSnapBack,
    int Strikes);

public sealed record AntiCheatViolation(
    DateTimeOffset Utc,
    string PlayerId,
    string Kind,
    string Detail,
    double ObservedValue,
    double ThresholdValue,
    int TotalStrikes);

public sealed record PlayerAcSnapshot(
    string PlayerId,
    int Strikes,
    bool InVehicle,
    uint VehicleNetId,
    bool HasGodmodeGrant,
    int AbsorbedHits,
    DateTimeOffset ExitGraceUntilUtc,
    bool PendingSnapBack);
