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
    /// <summary>What the option of the server uses. It writes to the log and has no way to act on a player: what is done about it is of the host.</summary>
    public AntiCheatRecorder Recorder { get; set; } = new();
    private volatile bool _recording;
    public event Action<AntiCheatRecord>? Suspicious;

    /// <summary>Takes effect at once, also with players inside.</summary>
    public bool Recording
    {
        get => _recording;
        set
        {
            if (_recording == value) return;
            Recorder.Clear();
            _recording = value;
        }
    }

    /// <summary>The server sends a player somewhere, so arriving there is not suspicious.</summary>
    public void ExpectTeleport(string playerId, double x, double y, double z, string reason)
    {
        AntiCheat.RegisterServerTeleport(playerId, x, y, z, reason);
        if (_recording) Recorder.ExpectTeleport(playerId, x, y, z, Environment.TickCount64);
    }

    /// <summary>A place where the menu of the client may take this player back to.</summary>
    public void RememberPlace(string playerId, double x, double y, double z, bool reported)
    {
        if (_recording) Recorder.RememberPlace(playerId, x, y, z, reported);
    }

    private void Note(IReadOnlyList<AntiCheatRecord> records)
    {
        foreach (AntiCheatRecord r in records)
        {
            Line?.Invoke(r.ToString());
            Suspicious?.Invoke(r);
        }
    }

    private void RecordMovement(PeerEntry sender, double x, double y, double z, bool inVehicle, double speed, int health)
    {
        // A bot appears next to somebody whenever it is told to.
        if (_recording && !BotSimulatorService.IsBotId(sender.PlayerId))
            Note(Recorder.OnMovement(sender.PlayerId, sender.BucketId, x, y, z, inVehicle, speed, health, Environment.TickCount64));
    }

    private void RecordLegacySyncSecurity(PeerEntry sender, string[] parts, double x, double y, double z, string vehicle, int seat, uint vehNetId)
    {
        int health = 200;
        if (parts.Length >= 21 && int.TryParse(parts[20], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hp))
        {
            int ar = parts.Length >= 26 && int.TryParse(parts[25], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedAr) ? parsedAr : 0;
            AntiCheat.ObserveHealth(sender.PlayerId, hp, ar);
            health = hp;
        }
        RecordMovement(sender, x, y, z, seat >= 0 || vehNetId != 0, 0, health);
        MovementCheckResult res = AntiCheat.EvaluateMovement(sender.PlayerId, x, y, z, vehNetId, seat, vehicle);
        if (!res.Accepted)
            Line?.Invoke($"[anticheat] {sender.PlayerId}: {res.Reason} ({res.ObservedSpeedMps:0.0}/{res.LimitMps:0.0} m/s, strike #{res.Strikes})");

        LagComp.RecordPose(sender.PlayerId, x, y, z, sender.BucketId, Environment.TickCount64);
    }

    private void RecordSnet2MovementSecurity(PeerEntry sender, Snet2MovementNode mv)
    {
        AntiCheat.ObserveHealth(sender.PlayerId, mv.Health, mv.Armour);
        RecordMovement(sender, mv.X, mv.Y, mv.Z, mv.Seat >= 0 || mv.VehNetId != 0,
            Math.Sqrt(mv.VelX * mv.VelX + mv.VelY * mv.VelY + mv.VelZ * mv.VelZ), mv.Health);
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
            const double maxMeters = 260.0;
            if (!LagComp.ValidateHitRange(attackerId, victimId, Environment.TickCount64, rttMs, maxMeters, out double meters))
            {
                if (_recording && meters > maxMeters) Note(Recorder.OnFarHit(attackerId, victimId, meters, maxMeters, Environment.TickCount64));
                return false;
            }
        }
        else if (sender is { HasPos: true } && victim is { HasPos: true } && DistanceSq(sender, victim) > 250.0 * 250.0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(victimId))
        {
            if (_recording) Recorder.OnDeliveredHit(victimId, damage, Environment.TickCount64);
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

        bool valid = AntiCheat.CanApplyVehicleDamage(
            sender.PlayerId, sender.X, sender.Y, sender.Z, sender.BucketId,
            vd.VehNetId, trackedOwner.BucketId, trackedOwner.X, trackedOwner.Y, trackedOwner.Z, true);
        if (!valid && _recording && sender.BucketId == trackedOwner.BucketId)
            Note(Recorder.OnFarHit(sender.PlayerId, $"0x{vd.VehNetId:x8}", Math.Sqrt(DistanceSq(sender, trackedOwner)), AntiCheat.Policy.ParkedObserverProtectMeters + 40, Environment.TickCount64));
        return valid;
    }
}
