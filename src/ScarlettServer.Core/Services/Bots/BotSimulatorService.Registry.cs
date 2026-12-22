using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Movement of the bots that use registered vehicles, and of the convoy in both systems.</summary>
public sealed partial class BotSimulatorService
{
    private const double ConvoyGapMeters = 11;
    private const double ParkBehindMeters = 12;
    private const double CircleRadius = 18;
    private const double CircleSpeed = 8;
    private const int GetOutAfterMs = 2500;
    private const int NextHandoffMs = 30_000;

    private readonly record struct BotPose(TrailPoint At, double Vx, double Vy, int Seat, uint NetId, ulong Model);

    private static bool UsesRegistry(BotWorker w) =>
        w.Behavior is BotBehavior.Convoy or BotBehavior.Handoff or BotBehavior.Mirror or BotBehavior.Medic or BotBehavior.Patient
        || (w.Driver.Active && w.Behavior is BotBehavior.DriveVehicle or BotBehavior.PickupDriver);

    private string BuildRegistryTickPacket(BotWorker w, ServerApiHost apiHost, long nowMs, double dt, long tick)
    {
        (double ax, double ay, double az, string targetId, EntitySyncState? human) = ResolveAnchor(apiHost);
        w.FollowingPlayerId = targetId;
        TrailPoint anchor = PoseOf(apiHost, human) ?? new TrailPoint(ax, ay, az, human?.Heading ?? 0, 0, 0);
        bool humanDrives = human is { VehicleNetId: > 0, Seat: 0 };
        BotPose p = w.Behavior switch
        {
            BotBehavior.Convoy => StepConvoy(w, anchor, humanDrives, human, nowMs, dt),
            BotBehavior.Handoff => StepHandoff(w, anchor, humanDrives, human, nowMs),
            BotBehavior.Mirror => StepMirror(w, anchor, nowMs),
            BotBehavior.Medic or BotBehavior.Patient => StepRescue(w, anchor, nowMs),
            BotBehavior.PickupDriver => StepPickup(w, anchor, human, nowMs, dt),
            _ => StepCircle(w, anchor, human, nowMs, dt),
        };
        w.ActiveSeat = p.Seat;
        w.ActiveVehNetId = p.NetId;
        w.LastCoordsSummary = string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", p.At.X, p.At.Y, p.At.Z);
        double heading = p.At.Yaw < 0 ? p.At.Yaw + Math.PI * 2 : p.At.Yaw;
        return RageHashHelper.BuildSyncV3Packet(
            w.BotId, p.At.X, p.At.Y, p.At.Z, heading, $"0x{p.Model:X}", w.ModelHashHex, w.Name, tick * 50, p.Vx, p.Vy, p.Seat, p.NetId,
            RageHashHelper.ResolveWeaponHex(w.WeaponId), w.IsDowned ? 0 : 200, false, 50);
    }

    /// <summary>The registered vehicle knows its slope. The player alone does not.</summary>
    private static TrailPoint? PoseOf(ServerApiHost apiHost, EntitySyncState? human) =>
        human is { VehicleNetId: > 0 } && apiHost.UdpRelay is { } relay && relay.Entities.TryGet(human.VehicleNetId, out EntityView car)
            ? new TrailPoint(car.X, car.Y, car.Z, car.Yaw, car.Pitch, car.Roll) : null;

    private static ulong ModelFor(BotWorker w, EntitySyncState? human)
    {
        if (RageHashHelper.TryParseVehicleModel(w.VehicleId, out ulong chosen)) return chosen;
        if (w.RegisteredModel == 0)
            w.RegisteredModel = RageHashHelper.TryParseVehicleModel(human?.VehicleModel, out ulong same)
                ? same : RageHashHelper.KnownVehicleModels[w.SlotIndex % RageHashHelper.KnownVehicleModels.Count];
        return w.RegisteredModel;
    }

    private static BotPose OnFoot(BotWorker w, TrailPoint near, double side)
    {
        double angle = near.Yaw + w.SlotIndex * 0.6;
        return new BotPose(near with { X = near.X + Math.Cos(angle) * side, Y = near.Y + Math.Sin(angle) * side }, 0, 0, -1, 0, 0);
    }

    private static BotPose InCar(BotWorker w, TrailPoint at, double speed, ulong model)
    {
        double vx = -Math.Sin(at.Yaw) * speed, vy = Math.Cos(at.Yaw) * speed;
        w.Driver.Place(at, vx, vy);
        return new BotPose(at, vx, vy, 0, w.Driver.Active ? w.Driver.Car : w.OwnVehicleNetId, model);
    }

    /// <summary>With the registry on, a car exists only once the server has granted it.</summary>
    private static bool HasCar(BotWorker w, ulong model, TrailPoint at, long nowMs)
    {
        if (!w.Driver.Active || w.Driver.OwnsCar) return true;
        w.Driver.EnsureCar(model, at, nowMs);
        return false;
    }

    private BotPose StepConvoy(BotWorker w, TrailPoint human, bool humanDrives, EntitySyncState? state, long nowMs, double dt)
    {
        if (humanDrives && !w.Trail.Add(human))
        {
            w.Follower.Restart();
            LeaveCar(w);
        }
        int place = 1 + _workers.Values.Count(o => o.Behavior == BotBehavior.Convoy && o.SlotIndex < w.SlotIndex);
        double gap = ConvoyGapMeters * place;
        // Until the player has covered some ground there is no known road to put a car on.
        if (w.Trail.Length - w.Trail.Start < ConvoyGapMeters * place + 4) return OnFoot(w, human, 3);
        ulong model = ModelFor(w, state);
        TrailPoint at = w.Follower.Step(w.Trail, gap, dt);
        return HasCar(w, model, at, nowMs) ? InCar(w, at, w.Follower.Speed, model) : new BotPose(at, 0, 0, -1, 0, 0);
    }

    private static void LeaveCar(BotWorker w)
    {
        if (w.Driver.OwnsCar) w.Driver.Entities.Report(w.Driver.Car, Snet2EntityStateKind.Gone);
        w.Driver.ForgetCar();
    }

    private static BotPose StepHandoff(BotWorker w, TrailPoint human, bool humanDrives, EntitySyncState? state, long nowMs)
    {
        w.Trail.Add(human);
        if (w.Driver.Car == 0)
        {
            bool room = w.Trail.Length - w.Trail.Start > ParkBehindMeters + 2;
            if (humanDrives || !room || nowMs < w.PhaseSinceMs) return OnFoot(w, human, 3);
            w.Center = w.Trail.At(w.Trail.Length - ParkBehindMeters);
            w.Driver.EnsureCar(ModelFor(w, state), w.Center, nowMs);
            w.PhaseSinceMs = 0;
            return new BotPose(w.Center, 0, 0, -1, 0, 0);
        }
        if (w.PhaseSinceMs == 0) w.PhaseSinceMs = nowMs;
        double far = Math.Sqrt((human.X - w.Center.X) * (human.X - w.Center.X) + (human.Y - w.Center.Y) * (human.Y - w.Center.Y));
        if (!w.Driver.OwnsCar || far > 80)
        {
            // Somebody drives it, or the player went away: another one later.
            w.Driver.ForgetCar();
            w.PhaseSinceMs = nowMs + NextHandoffMs;
            return OnFoot(w, human, 3);
        }
        return nowMs - w.PhaseSinceMs < GetOutAfterMs ? InCar(w, w.Center, 0, ModelFor(w, state)) : OnFoot(w, w.Center, 2.6);
    }

    private static BotPose StepMirror(BotWorker w, TrailPoint human, long nowMs)
    {
        w.Driver.Mirror.Step(human.X, human.Y, nowMs);
        return OnFoot(w, human, 3);
    }

    private static BotPose StepRescue(BotWorker w, TrailPoint human, long nowMs)
    {
        if (w.Behavior == BotBehavior.Medic) w.PendingControlPacket ??= w.Driver.Rescue.StepMedic(nowMs);
        else w.IsDowned = w.Driver.Rescue.StepPatient(w.IsDowned, nowMs);
        // On the ground it stays where it fell.
        if (!w.IsDowned) w.Center = human;
        return OnFoot(w, w.Center, 2.5);
    }

    private static BotPose StepCircle(BotWorker w, TrailPoint human, EntitySyncState? state, long nowMs, double dt)
    {
        ulong model = ModelFor(w, state);
        double radius = Math.Max(12, w.OrbitRadius);
        if (!w.Driver.OwnsCar || Math.Abs(human.X - w.Center.X) + Math.Abs(human.Y - w.Center.Y) > 60) w.Center = human;
        return Circle(w, model, radius, nowMs, dt);
    }

    private static BotPose Circle(BotWorker w, ulong model, double radius, long nowMs, double dt)
    {
        bool has = w.Driver.OwnsCar;
        if (has) w.Angle = (w.Angle + CircleSpeed / radius * dt) % (Math.PI * 2);
        double angle = w.Angle + (w.SlotIndex - 1) * Math.PI * 0.45;
        var at = new TrailPoint(w.Center.X + Math.Cos(angle) * radius, w.Center.Y + Math.Sin(angle) * radius, w.Center.Z, angle, 0, 0);
        return HasCar(w, model, at, nowMs) ? InCar(w, at, CircleSpeed, model) : new BotPose(at, 0, 0, -1, 0, 0);
    }

    private static BotPose StepPickup(BotWorker w, TrailPoint human, EntitySyncState? state, long nowMs, double dt)
    {
        ulong model = ModelFor(w, state);
        bool boarded = w.Driver.Car != 0 && state?.VehicleNetId == w.Driver.Car;
        if (!boarded) w.Trail.Add(human);
        if (w.Driver.Car == 0)
        {
            w.Center = w.Trail.Length - w.Trail.Start > 8 ? w.Trail.At(w.Trail.Length - 7) : human with { X = human.X + 6 };
            w.PhaseSinceMs = 0;
        }
        if (!boarded || !w.Driver.OwnsCar)
            return HasCar(w, model, w.Center, nowMs) ? InCar(w, w.Center, 0, model) : new BotPose(w.Center, 0, 0, -1, 0, 0);
        if (w.PhaseSinceMs == 0)
        {
            // The circle starts exactly where the car is parked and in the direction it faces.
            w.PhaseSinceMs = nowMs;
            w.Angle = w.Center.Yaw - (w.SlotIndex - 1) * Math.PI * 0.45;
            w.Center = w.Center with { X = w.Center.X - Math.Cos(w.Center.Yaw) * CircleRadius, Y = w.Center.Y - Math.Sin(w.Center.Yaw) * CircleRadius };
        }
        return Circle(w, model, CircleRadius, nowMs, dt);
    }
}
