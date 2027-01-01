using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>A bot that does what a player did another day, in the same place.</summary>
public sealed partial class BotSimulatorService
{
    private const double CarReadyMeters = 9;
    private const int LongestCarWaitMs = 4000;

    /// <summary>Null when no more bots fit.</summary>
    public BotInstanceInfo? Play(ServerApiHost apiHost, ServerConfig config, string name, BotRoute route, bool once) =>
        SpawnBot(apiHost, config, new BotSpawnRequest(null, BotBehavior.Replay) { Replay = new BotReplay(name, route, once) });

    private BotPose StepReplay(BotWorker w, BotReplay r, ServerApiHost apiHost, long nowMs)
    {
        BotEntityDriver driver = w.Driver;
        BotDouble d = driver.Double;
        (d.Body, d.Harmless, d.Meters, w.Exact) = (true, true, 0, null);
        d.Stand(0);
        if (r.Once && r.Times > 0) { StopBot(w.BotId, apiHost); return new BotPose(w.LastAt, 0, 0, -1, 0, 0); }

        TrailPoint at = d.Last is { } p ? new TrailPoint(p.X, p.Y, p.Z, p.HeadingRad, 0, 0) : r.Start;
        uint seat = 0;
        ulong model = 0;
        (double vx, double vy) = (0, 0);
        bool waits = false;
        // A player took its car: the next one is another.
        if (driver.Car != 0 && !driver.OwnsCar) driver.ForgetCar();
        if (r.Ride(at, CarReadyMeters) is { } ride)
        {
            RouteCar car = r.CarOf(ride);
            if (driver.Repeated != ride.Car) { LeaveCar(w); driver.Repeated = ride.Car; }
            bool inside = r.IsInside(ride);
            if (inside) at = car.At;
            bool there = HasCar(w, ride.Model, car.At, nowMs);
            if (there)
            {
                driver.Place(car.At, car.Vx, car.Vy);
                if (inside) (seat, model, vx, vy) = (CarOf(w), ride.Model, car.Vx, car.Vy);
            }
            waits = inside && !there;
        }
        if (!waits) w.PhaseSinceMs = nowMs;
        r.Waits = waits && nowMs - w.PhaseSinceMs < LongestCarWaitMs;
        w.Exact = d.Movement((uint)(nowMs - w.StartedMs), seat, seat != 0 ? at : null, nowMs);
        return new BotPose(at, vx, vy, seat != 0 ? 0 : -1, seat, model);
    }
}
