namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    public EntityOutboundBatch HandleSnapshot(string senderPeerId, Snet2EntitySnapshot snapshot, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            EntityRecord? entity = FindUnlocked(snapshot.NetId);
            if (entity is null || entity.ServerOwned) return batch;
            if (!string.Equals(entity.OwnerPeerId, senderPeerId, StringComparison.OrdinalIgnoreCase)) return batch;
            if (snapshot.OwnerEpoch != entity.OwnerEpoch) return batch;
            if (snapshot.Sequence <= entity.LastSequence) return batch;
            if (!IsFinitePosition(snapshot.X, snapshot.Y, snapshot.Z)) return batch;
            if (snapshot.SeatOccupants is { Length: > MaxSeatsPerEntity }) return batch;
            if (snapshot.Metadata is { Length: > MaxMetadataBytes }) return batch;

            List<Snet2SeatOccupant> proposedSeats;
            if (snapshot.SeatOccupants is null)
            {
                proposedSeats = CloneSeats(entity.Seats);
            }
            else
            {
                // The owning client knows native entity occupants, while peer seats are
                // authoritative through NodeMovement. Preserve peer seats that the owner
                // cannot address by string id, without allowing two occupants on one seat.
                proposedSeats = CloneSeats(snapshot.SeatOccupants);
                foreach (Snet2SeatOccupant oldPeer in entity.Seats)
                {
                    if (oldPeer.OccupantKind != 2) continue;
                    if (proposedSeats.Any(s => s.Seat == oldPeer.Seat)) continue;
                    proposedSeats.Add(oldPeer);
                }
            }
            if (snapshot.SeatOccupants is not null && !IsValidSeatCount(snapshot.SeatOccupants.Length))
                return batch;
            uint proposedLinked = snapshot.LinkedNetId;
            if (proposedLinked == entity.NetId) return batch;
            if (!ValidateRelationshipsUnlocked(entity.NetId, proposedSeats, proposedLinked, out _))
                return batch;

            entity.X = snapshot.X;
            entity.Y = snapshot.Y;
            entity.Z = snapshot.Z;
            entity.YawRad = snapshot.YawRaw;
            entity.PitchDeg = snapshot.PitchDeg;
            entity.RollDeg = snapshot.RollDeg;
            entity.VelX = snapshot.VelX;
            entity.VelY = snapshot.VelY;
            entity.VelZ = snapshot.VelZ;
            entity.Health = snapshot.Health;
            entity.StateFlags = snapshot.StateFlags;
            entity.Scenario = snapshot.Scenario;
            entity.Steer = snapshot.Steer;
            entity.FwdSpeed = snapshot.FwdSpeed;
            entity.LinkedNetId = proposedLinked;
            entity.Seats = proposedSeats;
            if (snapshot.Metadata is not null) entity.Metadata = CloneBytes(snapshot.Metadata);
            if (snapshot.Damage is not null) entity.Damage = snapshot.Damage;
            entity.LastSequence = snapshot.Sequence;
            entity.LastUpdateMs = nowMs;
            entity.OwnerOutOfRangeSinceMs = 0;

            AlignGroupOwnershipUnlocked(
                entity.NetId, batch, nowMs, Snet2OwnerTransferReason.Claim);

            byte[] payload = Snet2EntityCodecs.EncodeEntitySnapshot(snapshot);
            foreach (string peerId in entity.InScopePeers)
            {
                if (string.Equals(peerId, senderPeerId, StringComparison.OrdinalIgnoreCase)) continue;
                Add(batch, peerId, Snet2Tag.EntitySnapshot, payload, reliable: false);
            }
        }
        return batch;
    }

    public EntityOutboundBatch UpdatePeerSeat(
        string peerId, uint netId, int seat, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(peerId)) return batch;
            RemovePeerFromSeatsUnlocked(peerId);
            if (netId != 0 && seat >= 0 && _entities.TryGetValue(netId, out EntityRecord? entity))
            {
                entity.Seats.RemoveAll(s =>
                    s.OccupantKind == 2 && string.Equals(s.PeerId, peerId, StringComparison.OrdinalIgnoreCase));
                entity.Seats.RemoveAll(s => s.Seat == seat);
                entity.Seats.Add(new Snet2SeatOccupant
                {
                    Seat = (sbyte)seat,
                    OccupantKind = 2,
                    PeerId = peerId,
                });
                entity.LastUpdateMs = nowMs;
                _peerSeats[peerId] = new PeerSeat(netId, seat);
            }
            else
            {
                _peerSeats.Remove(peerId);
            }
        }
        return batch;
    }

    private void RemovePeerFromSeatsUnlocked(string peerId)
    {
        foreach (EntityRecord entity in _entities.Values)
        {
            entity.Seats.RemoveAll(s =>
                s.OccupantKind == 2 && string.Equals(s.PeerId, peerId, StringComparison.OrdinalIgnoreCase));
        }
    }
}
