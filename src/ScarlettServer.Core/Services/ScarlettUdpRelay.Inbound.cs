using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Text messages from an authenticated player. The server fills in who sends them;
/// whatever identity the client wrote is discarded.
/// </summary>
public sealed partial class ScarlettUdpRelay
{
    private static readonly TimeSpan KillCreditWindow = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The game stops running scripts a few seconds after a death. A later revive arrives with the player
    /// already on the way to the hospital, so it is refused instead of being lost. Only with the entity registry on.
    /// </summary>
    public static readonly TimeSpan ReviveWindow = TimeSpan.FromSeconds(4);

    private async Task DispatchPeerTextAsync(UdpClient udp, PeerEntry sender, byte[] datagram, CancellationToken ct)
    {
        if (!IsControlPacket(datagram, out string kind, out string raw))
            return;

        sender.LastSeenUtc = DateTimeOffset.UtcNow;
        if (kind == "PING")
        {
            await DeliverPeerDatagramAsync(udp, sender, Encoding.UTF8.GetBytes($"PONG:{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"), ct);
            return;
        }
        if (!TryStampSender(kind, raw, sender, out string payload))
            return;

        byte[] wire = Encoding.UTF8.GetBytes($"{kind}:{payload}");
        switch (kind)
        {
            case "SYNC":
                if (HandleSyncPacket(sender, payload)) await ForwardSyncWithScopeAsync(udp, sender, wire, ct);
                break;
            case "SHOT": await ForwardShotWithinScopeAsync(udp, sender, wire, ct); break;
            case "HIT": await HandleHitPacketAsync(udp, sender, payload, ct); break;
            case "REVIVE": await HandleRevivePacketAsync(udp, sender, payload, ct); break;
            case "VOICE": await HandleVoicePacketAsync(udp, sender, payload, wire, ct); break;
            case "AMB_VEH" or "AMB_PED" or "AMB_HIT" or "AMB_CLAIM" or "VEHDMG":
                await HandleAmbientOrDamagePacketAsync(udp, sender, kind, payload, wire, ct);
                break;
            case "VEH_LOOK": await HandleVehLookPacketAsync(udp, sender, payload, wire, ct); break;
            case "OUTFIT":
                CacheOutfitPacket(payload, wire);
                await ForwardToOtherPeersAsync(udp, sender, wire, ct);
                break;
            case "CHAT":
                HandleChat(sender, payload, echo: false);
                break;
        }
    }

    /// <summary>Rewrites the sender fields. False means the client may not send this message.</summary>
    private static bool TryStampSender(string kind, string raw, PeerEntry sender, out string payload)
    {
        payload = "";
        int sep = raw.IndexOf('|');
        // Kills and server notices are decided here, never announced by a client.
        if (sep < 0 || kind is "EVENT" or "HELLO" || string.IsNullOrEmpty(sender.PlayerId))
            return false;

        string rest = raw[(sep + 1)..];
        if (kind == "CHAT")
        {
            payload = rest;
            return true;
        }
        if (kind == "SYNC")
        {
            string[] parts = raw.Split('|');
            parts[0] = sender.PlayerId;
            if (parts.Length > 7) parts[7] = sender.DisplayName;
            payload = string.Join('|', parts);
            return true;
        }
        payload = $"{sender.PlayerId}|{rest}";
        return true;
    }

    private bool HandleSyncPacket(PeerEntry sender, string payload)
    {
        string[] parts = payload.Split('|');
        if (parts.Length < 4
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z)
            || !IsSanePosition(x, y, z))
        {
            return false;
        }

        double heading = parts.Length >= 5 && double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double h) && double.IsFinite(h) ? h : 0;
        string vehicle = parts.Length >= 6 ? parts[5] : "";
        (int seat, uint vehNetId) = WorldSyncService.ParseSeatAndNetId(parts);
        sender.X = x; sender.Y = y; sender.Z = z; sender.Heading = heading;
        sender.HasPos = true;
        sender.Seat = seat;
        sender.VehicleNetId = vehNetId;
        RecordLegacySyncSecurity(sender, parts, x, y, z, vehicle, seat, vehNetId);
        _worldSync?.UpsertEntityState(sender.PlayerId, x, y, z, heading, vehicle, 0, seat, vehNetId);
        if (parts.Length >= 21 && int.TryParse(parts[20], NumberStyles.Integer, CultureInfo.InvariantCulture, out int health))
            ObserveLife(sender, health);
        TrackEntityPeer(sender);
        return true;
    }

    private static bool IsSanePosition(double x, double y, double z) =>
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z)
        && Math.Abs(x) <= 100_000 && Math.Abs(y) <= 100_000 && Math.Abs(z) <= 20_000;

    /// <summary>Credits a kill when a player the server saw being hit goes from alive to dead.</summary>
    private void ObserveLife(PeerEntry peer, int health)
    {
        bool alive = health > 0;
        bool died = peer.IsAlive && !alive;
        peer.IsAlive = alive;
        peer.Health = Math.Max(0, health);
        if (alive) peer.DiedAtMs = 0;
        if (!died) return;
        peer.DiedAtMs = Environment.TickCount64;

        string killer = peer.LastAttackerName;
        peer.LastAttackerName = "";
        bool known = killer.Length > 0 && DateTimeOffset.UtcNow - peer.LastHitUtc <= KillCreditWindow;
        _scripts?.PlayerDied(peer.PlayerId, known ? peer.LastAttackerId : null);
        if (!known || _worldSync is null) return;
        if (!_worldSync.RecordKill(killer, peer.DisplayName)) return;
        Line?.Invoke($"[event] kill {killer} {peer.DisplayName}");
        BroadcastRaw($"EVENT:kill|{killer}|{peer.DisplayName}");
    }

    private async Task HandleHitPacketAsync(UdpClient udp, PeerEntry sender, string payload, CancellationToken ct)
    {
        if (!(_worldSync?.IsPvpAllowed ?? true)) return;
        string[] parts = payload.Split('|');
        bool readable = parts.Length >= 4 && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
        if (readable && _recording && !BotSimulatorService.IsBotId(sender.PlayerId) && FindPeerByPlayerId(parts[1]) is { } hit)
            Note(Recorder.OnHit(sender.PlayerId, hit.PlayerId, int.Parse(parts[3], CultureInfo.InvariantCulture), Environment.TickCount64));
        if (!ConsumeWindowQuota(ref sender.HitWindowStartUtc, ref sender.HitsInWindow, DateTimeOffset.UtcNow, 12) || !readable) return;
        int rawDmg = int.Parse(parts[3], CultureInfo.InvariantCulture);

        PeerEntry? victim = FindPeerByPlayerId(parts[1]);
        if (victim is null || IsHidden(sender.PlayerId) || ReferenceEquals(victim, sender) || victim.BucketId != sender.BucketId)
            return;
        if (Pvp?.MayHurt(sender.PlayerId, victim.PlayerId) == false) return;
        int damage = Math.Clamp(rawDmg, 1, 200);
        if (!ValidateHitWithLagCompensation(sender, victim, sender.PlayerId, victim.PlayerId, damage))
            return;

        (victim.LastAttackerName, victim.LastAttackerId) = (sender.DisplayName, sender.PlayerId);
        victim.LastHitUtc = DateTimeOffset.UtcNow;
        Pvp?.Hurt(sender.PlayerId);
        _scripts?.PlayerHurt(victim.PlayerId, sender.PlayerId);
        _pacer.Fight(sender.PlayerId, victim.PlayerId);
        string weapon = parts[2].Trim();
        // Where it went in, if the game of whoever shot knows. A game that does not look for it stops reading before.
        string where = parts.Length > 4 && ushort.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out ushort bone) && bone > 0 ? string.Create(CultureInfo.InvariantCulture, $"|{bone}") : "";
        await DeliverPeerDatagramAsync(udp, victim, Encoding.UTF8.GetBytes($"HIT:{sender.PlayerId}|{victim.PlayerId}|{weapon}|{damage}{where}"), ct);
        Line?.Invoke($"[hit] {sender.PlayerId} -> {victim.PlayerId} ({damage}, {weapon})");
    }

    private async Task HandleRevivePacketAsync(UdpClient udp, PeerEntry rescuer, string payload, CancellationToken ct)
    {
        string[] parts = payload.Split('|');
        PeerEntry? target = parts.Length < 2 ? null : FindPeerByPlayerId(parts[1]);
        if (target is null || ReferenceEquals(target, rescuer) || target.BucketId != rescuer.BucketId
            || !rescuer.HasPos || !target.HasPos || DistanceSq(rescuer, target) > 15.0 * 15.0)
            return;
        bool limited = Entities.Mode != Net.EntityAuthorityMode.Off;
        long sinceDeathMs = target.DiedAtMs == 0 ? -1 : Environment.TickCount64 - target.DiedAtMs;
        if (limited && (rescuer.DiedAtMs != 0 || sinceDeathMs < 0 || sinceDeathMs > ReviveWindow.TotalMilliseconds))
        {
            Line?.Invoke($"[revive] refused {rescuer.PlayerId} -> {target.PlayerId} (rescuerDead={rescuer.DiedAtMs != 0} afterMs={sinceDeathMs})");
            return;
        }

        await DeliverPeerDatagramAsync(udp, target, Encoding.UTF8.GetBytes($"REVIVE:{rescuer.PlayerId}|{target.PlayerId}"), ct, reliable: limited);
        Line?.Invoke($"[revive] {rescuer.PlayerId} -> {target.PlayerId} afterMs={sinceDeathMs}");
    }
}
