using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Movement of the bots that drive, with the entity registry on or off. They only use roads that a player has driven.</summary>
public sealed partial class BotSimulatorService
{
    private const double ConvoyGapMeters = 11;
    private const double ParkBehindMeters = 12;
    /// <summary>Free road that a bot leaves before its end, where the car of the player usually is.</summary>
    private const double RoadEndMeters = 10;
    private const double RoadNearMeters = 40;
    private const double PatrolMeters = 60;
    private const double PatrolSpeed = 10;
    private const double RideSpeed = 11;
    private const double LeftBehindMeters = 90;
    private const int SettledMs = 1500;
    private const int GetOutAfterMs = 2500;
    private const int NextHandoffMs = 30_000;

    /// <summary>The registered vehicle knows its slope. The player alone does not.</summary>
    private static TrailPoint? PoseOf(ServerApiHost apiHost, EntitySyncState? human) =>
        human is { VehicleNetId: > 0 } && apiHost.UdpRelay is { } relay && relay.Entities.TryGet(human.VehicleNetId, out EntityView car)
            ? new TrailPoint(car.X, car.Y, car.Z, car.Yaw, car.Pitch, car.Roll) : null;

    /// <summary>The convoy uses the player's model, which surely exists. The others use a different one: two equal cars look like a duplicate.</summary>
    private static ulong ModelFor(BotWorker w, EntitySyncState? human)
    {
        if (RageHashHelper.TryParseVehicleModel(w.VehicleId, out ulong chosen)) return chosen;
        if (w.RegisteredModel != 0) return w.RegisteredModel;
        IReadOnlyList<ulong> known = RageHashHelper.KnownVehicleModels;
        bool parsed = RageHashHelper.TryParseVehicleModel(human?.VehicleModel, out ulong same);
        ulong other = known[w.SlotIndex % known.Count];
        if (parsed && other == same) other = known[(w.SlotIndex + 1) % known.Count];
        return w.RegisteredModel = parsed && w.Behavior == BotBehavior.Convoy ? same : other;
    }

    private static uint CarOf(BotWorker w) => w.RegistryOn ? w.Driver.Car : w.OwnVehicleNetId;

    private static BotPose InCar(BotWorker w, TrailPoint at, double vx, double vy, ulong model)
    {
        w.Driver.Place(at, vx, vy);
        w.Walker.Place(Beside(at, at.Yaw + Math.PI, 1.9)); // it gets out through the driver's door
        return new BotPose(at, vx, vy, 0, CarOf(w), model);
    }

    /// <summary>With the registry on, a car exists only once the server has granted it.</summary>
    private static bool HasCar(BotWorker w, ulong model, TrailPoint at, long nowMs)
    {
        if (!w.RegistryOn || w.Driver.OwnsCar) return true;
        // The server grants it only where it already knows that the bot is.
        if (Math.Abs(w.LastAt.X - at.X) + Math.Abs(w.LastAt.Y - at.Y) < 10) w.Driver.EnsureCar(model, at, nowMs);
        return false;
    }

    private static void LeaveCar(BotWorker w)
    {
        if (w.Driver.OwnsCar) w.Driver.Entities.Report(w.Driver.Car, Snet2EntityStateKind.Gone);
        w.Driver.ForgetCar();
    }

    private BotPose StepConvoy(BotWorker w, Target who, long nowMs, double dt)
    {
        if (who.Drives && !w.Trail.Add(who.At))
        {
            w.Follower.Restart();
            LeaveCar(w);
        }
        int place = 1 + _workers.Values.Count(o => o.Behavior == BotBehavior.Convoy && o.SlotIndex < w.SlotIndex);
        // Until the player has covered some ground there is no known road to put a car on.
        if (w.Trail.Length - w.Trail.Start < ConvoyGapMeters * place + 4) return FollowOnFoot(w, who, dt);
        ulong model = ModelFor(w, who.State);
        TrailPoint at = w.Follower.Step(w.Trail, ConvoyGapMeters * place, dt);
        if (!HasCar(w, model, at, nowMs)) return new BotPose(at, 0, 0, -1, 0, 0);
        (double x, double y, _) = w.Trail.Direction(w.Follower.Arc, 0.8);
        return InCar(w, at, x * w.Follower.Speed, y * w.Follower.Speed, model);
    }

    /// <summary>Repeats the traffic. It goes on foot next to the player and, when the player drives, in its own car behind.</summary>
    private BotPose StepMirror(BotWorker w, Target who, long nowMs, double dt)
    {
        w.Driver.Mirror.Step(who.At.X, who.At.Y, who.State?.VehicleNetId ?? 0, nowMs);
        return StepConvoy(w, who, nowMs, dt);
    }

    private BotPose StepHandoff(BotWorker w, Target who, long nowMs, double dt)
    {
        w.Trail.Add(who.At);
        if (w.Driver.Car == 0)
        {
            bool room = w.Trail.Length - w.Trail.Start > ParkBehindMeters + 2;
            if (who.Drives || !room || nowMs < w.PhaseSinceMs) return FollowOnFoot(w, who, dt);
            if (!w.Settled)
            {
                BotTrail? road = RoadNear(who, out double arc);
                w.Center = road is null ? w.Trail.At(w.Trail.Length - ParkBehindMeters) : PointOf(road, SpotOn(road, arc), 1);
                w.Settled = true;
            }
            w.PhaseSinceMs = 0;
            HasCar(w, ModelFor(w, who.State), w.Center, nowMs);
            return new BotPose(w.Center, 0, 0, -1, 0, 0);
        }
        if (w.PhaseSinceMs == 0) w.PhaseSinceMs = nowMs;
        if (!w.Driver.OwnsCar || who.MetersTo(w.Center) > 80)
        {
            // Somebody drives it, or the player went away: another one later.
            w.Driver.ForgetCar();
            w.Settled = false;
            w.PhaseSinceMs = nowMs + NextHandoffMs;
            return FollowOnFoot(w, who, dt);
        }
        return nowMs - w.PhaseSinceMs < GetOutAfterMs
            ? InCar(w, w.Center, 0, 0, ModelFor(w, who.State))
            : WalkTo(w, LookingAt(Beside(w.Center, w.Center.Yaw + Math.PI, 3.2), w.Center), dt, 1.6);
    }

    // ---- Roads

    private BotTrail? RoadNear(Target who, out double arc)
    {
        BotTrail? road = Roads.Of(who.Id);
        (arc, double meters) = road?.Nearest(who.At.X, who.At.Y) ?? (0, double.MaxValue);
        return meters <= RoadNearMeters ? road : null;
    }

    /// <summary>A free place on the road close to the player: behind if there is room, otherwise ahead.</summary>
    private static double SpotOn(BotTrail road, double near)
    {
        double low = road.Start + 2, high = road.Length - RoadEndMeters;
        double behind = Math.Min(near - 7, high);
        return behind >= low ? behind : Math.Clamp(near + 7, low, high);
    }

    private static TrailPoint PointOf(BotTrail road, double arc, int facing)
    {
        (double x, double y, double slope) = road.Direction(arc, 1.5);
        return road.At(arc) with { Yaw = Math.Atan2(-x * facing, y * facing), Pitch = slope * facing, Roll = 0 };
    }

    /// <summary>
    /// Puts the car on a road near the player. Without a known road it waits parked, because driving blindly sends the
    /// car through walls. Returns false while there is no place for it yet.
    /// </summary>
    private bool TakePlace(BotWorker w, Target who, bool boarded, ServerApiHost apiHost, long nowMs)
    {
        if (who.MetersTo(w.StillAt) > 2) (w.StillAt, w.StillSinceMs) = (who.At, nowMs);
        BotTrail? road = RoadNear(who, out double near);
        TrailPoint car = w.Drive.Road is null ? w.Center : w.Drive.Pose();
        if (w.Settled && !boarded && (who.MetersTo(car) > LeftBehindMeters || (w.Drive.Road is null && road is not null)))
        {
            // The player is on another road now. A car that jumps there would be seen flying: this one goes, another one comes.
            LeaveCar(w);
            w.Drive.Forget();
            (w.Settled, w.Moved) = (false, true);
        }
        if (w.Settled) return true;
        if (w.Moved && nowMs - w.StillSinceMs < SettledMs) return false;
        if (road is not null)
        {
            double arc = SpotOn(road, near), low = road.Start + 2, high = road.Length - RoadEndMeters;
            if (w.Behavior == BotBehavior.DriveVehicle) (low, high) = PatrolOf(w, road, near);
            w.Drive.Begin(road, w.Behavior == BotBehavior.DriveVehicle ? Math.Clamp(arc, low, high) : arc, high - arc >= arc - low ? 1 : -1);
        }
        else
        {
            w.Center = Beside(who.At, who.At.Yaw, 6 + 3.5 * (w.SlotIndex - 1));
            if (!w.Told) apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' knows no road here, so it waits parked. Drive about 50 m with any car and it will use that road.");
            w.Told = true;
        }
        return w.Settled = true;
    }

    /// <summary>Each bot patrols a stretch of its own, so they never meet head on.</summary>
    private (double Low, double High) PatrolOf(BotWorker w, BotTrail road, double near)
    {
        double low = Math.Max(road.Start + 2, near - PatrolMeters), high = Math.Min(road.Length - RoadEndMeters, near + PatrolMeters);
        int bots = 0, index = 0;
        foreach (BotWorker o in _workers.Values)
        {
            if (o.Behavior != BotBehavior.DriveVehicle) continue;
            bots++;
            if (o.SlotIndex < w.SlotIndex) index++;
        }
        double each = (high - low) / Math.Max(1, bots);
        double from = low + each * index, to = from + each - (bots > 1 ? 8 : 0);
        return to > from ? (from, to) : (from, from);
    }

    /// <summary>A player took its car: it goes on foot for a while, and then it comes with another one.</summary>
    private static bool Robbed(BotWorker w, ServerApiHost apiHost, long nowMs)
    {
        if (w.RegistryOn && w.Driver.Car != 0 && !w.Driver.OwnsCar)
        {
            w.Driver.ForgetCar();
            w.Drive.Forget();
            (w.Settled, w.PhaseSinceMs) = (false, nowMs + NextHandoffMs);
            apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' lost its car to a player. It brings another one in {NextHandoffMs / 1000} seconds.");
        }
        return nowMs < w.PhaseSinceMs;
    }

    private BotPose StepDrive(BotWorker w, Target who, ServerApiHost apiHost, long nowMs, double dt)
    {
        if (Robbed(w, apiHost, nowMs)) return FollowOnFoot(w, who, dt);
        if (!TakePlace(w, who, boarded: false, apiHost, nowMs)) return FollowOnFoot(w, who, dt);
        if (w.Drive.Road is { } road)
        {
            (double near, _) = road.Nearest(who.At.X, who.At.Y);
            (double low, double high) = PatrolOf(w, road, near);
            w.Drive.Step(low, high, PatrolSpeed, InTheWay(w, who), nowMs, dt);
        }
        return Drive(w, who, nowMs);
    }

    private BotPose StepPickup(BotWorker w, Target who, ServerApiHost apiHost, long nowMs, double dt)
    {
        if (Robbed(w, apiHost, nowMs)) return FollowOnFoot(w, who, dt);
        bool boarded = CarOf(w) != 0 && who.State?.VehicleNetId == CarOf(w);
        if (!TakePlace(w, who, boarded, apiHost, nowMs)) return FollowOnFoot(w, who, dt);
        // Nobody inside: it brakes and waits where it is, and goes on from there.
        if (w.Drive.Road is { } road) w.Drive.Step(road.Start + 2, road.Length - RoadEndMeters, RideSpeed, hold: !boarded, nowMs, dt);
        return Drive(w, who, nowMs);
    }

    private static BotPose Drive(BotWorker w, Target who, long nowMs)
    {
        ulong model = ModelFor(w, who.State);
        TrailPoint at = w.Drive.Road is null ? w.Center : w.Drive.Pose();
        if (!HasCar(w, model, at, nowMs)) return new BotPose(at, 0, 0, -1, 0, 0);
        (double vx, double vy) = w.Drive.Velocity();
        return InCar(w, at, vx, vy, model);
    }

    /// <summary>The player stands on the road in front of the car.</summary>
    private static bool InTheWay(BotWorker w, Target who)
    {
        if (who.InCar || w.Drive.Road is not { } road) return false;
        TrailPoint car = w.Drive.Pose();
        (double x, double y, _) = road.Direction(w.Drive.Arc, 1.5);
        double dx = who.At.X - car.X, dy = who.At.Y - car.Y, ahead = (dx * x + dy * y) * w.Drive.Heading, aside = Math.Abs(dx * y - dy * x);
        return ahead is > 0 and < 11 && aside < 3;
    }
}
