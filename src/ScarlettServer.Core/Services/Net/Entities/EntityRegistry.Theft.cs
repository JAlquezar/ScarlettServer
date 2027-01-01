namespace ScarlettServer.Services.Net;

/// <summary>One player takes the car of another one: the wheel changes hands at once, and the game of its driver takes them out.</summary>
public sealed partial class EntityRegistry
{
    public bool AllowCarTheft { get; set; } = true;

    /// <returns>Null when the wheel is theirs now, otherwise why not.</returns>
    private string? Steal(Entity e, Peer p, long nowMs, EntityOutboundBatch batch)
    {
        if (!AllowCarTheft) return "off";
        if (e.Kind != Snet2EntityKind.Vehicle || !e.Ready.Contains(p.Id) || p.SeatNetId != 0) return "not beside it";
        if (!e.Players.TryGetValue(0, out string? driver) || Same(driver, p.Id) || !_peers.TryGetValue(driver, out Peer? robbed)) return "nobody drives it";
        if (Distance(e, p) > _opt.InteractReachMeters) return "too far";
        if (Math.Sqrt(e.VelX * e.VelX + e.VelY * e.VelY) > _opt.StealMostSpeed) return "too fast";
        if (nowMs - e.OwnerSinceMs < _opt.TransferCooldownMs || HeldFor(e, nowMs)) return "too soon";
        if (!PvpAllowed || MayHurt?.Invoke(p.Id, driver) == false) return "no pvp";

        LeaveSeat(robbed);
        (e.Thief, e.Robbed, e.StolenMs, e.LastDriver) = (p.Id, robbed.Id, nowMs, p.Id);
        SetOwner(e, p.Id, Snet2OwnerTransferReason.Stolen, nowMs, batch);
        return null;
    }

    /// <summary>A thief who left the server keeps nothing.</summary>
    private bool HeldFor(Entity e, long nowMs) => e.Thief.Length > 0 && nowMs - e.StolenMs < _opt.StealHoldMs && _peers.ContainsKey(e.Thief);

    /// <summary>
    /// Nobody else sits down while the thief gets in. The game of whoever drove goes on saying for a moment that they are at the
    /// wheel, because getting out takes a while: a "no" would send them to another seat of the same car.
    /// </summary>
    private bool KeptForThief(Entity e, Peer p, int seat, long nowMs, EntityOutboundBatch batch)
    {
        if (seat != 0 || !HeldFor(e, nowMs) || Same(e.Thief, p.Id)) return false;
        if (!Same(e.Robbed, p.Id) || nowMs - e.StolenMs >= _opt.GetOutMs) Deny(e, p, nowMs, batch);
        return true;
    }

    /// <summary>Somebody whose connection went silent keeps the wheel only until another player wants it.</summary>
    private void FreeSilentSeat(Entity e, int seat, long nowMs)
    {
        if (e.Players.TryGetValue(seat, out string? id) && _peers.TryGetValue(id, out Peer? there) && nowMs - there.HeardMs >= _opt.SeatSilentMs) LeaveSeat(there);
    }
}
