using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Where the double of the player goes: on foot at its side, and in a car like the one of the player.</summary>
public sealed partial class BotSimulatorService
{
    /// <summary>Two cars closer than this touch each other.</summary>
    private const double CarsApartMeters = 4;
    private const double DoubleCarGoneMeters = 80;

    private BotPose StepDouble(BotWorker w, Target who, long nowMs, double dt)
    {
        BotDouble d = w.Driver.Double;
        w.Exact = null;
        if (who.State is null) return StepOrbit(w, who, dt);
        (d.Body, d.Meters) = (true, w.OrbitRadius);
        if (!w.Settled || (w.Moved && !who.InCar)) d.Stand(who.At.Yaw);
        (w.Settled, w.Moved) = (true, who.InCar);

        TrailPoint? car = PlaceDoubleCar(w, who, nowMs);
        if (who.InCar && car is not { }) return new BotPose(Beside(who.At, who.At.Yaw, Math.Max(CarsApartMeters, w.OrbitRadius)), 0, 0, -1, 0, 0);
        uint seat = who.InCar ? CarOf(w) : 0;
        w.Exact = d.Movement((uint)(nowMs - w.StartedMs), seat, car, nowMs);
        TrailPoint at = who.InCar ? car!.Value : d.Beside(who.At);
        return new BotPose(at, 0, 0, seat != 0 ? 0 : -1, seat, seat != 0 ? ModelOfPlayerCar(w, who) : 0);
    }

    /// <summary>The time between two steps. A double repeats meanwhile what it hears, or what was recorded: a posture that waits is a posture that shakes.</summary>
    private static async Task RestAsync(BotWorker w, Snet2UdpClient link, CancellationToken ct)
    {
        const int StepMs = 50, LookMs = 10;
        if (!w.Driver.Double.Body) { await Task.Delay(StepMs, ct); return; }
        for (int ms = 0; ms < StepMs; ms += LookMs)
        {
            await Task.Delay(LookMs, ct);
            w.Driver.Read(link, Environment.TickCount64);
            w.Replay?.Step(w.Driver.Double, Environment.TickCount64);
            await link.SendAsync(w.Driver.Double.Step(), ct);
        }
    }

    /// <summary>The car stays where the one of the player stays, also after both get out. Null while there is none.</summary>
    private static TrailPoint? PlaceDoubleCar(BotWorker w, Target who, long nowMs)
    {
        BotEntityDriver driver = w.Driver;
        uint theirs = who.InCar ? who.State!.VehicleNetId : 0;
        if (theirs != 0 && theirs != driver.Repeated)
        {
            LeaveCar(w);
            driver.Repeated = theirs;
        }
        EntityClient.Copy? original = driver.Entities.Copies.GetValueOrDefault(driver.Repeated);
        if (theirs == 0 && (original is null || who.MetersTo(new TrailPoint(original.X, original.Y, original.Z, 0, 0, 0)) > DoubleCarGoneMeters))
        {
            LeaveCar(w);
            driver.Repeated = 0;
            return null;
        }
        TrailPoint from = original is null ? who.At : new TrailPoint(original.X, original.Y, original.Z, original.Yaw, original.Pitch, original.Roll);
        TrailPoint at = Beside(from, from.Yaw, Math.Max(CarsApartMeters, w.OrbitRadius));
        if (theirs != 0 ? !HasCar(w, ModelOfPlayerCar(w, who), at, nowMs) : !driver.OwnsCar) return null;
        driver.Place(at, original?.VelX ?? 0, original?.VelY ?? 0);
        if (original is not null && driver.OwnsCar) BotMirror.SameState(original, driver.Entities.Copies[driver.Car]);
        return at;
    }

    private static ulong ModelOfPlayerCar(BotWorker w, Target who) =>
        w.Driver.Entities.Copies.TryGetValue(w.Driver.Repeated, out EntityClient.Copy? car) ? car.ModelHash
        : RageHashHelper.TryParseVehicleModel(who.State?.VehicleModel, out ulong model) ? model : RageHashHelper.KnownVehicleModels[0];
}
