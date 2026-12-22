using System.Globalization;

namespace ScarlettServer.Services;

/// <summary>Movement of the bots without the entity registry.</summary>
public sealed partial class BotSimulatorService
{
    private static string BuildNextTickPacket(
        BotWorker w,
        ServerApiHost apiHost,
        ref double angle,
        ref long nextDuelShotMs,
        long tick)
    {
        (double ax, double ay, double az, string targetId, EntitySyncState? human) = ResolveAnchor(apiHost);
        w.FollowingPlayerId = targetId;

        double radius = w.Behavior is BotBehavior.DriveVehicle or BotBehavior.PickupDriver
            ? Math.Max(12.0, w.OrbitRadius)
            : w.OrbitRadius;

        double x = ax, y = ay, z = az, hdg = 0, vx = 0, vy = 0;
        int seat = -1;
        uint vehNetId = 0;
        string vehHex = "0x0";
        long nowMs = Environment.TickCount64;

        if (w.Behavior == BotBehavior.RidePlayerVehicle && human is { VehicleNetId: > 0 } && !string.IsNullOrWhiteSpace(human.VehicleModel))
        {
            seat = w.SeatPreference;
            vehNetId = human.VehicleNetId;
            vehHex = RageHashHelper.ResolveVehicleHex(human.VehicleModel);
            hdg = human.Heading;
        }
        else if (w.Behavior == BotBehavior.PickupDriver)
        {
            vehHex = RageHashHelper.ResolveVehicleHex(w.VehicleId);
            vehNetId = w.OwnVehicleNetId;
            seat = 0;
            bool humanBoarded = human is not null && human.VehicleNetId == vehNetId;
            if (humanBoarded)
            {
                angle = (angle + Math.Max(0.014, w.AngularStep)) % (Math.PI * 2.0);
                double cruiseR = Math.Max(26.0, radius);
                x = ax + Math.Cos(angle) * cruiseR;
                y = ay + Math.Sin(angle) * cruiseR;
                vx = -Math.Sin(angle) * 14.0;
                vy = Math.Cos(angle) * 14.0;
                hdg = Math.Atan2(-vx, vy);
                if (hdg < 0) hdg += Math.PI * 2.0;
            }
            else
            {
                x = ax + Math.Max(7.0, w.OrbitRadius + 2.0);
                y = ay + (w.SlotIndex - 1) * 4.0;
                hdg = Math.PI * 0.5;
            }
        }
        else
        {
            angle = (angle + w.AngularStep) % (Math.PI * 2.0);
            x = ax + Math.Cos(angle) * radius;
            y = ay + Math.Sin(angle) * radius;
            double speedMul = w.Behavior == BotBehavior.DriveVehicle ? 16.0 : 3.2;
            vx = -Math.Sin(angle) * speedMul;
            vy = Math.Cos(angle) * speedMul;
            hdg = Math.Atan2(-vx, vy);
            if (hdg < 0) hdg += Math.PI * 2.0;
            if (w.Behavior == BotBehavior.DriveVehicle)
            {
                seat = 0;
                vehHex = RageHashHelper.ResolveVehicleHex(w.VehicleId);
                vehNetId = w.OwnVehicleNetId;
            }
        }

        if (w.Behavior == BotBehavior.CombatDuel && !w.IsDowned && human is not null && nowMs >= nextDuelShotMs)
        {
            nextDuelShotMs = nowMs + 2600;
            w.ShootUntilTickMs = nowMs + 420;
            w.PendingControlPacket ??= $"HIT:{w.BotId}|{human.PlayerId}|{RageHashHelper.ResolveWeaponHex(w.WeaponId)}|10";
        }

        w.ActiveSeat = seat;
        w.ActiveVehNetId = vehNetId;
        w.LastCoordsSummary = string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", x, y, z);

        int hp = w.IsDowned ? 0 : 200;
        bool shooting = !w.IsDowned && nowMs <= w.ShootUntilTickMs;
        return RageHashHelper.BuildSyncV3Packet(
            w.BotId, x, y, z, hdg, vehHex, w.ModelHashHex, w.Name,
            tick * 50, vx, vy, seat, vehNetId,
            RageHashHelper.ResolveWeaponHex(w.WeaponId), hp, shooting, 50);
    }

    private static EntitySyncState? FindTargetHuman(ServerApiHost apiHost) =>
        apiHost.WorldSync.GetSnapshot().Entities.FirstOrDefault(
            e => !e.PlayerId.StartsWith("scarlett-bot-", StringComparison.OrdinalIgnoreCase));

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
