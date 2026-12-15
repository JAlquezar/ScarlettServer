using System.Globalization;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    public AntiCheatService AntiCheat { get; } = new();
    public LagCompensationService LagComp { get; } = new();

    private void RecordLegacySyncSecurity(PeerEntry sender, string[] parts, double x, double y, double z, string vehicle, int seat, uint vehNetId)
    {
        if (parts.Length >= 21 && int.TryParse(parts[20], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp))
        {
            int ar = parts.Length >= 26 && int.TryParse(parts[25], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedAr) ? parsedAr : 0;
            AntiCheat.ObserveHealth(sender.PlayerId, hp, ar);
        }
        MovementCheckResult res = AntiCheat.EvaluateMovement(sender.PlayerId, x, y, z, vehNetId, seat, vehicle);
        if (!res.Accepted)
            Line?.Invoke($"[anticheat] {sender.PlayerId}: {res.Reason} ({res.ObservedSpeedMps:0.0}/{res.LimitMps:0.0} m/s, strike #{res.Strikes})");

        LagComp.RecordPose(sender.PlayerId, x, y, z, sender.BucketId, Environment.TickCount64);
    }

    private void RecordSnet2MovementSecurity(PeerEntry sender, Snet2MovementNode mv)
    {
        AntiCheat.ObserveHealth(sender.PlayerId, mv.Health, mv.Armour);
        string vehName = mv.VehModel != 0 ? $"{mv.VehModel:x}" : "";
        bool isAir = (mv.VehFlags & 0x80u) != 0;
        MovementCheckResult res = AntiCheat.EvaluateMovement(
            sender.PlayerId, mv.X, mv.Y, mv.Z, mv.VehNetId, mv.Seat, vehName, isAir);
        if (!res.Accepted)
            Line?.Invoke($"[anticheat] {sender.PlayerId}: {res.Reason} ({res.ObservedSpeedMps:0.0}/{res.LimitMps:0.0} m/s, strike #{res.Strikes})");

        LagComp.RecordPose(sender.PlayerId, mv.X, mv.Y, mv.Z, sender.BucketId, Environment.TickCount64);
    }

    private bool ValidateHitWithLagCompensation(PeerEntry? sender, PeerEntry? victim, string attackerId, string victimId, int damage)
    {
        int rttMs = 0;
        if (sender is not null && _snet2 is not null &&
            _snet2.TryGetSessionByPlayerId(sender.PlayerId, out Snet2ServerSession? sess) && sess is not null)
        {
            rttMs = Math.Clamp((int)Math.Round(sess.Lane0.SrttMs), 0, 700);
        }

        if (!string.IsNullOrWhiteSpace(attackerId) && !string.IsNullOrWhiteSpace(victimId))
        {
            if (!LagComp.ValidateHitRange(attackerId, victimId, Environment.TickCount64, rttMs, 260.0, out _))
                return false;
        }
        else if (sender is { HasPos: true } && victim is { HasPos: true } && DistanceSq(sender, victim) > 250.0 * 250.0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(victimId))
        {
            if (AntiCheat.RecordValidatedHit(victimId, damage))
                Line?.Invoke($"[anticheat] {victimId}: godmode_suspect after absorbing damage={damage}");
        }
        return true;
    }

    private bool ValidateSnet2VehicleDamage(PeerEntry sender, Snet2VehicleDamageNode vd)
    {
        if (vd.VehNetId == 0) return true;
        PeerEntry? trackedOwner = _peers.Values.FirstOrDefault(p => p.HasPos && p.VehicleNetId == vd.VehNetId);
        if (trackedOwner is null)
            return true;

        return AntiCheat.CanApplyVehicleDamage(
            sender.PlayerId, sender.X, sender.Y, sender.Z, sender.BucketId,
            vd.VehNetId, trackedOwner.BucketId, trackedOwner.X, trackedOwner.Y, trackedOwner.Z, true);
    }
}
