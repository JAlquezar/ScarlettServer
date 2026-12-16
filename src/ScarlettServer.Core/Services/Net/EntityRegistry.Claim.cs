namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    private string? DriverSeatClaimDenyReasonUnlocked(
        EntityRecord entity, string requesterId, long nowMs)
    {
        if (entity.Origin == Snet2EntityOrigin.Player &&
            !string.IsNullOrWhiteSpace(entity.OwnerPeerId) &&
            !string.Equals(entity.OwnerPeerId, requesterId, StringComparison.OrdinalIgnoreCase) &&
            _peerSeats.TryGetValue(entity.OwnerPeerId, out PeerSeat ownerSeat) &&
            ownerSeat.NetId == entity.NetId && ownerSeat.Seat == 0)
            return "driver-occupied";
        if (entity.LastDriverClaimMs != 0 &&
            nowMs - entity.LastDriverClaimMs < 500 &&
            !string.Equals(entity.LastDriverClaimPeer, requesterId, StringComparison.OrdinalIgnoreCase))
            return "claim-cooldown";
        return null;
    }
}
