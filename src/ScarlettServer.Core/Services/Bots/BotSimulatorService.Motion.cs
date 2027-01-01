using System.Globalization;

namespace ScarlettServer.Services;

/// <summary>What each bot does at every step, and the movement of the ones on foot.</summary>
public sealed partial class BotSimulatorService
{
    private const double FollowGapMeters = 2.5;
    private const int DuelShotEveryMs = 2600;

    private readonly record struct BotPose(TrailPoint At, double Vx, double Vy, int Seat, uint NetId, ulong Model);

    /// <summary>The player that the bots accompany, as the bots see it.</summary>
    private readonly record struct Target(string Id, TrailPoint At, EntitySyncState? State)
    {
        public bool InCar => State is { VehicleNetId: > 0, Seat: >= 0 };
        public bool Drives => State is { VehicleNetId: > 0, Seat: 0 };
        public double MetersTo(TrailPoint p) => Math.Sqrt((At.X - p.X) * (At.X - p.X) + (At.Y - p.Y) * (At.Y - p.Y));
    }

    /// <summary>Roads that a bot can use without knowing the map.</summary>
    public PlayerRoads Roads { get; } = new();

    private string BuildTickPacket(BotWorker w, ServerApiHost apiHost, long nowMs, double dt)
    {
        (double ax, double ay, double az, string targetId, EntitySyncState? human) = ResolveAnchor(apiHost);
        w.FollowingPlayerId = w.Replay?.Name ?? targetId;
        w.Driver.Double.Original = w.Replay is null ? human?.PlayerId ?? "" : BotRoute.Who;
        w.RegistryOn = w.Driver.Active || apiHost.UdpRelay is { } relay && relay.Entities.Mode != Net.EntityAuthorityMode.Off;
        var who = new Target(targetId, PoseOf(apiHost, human) ?? new TrailPoint(ax, ay, az, human?.Heading ?? 0, 0, 0), human);
        BotPose p = w.Behavior switch
        {
            BotBehavior.Convoy => StepConvoy(w, who, nowMs, dt),
            BotBehavior.Handoff => StepHandoff(w, who, nowMs, dt),
            BotBehavior.Mirror => StepMirror(w, who, nowMs, dt),
            BotBehavior.Double => StepDouble(w, who, nowMs, dt),
            BotBehavior.Replay when w.Replay is { } route => StepReplay(w, route, apiHost, nowMs),
            BotBehavior.Medic or BotBehavior.Patient => StepRescue(w, who, nowMs, dt),
            BotBehavior.PickupDriver => StepPickup(w, who, apiHost, nowMs, dt),
            BotBehavior.DriveVehicle => StepDrive(w, who, apiHost, nowMs, dt),
            BotBehavior.RidePlayerVehicle => StepRide(w, who, dt),
            _ => StepOrbit(w, who, dt),
        };
        if (w.Behavior == BotBehavior.CombatDuel) Duel(w, human, nowMs);
        w.LastAt = p.At;
        w.ActiveSeat = p.Seat;
        w.ActiveVehNetId = p.NetId;
        w.LastCoordsSummary = string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", p.At.X, p.At.Y, p.At.Z);
        double heading = p.At.Yaw % (Math.PI * 2);
        return RageHashHelper.BuildSyncV3Packet(
            w.BotId, p.At.X, p.At.Y, p.At.Z, heading < 0 ? heading + Math.PI * 2 : heading, $"0x{p.Model:X}", w.ModelHashHex, w.Name,
            nowMs - w.StartedMs, p.Vx, p.Vy, p.Seat, p.NetId, RageHashHelper.ResolveWeaponHex(w.WeaponId), w.IsDowned ? 0 : 200,
            !w.IsDowned && nowMs <= w.ShootUntilTickMs, 50);
    }

    private static void Duel(BotWorker w, EntitySyncState? human, long nowMs)
    {
        if (w.IsDowned || human is null || nowMs < w.NextDuelShotMs) return;
        w.NextDuelShotMs = nowMs + DuelShotEveryMs;
        w.ShootUntilTickMs = nowMs + 420;
        w.PendingControlPacket ??= $"HIT:{w.BotId}|{human.PlayerId}|{RageHashHelper.ResolveWeaponHex(w.WeaponId)}|10";
    }

    // ---- On foot

    private static BotPose OnFoot(BotWorker w) => new(w.Walker.At, w.Walker.Vx, w.Walker.Vy, -1, 0, 0);

    private static BotPose WalkTo(BotWorker w, TrailPoint to, double dt, double maxSpeed = BotWalker.RunSpeed, bool keepGoing = false)
    {
        if (w.IsDowned && w.Walker.Placed) w.Walker.Stand();
        else w.Walker.Step(to, maxSpeed, dt, keepGoing);
        return OnFoot(w);
    }

    private static TrailPoint Beside(TrailPoint p, double angle, double meters) =>
        p with { X = p.X + Math.Cos(angle) * meters, Y = p.Y + Math.Sin(angle) * meters };

    private static TrailPoint LookingAt(TrailPoint p, TrailPoint what) => p with { Yaw = Math.Atan2(p.X - what.X, what.Y - p.Y) };

    /// <summary>Walks behind the player, over the ground that the player has walked. It does not chase cars.</summary>
    private static BotPose FollowOnFoot(BotWorker w, Target who, double dt)
    {
        TrailPoint beside = Beside(who.At, w.SlotIndex * 0.6, FollowGapMeters);
        if (who.InCar)
        {
            if (w.Walker.Placed) w.Walker.Stand(); else w.Walker.Place(LookingAt(beside, who.At));
            return OnFoot(w);
        }
        w.Path.Add(who.At);
        double gap = FollowGapMeters + w.SlotIndex % 4 * 1.2;
        TrailPoint to = w.Path.Length - w.Path.Start >= gap ? w.Path.At(w.Path.Length - gap) : beside;
        return WalkTo(w, LookingAt(to, who.At), dt);
    }

    private static BotPose StepOrbit(BotWorker w, Target who, double dt)
    {
        if (!who.InCar || !w.Walker.Placed) w.Center = who.At;
        double radius = w.OrbitRadius, x = w.Walker.At.X - w.Center.X, y = w.Walker.At.Y - w.Center.Y;
        bool placed = w.Walker.Placed;
        double angle = placed ? Math.Atan2(y, x) + Math.Min(0.8, 2.2 / radius) : (w.SlotIndex - 1) * Math.PI * 0.45;
        bool away = placed && Math.Abs(Math.Sqrt(x * x + y * y) - radius) > 2.5;
        double speed = away ? BotWalker.RunSpeed : Math.Clamp(w.AngularStep * 20 * radius, 1, 3);
        return WalkTo(w, Beside(w.Center, angle, radius), dt, speed, keepGoing: true);
    }

    private static BotPose StepRide(BotWorker w, Target who, double dt)
    {
        if (!who.InCar || string.IsNullOrWhiteSpace(who.State!.VehicleModel)) return FollowOnFoot(w, who, dt);
        w.Walker.Place(Beside(who.At, who.At.Yaw, 2)); // where it gets out
        ulong model = RageHashHelper.TryParseVehicleModel(who.State.VehicleModel, out ulong known) ? known : RageHashHelper.JoaatLower(who.State.VehicleModel);
        return new BotPose(who.At, 0, 0, w.SeatPreference, who.State.VehicleNetId, model);
    }

    private static BotPose StepRescue(BotWorker w, Target who, long nowMs, double dt)
    {
        if (w.Behavior == BotBehavior.Medic) w.PendingControlPacket ??= w.Driver.Rescue.StepMedic(nowMs);
        else w.IsDowned = w.Driver.Rescue.StepPatient(w.IsDowned, nowMs);
        return FollowOnFoot(w, who, dt);
    }

    // ---- Who they follow

    private static EntitySyncState? FindTargetHuman(ServerApiHost apiHost) =>
        apiHost.WorldSync.GetSnapshot().Entities.FirstOrDefault(e => !IsBotId(e.PlayerId));

    private static (double X, double Y, double Z, string TargetId, EntitySyncState? Human) ResolveAnchor(ServerApiHost apiHost)
    {
        EntitySyncState? human = FindTargetHuman(apiHost);
        if (human is not null)
            return (human.X, human.Y, human.Z, human.PlayerId, human);

        WaypointEntry? wp = apiHost.World.GetWaypoints().FirstOrDefault();
        if (wp is not null)
            return (wp.X, wp.Y, wp.Z, wp.Name, null);

        return (0.0, 0.0, 20.0, "origin", null);
    }
}
