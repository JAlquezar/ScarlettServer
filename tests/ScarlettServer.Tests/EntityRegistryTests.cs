using System.Collections.Concurrent;
using ScarlettServer;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class EntityRegistryTests
{
    private static EntityPeerSample Peer(string id, double x = 0, double y = 0, double z = 0, int bucket = 0) =>
        new(id, bucket, x, y, z, true);

    private static EntityRegistry NewRegistry(
        int rate = 1000, int maxVehicles = 24, int maxPeds = 32,
        double scopeEnter = 400, double scopeExit = 450, double hysteresis = 0,
        int orphanTimeout = 90, int maxOrphan = 4,
        int vehicleRate = -1, int pedRate = -1, double hardScope = 0) =>
        new(new EntityRegistryOptions(
            AmbientMaxVehiclesPerArea: maxVehicles,
            AmbientMaxPedsPerArea: maxPeds,
            ScopeEnterMeters: scopeEnter,
            ScopeExitMeters: scopeExit,
            OwnerHysteresisSeconds: hysteresis,
            PlayerVehicleOrphanTimeoutSeconds: orphanTimeout,
            MaxOrphanPlayerVehiclesPerPeer: maxOrphan,
            SpawnRequestsPerSecondPerPeer: rate,
            VehicleSpawnRequestsPerSecondPerPeer: vehicleRate,
            PedSpawnRequestsPerSecondPerPeer: pedRate,
            HardScopeMeters: hardScope));

    private static Snet2EntitySpawnReq SpawnReq(
        uint requestId, Snet2EntityKind kind, Snet2EntityOrigin origin,
        double x = 0, double y = 0, double z = 0, ulong model = 0x100,
        byte[]? metadata = null, double health = 100) => new()
    {
        RequestId = requestId,
        Kind = kind,
        Origin = origin,
        ModelHash = model,
        X = x, Y = y, Z = z,
        HeadingRad = 0,
        Health = (int)health,
        Metadata = metadata ?? Array.Empty<byte>(),
    };

    private static Snet2SpawnPermit FindPermit(EntityOutboundBatch batch, uint requestId)
    {
        foreach (EntityOutboundMessage message in batch.Messages)
        {
            if (message.Tag != (byte)Snet2Tag.SpawnPermit) continue;
            if (Snet2EntityCodecs.TryDecodeSpawnPermit(message.Payload, out Snet2SpawnPermit permit) &&
                permit.RequestId == requestId)
                return permit;
        }
        throw new Xunit.Sdk.XunitException($"Spawn permit {requestId} not found");
    }

    private static (uint NetId, Snet2SpawnPermit Permit, EntityOutboundBatch Batch) Spawn(
        EntityRegistry registry, EntityPeerSample owner, long now,
        uint requestId, Snet2EntityKind kind, Snet2EntityOrigin origin,
        bool isHost = true, double x = 0, double y = 0, double z = 0)
    {
        var batch = registry.HandleSpawnRequest(
            owner, SpawnReq(requestId, kind, origin, x, y, z), isHost, now);
        Snet2SpawnPermit permit = FindPermit(batch, requestId);
        return (permit.NetId, permit, batch);
    }

    private static Snet2EntitySnapshot Snapshot(
        uint netId, uint ownerEpoch, uint sequence, double x = 0, double y = 0, double z = 0,
        uint linkedNetId = 0, Snet2SeatOccupant[]? seats = null) => new()
    {
        NetId = netId,
        OwnerEpoch = ownerEpoch,
        Sequence = sequence,
        X = x, Y = y, Z = z,
        Health = 100,
        LinkedNetId = linkedNetId,
        SeatOccupants = seats,
    };

    [Fact]
    public void SpawnPermit_EnforcesRateLimitAndRequestValidation()
    {
        EntityRegistry reg = NewRegistry(rate: 2, maxVehicles: 24);
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host], now);

        Assert.Equal(Snet2SpawnPermitResult.Granted,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(1, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), true, now), 1).Result);
        Assert.Equal(Snet2SpawnPermitResult.Granted,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(2, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), true, now), 2).Result);
        Assert.Equal(Snet2SpawnPermitResult.RateLimit,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(3, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), true, now), 3).Result);

        EntityRegistry validation = NewRegistry(rate: 1000);
        validation.Tick([host], now);
        Assert.Equal(Snet2SpawnPermitResult.Model,
            FindPermit(validation.HandleSpawnRequest(host, SpawnReq(4, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient, model: 0), true, now), 4).Result);
        Assert.Equal(Snet2SpawnPermitResult.Model,
            FindPermit(validation.HandleSpawnRequest(host, SpawnReq(5, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient, metadata: new byte[4097]), true, now), 5).Result);
        Assert.Equal(Snet2SpawnPermitResult.Model,
            FindPermit(validation.HandleSpawnRequest(host, SpawnReq(6, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient, x: double.NaN), true, now), 6).Result);
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner,
            FindPermit(validation.HandleSpawnRequest(host, SpawnReq(7, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), false, now), 7).Result);
    }

    [Fact]
    public void Snapshot_AntiReorderAndOwnerEpochGate_RejectOldOrDuplicateSequences()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample owner = Peer("owner");
        EntityPeerSample observer = Peer("observer", 10);
        long now = 1000;
        reg.Tick([owner, observer], now);
        var spawned = Spawn(reg, owner, now, 1, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);
        uint netId = spawned.NetId;
        Assert.Equal(1u, reg.TryGetEntity(netId, out EntityRegistryView v1) ? v1.OwnerEpoch : 0u);

        EntityOutboundBatch first = reg.HandleSnapshot(owner.PlayerId, Snapshot(netId, 1, 1), now);
        Assert.Contains(first.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot && m.PlayerId == observer.PlayerId);
        Assert.True(reg.TryGetEntity(netId, out EntityRegistryView after1));
        Assert.Equal(1u, after1.LastSequence);

        EntityOutboundBatch duplicate = reg.HandleSnapshot(owner.PlayerId, Snapshot(netId, 1, 1), now);
        Assert.DoesNotContain(duplicate.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot);
        EntityOutboundBatch older = reg.HandleSnapshot(owner.PlayerId, Snapshot(netId, 1, 0), now);
        Assert.DoesNotContain(older.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot);

        reg.UpdatePeerSeat(observer.PlayerId, netId, 0, now);
        EntityOutboundBatch claim = reg.HandleOwnerClaim(observer, new Snet2OwnerClaimReq
        {
            NetId = netId, RequestId = 2, Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now);
        Assert.Contains(claim.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer && m.PlayerId == observer.PlayerId);
        Assert.True(reg.TryGetEntity(netId, out EntityRegistryView afterClaim));
        Assert.Equal(observer.PlayerId, afterClaim.OwnerPeerId);

        EntityOutboundBatch newOwner = reg.HandleSnapshot(observer.PlayerId, Snapshot(netId, afterClaim.OwnerEpoch, 1), now);
        Assert.Contains(newOwner.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot && m.PlayerId == owner.PlayerId);
        EntityOutboundBatch oldOwner = reg.HandleSnapshot(owner.PlayerId, Snapshot(netId, 1, 3), now);
        Assert.DoesNotContain(oldOwner.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot);
    }

    [Fact]
    public void OwnerClaim_TransfersSeatPedAndTrailerWithParentAtomically()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample claimant = Peer("claimant", 5);
        long now = 1000;
        reg.Tick([host, claimant], now);
        var vehicle = Spawn(reg, host, now, 10, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        var ped = Spawn(reg, host, now, 11, Snet2EntityKind.Ped, Snet2EntityOrigin.Ambient);
        var trailer = Spawn(reg, host, now, 12, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);

        reg.HandleSnapshot(host.PlayerId, Snapshot(
            vehicle.NetId, 1, 1, seats:
            [new Snet2SeatOccupant { Seat = 1, OccupantKind = 1, EntityNetId = ped.NetId }]), now);
        reg.HandleSnapshot(host.PlayerId, Snapshot(
            trailer.NetId, 1, 1, linkedNetId: vehicle.NetId), now);
        Assert.True(reg.TryGetEntity(ped.NetId, out EntityRegistryView pedBefore));
        Assert.Equal(host.PlayerId, pedBefore.OwnerPeerId);

        reg.UpdatePeerSeat(claimant.PlayerId, vehicle.NetId, 0, now);
        EntityOutboundBatch claim = reg.HandleOwnerClaim(claimant, new Snet2OwnerClaimReq
        {
            NetId = vehicle.NetId, RequestId = 20, Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now);

        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView vehicleView));
        Assert.True(reg.TryGetEntity(ped.NetId, out EntityRegistryView pedView));
        Assert.True(reg.TryGetEntity(trailer.NetId, out EntityRegistryView trailerView));
        Assert.Equal(claimant.PlayerId, vehicleView.OwnerPeerId);
        Assert.Equal(claimant.PlayerId, pedView.OwnerPeerId);
        Assert.Equal(claimant.PlayerId, trailerView.OwnerPeerId);
        Assert.Equal(Snet2EntityOrigin.Player, vehicleView.Origin);
        Assert.Equal(Snet2EntityOrigin.Player, pedView.Origin);
        Assert.Contains(claim.Messages, m =>
            m.Tag == (byte)Snet2Tag.OwnerTransfer &&
            Snet2EntityCodecs.TryDecodeOwnerTransfer(m.Payload, out Snet2OwnerTransfer t) &&
            t.NetId == trailer.NetId && t.OwnerPeerId == claimant.PlayerId);
    }

    [Fact]
    public void OwnerClaim_AttemptOneNearbyWithoutSeatPacket_IsAccepted()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample claimant = Peer("claimant", 5);
        long now = 1000;
        reg.Tick([host, claimant], now);
        var vehicle = Spawn(reg, host, now, 30, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);

        EntityOutboundBatch claim = reg.HandleOwnerClaim(claimant, new Snet2OwnerClaimReq
        {
            NetId = vehicle.NetId, RequestId = 31,
            Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now);

        Assert.Contains(claim.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView view));
        Assert.Equal(claimant.PlayerId, view.OwnerPeerId);
    }

    [Fact]
    public void OwnerClaim_DriverOccupiedIsRejectedWithoutTransfer()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample claimant = Peer("claimant", 5);
        long now = 1000;
        reg.Tick([host, claimant], now);
        var vehicle = Spawn(reg, host, now, 60, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);

        reg.UpdatePeerSeat(host.PlayerId, vehicle.NetId, 0, now);
        EntityOutboundBatch claim = reg.HandleOwnerClaim(claimant, new Snet2OwnerClaimReq
        {
            NetId = vehicle.NetId, RequestId = 61,
            Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now);

        Assert.DoesNotContain(claim.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView view));
        Assert.Equal(host.PlayerId, view.OwnerPeerId);
    }

    [Fact]
    public void OwnerClaim_DriverSeatCooldownBlocksRapidPingPong()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample claimant = Peer("claimant", 5);
        EntityPeerSample third = Peer("third", 5);
        long now = 1000;
        reg.Tick([host, claimant, third], now);
        var vehicle = Spawn(reg, host, now, 62, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);

        EntityOutboundBatch first = reg.HandleOwnerClaim(claimant, new Snet2OwnerClaimReq
        {
            NetId = vehicle.NetId, RequestId = 63,
            Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now);
        Assert.Contains(first.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);

        reg.Tick([host, claimant, third], now + 100);
        EntityOutboundBatch second = reg.HandleOwnerClaim(third, new Snet2OwnerClaimReq
        {
            NetId = vehicle.NetId, RequestId = 64,
            Reason = Snet2OwnerClaimReason.DriverSeat, RequestedSeat = 0,
        }, now + 100);
        Assert.DoesNotContain(second.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView view));
        Assert.Equal(claimant.PlayerId, view.OwnerPeerId);
    }

    [Fact]
    public void SpawnPermit_PerKindBudgetsDoNotStarvePeds()
    {
        EntityRegistry reg = NewRegistry(vehicleRate: 1, pedRate: 1);
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host], now);

        Assert.Equal(Snet2SpawnPermitResult.Granted,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(40, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), true, now), 40).Result);
        Assert.Equal(Snet2SpawnPermitResult.RateLimit,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(41, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient), true, now), 41).Result);
        Assert.Equal(Snet2SpawnPermitResult.Granted,
            FindPermit(reg.HandleSpawnRequest(host, SpawnReq(42, Snet2EntityKind.Ped, Snet2EntityOrigin.Ambient), true, now), 42).Result);
    }

    [Fact]
    public void ScopeExit_RespectsHardScopeRadius()
    {
        EntityRegistry reg = NewRegistry(scopeEnter: 400, scopeExit: 450, hardScope: 350);
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host, Peer("observer", 300)], now);
        var vehicle = Spawn(reg, host, now, 50, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        EntityOutboundBatch far = reg.Tick([host, Peer("observer", 360)], now + 100);
        Assert.Contains(far.Messages, m =>
            m.PlayerId == "observer" &&
            m.Tag == (byte)Snet2Tag.EntityDespawn &&
            Snet2EntityCodecs.TryDecodeEntityDespawn(m.Payload, out Snet2EntityDespawn d) &&
            d.NetId == vehicle.NetId && d.Reason == Snet2EntityDespawnReason.ScopeExit);
    }

    [Fact]
    public void Snapshot_DynamicSeatAndLinkedUpdate_AlignsChildOwnerImmediately()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample parentOwner = Peer("parentOwner");
        EntityPeerSample childOwner = Peer("childOwner", 5);
        long now = 1000;
        reg.Tick([parentOwner, childOwner], now);
        var parent = Spawn(reg, parentOwner, now, 70, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        var ped = Spawn(reg, childOwner, now, 71, Snet2EntityKind.Ped, Snet2EntityOrigin.Player, isHost: false);
        var trailer = Spawn(reg, childOwner, now, 72, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);

        EntityOutboundBatch seatUpdate = reg.HandleSnapshot(parentOwner.PlayerId, Snapshot(
            parent.NetId, 1, 1, seats:
            [new Snet2SeatOccupant { Seat = 1, OccupantKind = 1, EntityNetId = ped.NetId }]), now);
        Assert.Contains(seatUpdate.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(ped.NetId, out EntityRegistryView pedView));
        Assert.Equal(parentOwner.PlayerId, pedView.OwnerPeerId);

        EntityOutboundBatch linkUpdate = reg.HandleSnapshot(childOwner.PlayerId, Snapshot(
            trailer.NetId, 1, 1, linkedNetId: parent.NetId), now);
        Assert.Contains(linkUpdate.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(trailer.NetId, out EntityRegistryView trailerView));
        Assert.Equal(parentOwner.PlayerId, trailerView.OwnerPeerId);

        EntityOutboundBatch childClaim = reg.HandleOwnerClaim(childOwner, new Snet2OwnerClaimReq
        {
            NetId = ped.NetId, RequestId = 73, Reason = Snet2OwnerClaimReason.Interaction, RequestedSeat = -1,
        }, now);
        Assert.DoesNotContain(childClaim.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
    }

    [Fact]
    public void Snapshot_PreservesPeerSeatsWhenOwnerOnlySendsEntitySeats()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample observer = Peer("observer", 5);
        long now = 1000;
        reg.Tick([host, observer], now);
        var vehicle = Spawn(reg, host, now, 74, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        reg.UpdatePeerSeat(observer.PlayerId, vehicle.NetId, 1, now);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView before));
        Assert.Contains(before.Seats, s => s.OccupantKind == 2 && s.PeerId == observer.PlayerId);

        reg.HandleSnapshot(host.PlayerId, Snapshot(vehicle.NetId, 1, 1, seats: []), now);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView after));
        Assert.Contains(after.Seats, s => s.OccupantKind == 2 && s.PeerId == observer.PlayerId);
    }

    [Fact]
    public void Snapshot_RejectsOwnershipCyclesAndSelfLinks()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host], now);
        var a = Spawn(reg, host, now, 30, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        var b = Spawn(reg, host, now, 31, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);

        reg.HandleSnapshot(host.PlayerId, Snapshot(a.NetId, 1, 1, linkedNetId: b.NetId), now);
        Assert.True(reg.TryGetEntity(a.NetId, out EntityRegistryView aView));
        Assert.Equal(b.NetId, aView.LinkedNetId);

        EntityOutboundBatch cycle = reg.HandleSnapshot(host.PlayerId, Snapshot(b.NetId, 1, 1, linkedNetId: a.NetId), now);
        Assert.DoesNotContain(cycle.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(b.NetId, out EntityRegistryView bView));
        Assert.Equal(0u, bView.LinkedNetId);

        EntityOutboundBatch self = reg.HandleSnapshot(host.PlayerId, Snapshot(a.NetId, 1, 2, linkedNetId: a.NetId), now);
        Assert.DoesNotContain(self.Messages, m => m.Tag == (byte)Snet2Tag.OwnerTransfer);
        Assert.True(reg.TryGetEntity(a.NetId, out EntityRegistryView aStill));
        Assert.Equal(b.NetId, aStill.LinkedNetId);
    }

    [Fact]
    public void Snapshot_RejectsNineSeats_AndInvalidSpawnMetadata()
    {
        EntityRegistry reg = NewRegistry(rate: 1000);
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host], now);
        var vehicle = Spawn(reg, host, now, 80, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        var nine = new Snet2SeatOccupant[9];
        for (int i = 0; i < nine.Length; i++)
            nine[i] = new Snet2SeatOccupant { Seat = (sbyte)i, OccupantKind = 2, PeerId = "p" + i };
        EntityOutboundBatch rejected = reg.HandleSnapshot(
            host.PlayerId, Snapshot(vehicle.NetId, 1, 1, seats: nine), now);
        Assert.DoesNotContain(rejected.Messages, m => m.Tag == (byte)Snet2Tag.EntitySnapshot);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView view));
        Assert.Equal(0u, view.LastSequence);

        EntityRegistry invalid = NewRegistry(rate: 1000);
        invalid.Tick([host], now);
        Snet2SpawnPermit badMeta = FindPermit(
            invalid.HandleSpawnRequest(host,
                SpawnReq(81, Snet2EntityKind.Ped, Snet2EntityOrigin.Ambient, metadata: new byte[4097]),
                true, now), 81);
        Assert.Equal(Snet2SpawnPermitResult.Model, badMeta.Result);
    }

    [Fact]
    public void PeerDisconnect_ClearsSeatBeforeOwnerMigration_AndTransfersOwnership()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample owner = Peer("owner");
        EntityPeerSample observer = Peer("observer", 10);
        long now = 1000;
        reg.Tick([owner, observer], now);
        var vehicle = Spawn(reg, owner, now, 40, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        reg.UpdatePeerSeat(observer.PlayerId, vehicle.NetId, 1, now);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView withObserver));
        Assert.Contains(withObserver.Seats, s => s.OccupantKind == 2 && s.PeerId == observer.PlayerId);

        reg.RemovePeer(observer.PlayerId, now);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView afterObserver));
        Assert.DoesNotContain(afterObserver.Seats, s => s.OccupantKind == 2 && s.PeerId == observer.PlayerId);

        reg.RemovePeer(owner.PlayerId, now);
        // Ambient with no owner and no remaining client in scope is removed.
        Assert.False(reg.TryGetEntity(vehicle.NetId, out _));
    }

    [Fact]
    public void OwnerDisconnect_TransfersAmbientRootToClosestPeer()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample owner = Peer("owner");
        EntityPeerSample near = Peer("near", 10);
        EntityPeerSample far = Peer("far", 50);
        long now = 1000;
        reg.Tick([owner, near, far], now);
        var vehicle = Spawn(reg, owner, now, 45, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);

        reg.RemovePeer(owner.PlayerId, now);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView after));
        Assert.Equal(near.PlayerId, after.OwnerPeerId);
        Assert.Equal(near.PlayerId, after.LastOwnerPeerId);
    }

    [Fact]
    public void PlayerVehicleOrphans_AreDeletedAfterTtl_AndCappedPerPeer()
    {
        EntityRegistry reg = NewRegistry(orphanTimeout: 1, maxOrphan: 2);
        EntityPeerSample owner = Peer("owner");
        long now = 1000;
        reg.Tick([owner], now);
        var one = Spawn(reg, owner, now, 50, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);
        var two = Spawn(reg, owner, now + 1, 51, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);
        var three = Spawn(reg, owner, now + 2, 52, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Player, isHost: false);
        reg.RemovePeer(owner.PlayerId, now + 10);
        Assert.False(reg.TryGetEntity(one.NetId, out _));
        Assert.True(reg.TryGetEntity(two.NetId, out _));
        Assert.True(reg.TryGetEntity(three.NetId, out _));

        reg.Tick([], now + 10 + 2000);
        Assert.False(reg.TryGetEntity(two.NetId, out _));
        Assert.False(reg.TryGetEntity(three.NetId, out _));
    }

    [Fact]
    public void Scope_UsesEnterExitHysteresis_AndCullsOnlyClients()
    {
        EntityRegistry reg = NewRegistry();
        EntityPeerSample host = Peer("host");
        EntityPeerSample far = Peer("far", 460);
        long now = 1000;
        reg.Tick([host, far], now);
        EntityPeerSample near = Peer("far", 390);
        reg.Tick([host, near], now);
        var vehicle = Spawn(reg, host, now + 1, 60, Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient);
        Assert.True(reg.TryGetEntity(vehicle.NetId, out EntityRegistryView v));
        Assert.Equal(2, v.InScopePeerCount);
        EntityOutboundBatch inside = reg.Tick([host, Peer("far", 390)], now + 2);
        Assert.DoesNotContain(inside.Messages, m => m.Tag == (byte)Snet2Tag.EntityCreate && m.PlayerId == "far");
        EntityOutboundBatch outside = reg.Tick([host, Peer("far", 460)], now + 3);
        Assert.Contains(outside.Messages, m =>
            m.Tag == (byte)Snet2Tag.EntityDespawn && m.PlayerId == "far");
    }

    [Fact]
    public void ConcurrentSpawns_GetUniqueNetIds_AndConfigDefaultsAreExposed()
    {
        EntityRegistry reg = NewRegistry(rate: 1000, maxVehicles: 100);
        EntityPeerSample host = Peer("host");
        long now = 1000;
        reg.Tick([host], now);
        var ids = new ConcurrentBag<uint>();
        Parallel.For(0, 16, i =>
        {
            EntityOutboundBatch batch = reg.HandleSpawnRequest(
                host, SpawnReq((uint)(100 + i), Snet2EntityKind.Vehicle, Snet2EntityOrigin.Ambient),
                true, now);
            ids.Add(FindPermit(batch, (uint)(100 + i)).NetId);
        });
        Assert.Equal(16, ids.Count);
        Assert.Equal(16, ids.Distinct().Count());
        Assert.DoesNotContain(0u, ids);

        var cfg = new ServerConfig();
        Assert.Equal(24, cfg.AmbientMaxVehiclesPerArea);
        Assert.Equal(32, cfg.AmbientMaxPedsPerArea);
        Assert.Equal(400, cfg.ScopeEnterMeters);
        Assert.Equal(450, cfg.ScopeExitMeters);
        Assert.Equal(2, cfg.OwnerHysteresisSeconds);
        Assert.Equal(90, cfg.PlayerVehicleOrphanTimeoutSeconds);
        Assert.Equal(4, cfg.MaxOrphanPlayerVehiclesPerPeer);
    }
}
