namespace ScarlettServer.Services.Net;

public sealed partial class EntityRegistry
{
    public EntityOutboundBatch HandleSnapshot(string senderPeerId, Snet2EntitySnapshot snapshot, long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            EntityRecord? entity = FindUnlocked(snapshot.NetId);
            if (entity is null || entity.ServerOwned)
            {
                NoteSnapshotDiscardUnlocked(3, "unknown-or-server-owned", snapshot);
                return batch;
            }
            if (!string.Equals(entity.OwnerPeerId, senderPeerId, StringComparison.OrdinalIgnoreCase))
            {
                NoteSnapshotDiscardUnlocked(0, "not-owner", snapshot);
                return batch;
            }
            if (snapshot.OwnerEpoch != entity.OwnerEpoch)
            {
                NoteSnapshotDiscardUnlocked(1, "owner-epoch", snapshot);
                return batch;
            }
            if (snapshot.Sequence <= entity.LastSequence)
            {
                NoteSnapshotDiscardUnlocked(2, "sequence", snapshot);
                return batch;
            }
            if (!IsFinitePosition(snapshot.X, snapshot.Y, snapshot.Z))
            {
                NoteSnapshotDiscardUnlocked(3, "invalid-position", snapshot);
                return batch;
            }
            if (snapshot.SeatOccupants is { Length: > MaxSeatsPerEntity })
            {
                NoteSnapshotDiscardUnlocked(3, "seat-limit", snapshot);
                return batch;
            }
            if (snapshot.Metadata is { Length: > MaxMetadataBytes })
            {
                NoteSnapshotDiscardUnlocked(3, "metadata-limit", snapshot);
                return batch;
            }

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
            {
                NoteSnapshotDiscardUnlocked(3, "invalid-seat-count", snapshot);
                return batch;
            }
            uint proposedLinked = snapshot.LinkedNetId;
            if (proposedLinked == entity.NetId)
            {
                NoteSnapshotDiscardUnlocked(3, "self-parent", snapshot);
                LogEventUnlocked(
                    $"ENTITY_REJECT reason=self-parent net=0x{snapshot.NetId:x8} owner={entity.OwnerPeerId} epoch={entity.OwnerEpoch}");
                return batch;
            }
            if (!ValidateRelationshipsUnlocked(entity.NetId, proposedSeats, proposedLinked, out _))
            {
                NoteSnapshotDiscardUnlocked(3, "cycle-or-parent", snapshot);
                LogEventUnlocked(
                    $"ENTITY_REJECT reason=cycle-or-parent net=0x{snapshot.NetId:x8} owner={entity.OwnerPeerId} epoch={entity.OwnerEpoch}");
                return batch;
            }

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
