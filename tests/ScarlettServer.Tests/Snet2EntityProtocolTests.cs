using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Snet2EntityProtocolTests
{
    [Fact]
    public void EntityProtocol_TagsAndCapability_AreStable()
    {
        Assert.Equal(1u << 9, (uint)Snet2Caps.EntityAuthority);
        Assert.False(Snet2Caps.AllImplemented.HasFlag(Snet2Caps.EntityAuthority)); // nobody announces it any more
        Assert.Equal(0u, (uint)Snet2Caps.AllImplemented & (1u << 8)); // retired: other rules on 2026-12-16
        Assert.Equal(0x16, (byte)Snet2Tag.EntitySpawnReq);
        Assert.Equal(0x17, (byte)Snet2Tag.SpawnPermit);
        Assert.Equal(0x18, (byte)Snet2Tag.EntityCreate);
        Assert.Equal(0x19, (byte)Snet2Tag.EntityDespawn);
        Assert.Equal(0x1A, (byte)Snet2Tag.EntitySnapshot);
        Assert.Equal(0x1B, (byte)Snet2Tag.OwnerClaimReq);
        Assert.Equal(0x1C, (byte)Snet2Tag.OwnerTransfer);
        Assert.Equal((5, 9), ((byte)Snet2OwnerClaimReason.Steal, (byte)Snet2OwnerTransferReason.Stolen));
        Assert.Equal(0x1D, (byte)Snet2Tag.EntityRules);
        Assert.Equal(0x1E, (byte)Snet2Tag.EntityState);
        Assert.Equal(0x1F, (byte)Snet2Tag.EntityDamage);
        Assert.Equal(0x14, (byte)Snet2Tag.VehicleOwnership); // reserved legacy tag
    }

    [Fact]
    public void EntityProtocol_SmallMessages_ExactLayout()
    {
        byte[] despawn = Snet2EntityCodecs.EncodeEntityDespawn(new Snet2EntityDespawn
        {
            NetId = 0x11223344u,
            Reason = Snet2EntityDespawnReason.AmbientNoScope,
        });
        Assert.Equal("4433221102000000", Convert.ToHexString(despawn).ToLowerInvariant());

        byte[] permit = Snet2EntityCodecs.EncodeSpawnPermit(new Snet2SpawnPermit
        {
            RequestId = 0x01020304u,
            NetId = 0xA0B0C0D0u,
            OwnerEpoch = 7u,
            Result = Snet2SpawnPermitResult.Granted,
            Kind = Snet2EntityKind.Ped,
            Origin = Snet2EntityOrigin.Ambient,
        });
        Assert.Equal("04030201d0c0b0a00700000000020100", Convert.ToHexString(permit).ToLowerInvariant());

        byte[] claim = Snet2EntityCodecs.EncodeOwnerClaimReq(new Snet2OwnerClaimReq
        {
            NetId = 0x11223344u,
            RequestId = 0x55667788u,
            Reason = Snet2OwnerClaimReason.DriverSeat,
            RequestedSeat = 0,
        });
        Assert.Equal("443322118877665501000000", Convert.ToHexString(claim).ToLowerInvariant());
    }

    [Fact]
    public void EntityCreate_RoundTrips_WithSeatsMetadataDamageAndOwnerOffsets()
    {
        var source = new Snet2EntityCreate
        {
            NetId = 0x12345678u,
            Bucket = 7,
            SchemaVersion = 1,
            Kind = Snet2EntityKind.Vehicle,
            Origin = Snet2EntityOrigin.Player,
            ModelHash = 0x1122334455667788UL,
            OwnerPeerId = "pA",
            OwnerEpoch = 9u,
            X = 1.234, Y = -5.678, Z = 10.0,
            YawRaw = 1.2, PitchDeg = 3.5, RollDeg = -2.25,
            VelX = 4.5, VelY = -1.5, VelZ = 0.25,
            Health = 173,
            StateFlags = 5u,
            Scenario = 0u,
            Steer = -0.25f,
            FwdSpeed = 12.5f,
            LinkedNetId = 0x01020304u,
            SeatOccupants =
            [
                new Snet2SeatOccupant { Seat = 0, OccupantKind = 2, PeerId = "pA" },
                new Snet2SeatOccupant { Seat = 1, OccupantKind = 1, EntityNetId = 0xAABBCCDDu },
            ],
            Metadata = [0xAA, 0xBB, 0xCC],
            Damage = new Snet2VehicleDamageNode(0, 900, 950, 0x12, 0x34, 0x56, [1, 2, 3, 4, 5, 6, 7, 8]),
            IsTrailer = true,
            ServerOwned = false,
        };

        byte[] wire = Snet2EntityCodecs.EncodeEntityCreate(source);
        const string goldenCreate =
            "785634120700000001010203887766554433221102704109000000d2040000d2e9ffff10270000" +
            "e4305e011fffc2016aff1900ad000000050000000000000000e0e204040302010200020270410101" +
            "ddccbbaa0300aabbcc8403b6031234560102030405060708";
        Assert.Equal(goldenCreate, Convert.ToHexString(wire).ToLowerInvariant());
        Assert.Equal(2, wire[20]);                 // OwnerPeerIdLen
        Assert.Equal((byte)'p', wire[21]);
        Assert.Equal((byte)'A', wire[22]);
        Assert.Equal(9u, BitConverter.ToUInt32(wire, 23));       // OwnerEpoch
        Assert.Equal(1234, BitConverter.ToInt32(wire, 27));      // PosX
        Assert.Equal(-5678, BitConverter.ToInt32(wire, 31));     // PosY
        Assert.Equal(3, wire[11]);                               // hasDamage | isTrailer
        Assert.Equal(2, wire[71]);                               // SeatCount
        Assert.Equal(-8192, BitConverter.ToInt16(wire, 63));      // steer at the fixed offset
        Assert.True(Snet2EntityCodecs.TryDecodeEntityCreate(wire, out Snet2EntityCreate decoded));
        Assert.Equal(source.NetId, decoded.NetId);
        Assert.Equal(source.Bucket, decoded.Bucket);
        Assert.Equal(source.Kind, decoded.Kind);
        Assert.Equal(source.Origin, decoded.Origin);
        Assert.Equal(source.ModelHash, decoded.ModelHash);
        Assert.Equal(source.OwnerPeerId, decoded.OwnerPeerId);
        Assert.Equal(source.OwnerEpoch, decoded.OwnerEpoch);
        Assert.InRange(decoded.X, source.X - 0.002, source.X + 0.002);
        Assert.InRange(decoded.Y, source.Y - 0.002, source.Y + 0.002);
        Assert.InRange(decoded.Z, source.Z - 0.002, source.Z + 0.002);
        Assert.InRange(decoded.YawRaw, source.YawRaw - 0.001, source.YawRaw + 0.001);
        Assert.Equal(source.Health, decoded.Health);
        Assert.Equal(source.StateFlags, decoded.StateFlags);
        Assert.Equal(source.LinkedNetId, decoded.LinkedNetId);
        Assert.Equal(source.IsTrailer, decoded.IsTrailer);
        Assert.Equal(source.ServerOwned, decoded.ServerOwned);
        Assert.Equal(2, decoded.SeatOccupants.Length);
        Assert.Equal("pA", decoded.SeatOccupants[0].PeerId);
        Assert.Equal(0xAABBCCDDu, decoded.SeatOccupants[1].EntityNetId);
        Assert.Equal(source.Metadata, decoded.Metadata);
        Assert.NotNull(decoded.Damage);
        Assert.Equal((short)900, decoded.Damage!.EngineHp);
        Assert.Equal((byte)0x12, decoded.Damage.TyreMask);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, decoded.Damage.DeformZones);
    }

    [Fact]
    public void EntitySnapshot_OptionalBlocks_AndRoundTrip()
    {
        var bare = new Snet2EntitySnapshot
        {
            NetId = 1u,
            OwnerEpoch = 2u,
            Sequence = 3u,
            X = 1.0, Y = 2.0, Z = 3.0,
            Health = 100,
            StateFlags = 1u,
        };
        byte[] wireBare = Snet2EntityCodecs.EncodeEntitySnapshot(bare);
        Assert.Equal(60, wireBare.Length); // fixed header before optional blocks
        Assert.True(Snet2EntityCodecs.TryDecodeEntitySnapshot(wireBare, out Snet2EntitySnapshot bareDecoded));
        Assert.Null(bareDecoded.SeatOccupants);
        Assert.Null(bareDecoded.Metadata);
        Assert.Null(bareDecoded.Damage);

        var full = new Snet2EntitySnapshot
        {
            NetId = 0x10203040u,
            OwnerEpoch = 5u,
            Sequence = 9u,
            X = 10.0, Y = 20.0, Z = 30.0,
            YawRaw = 0.5, PitchDeg = 1.5, RollDeg = -1.5,
            VelX = 3.0, VelY = -4.0, VelZ = 0.5,
            Health = 80,
            StateFlags = 0x10u,
            Scenario = 77u,
            Steer = 0.5f,
            FwdSpeed = 8.0f,
            LinkedNetId = 0x55667788u,
            SeatOccupants = [new Snet2SeatOccupant { Seat = 0, OccupantKind = 2, PeerId = "pB" }],
            Metadata = [1, 2, 3, 4],
            Damage = new Snet2VehicleDamageNode(0, 700, 800, 1, 2, 3, new byte[8]),
        };
        byte[] wireFull = Snet2EntityCodecs.EncodeEntitySnapshot(full);
        const string goldenSnapshot =
            "4030201005000000090000000700000010270000204e0000307500005f1496006aff2c0170fe" +
            "320050000000100000004d0000000040200388776655010002027042040001020304bc022003" +
            "0102030000000000000000";
        Assert.Equal(goldenSnapshot, Convert.ToHexString(wireFull).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntitySnapshot(wireFull, out Snet2EntitySnapshot fullDecoded));
        Assert.Equal(full.NetId, fullDecoded.NetId);
        Assert.Equal(full.OwnerEpoch, fullDecoded.OwnerEpoch);
        Assert.Equal(full.Sequence, fullDecoded.Sequence);
        Assert.NotNull(fullDecoded.SeatOccupants);
        Assert.Single(fullDecoded.SeatOccupants!);
        Assert.Equal("pB", fullDecoded.SeatOccupants![0].PeerId);
        Assert.Equal(full.Metadata, fullDecoded.Metadata);
        Assert.NotNull(fullDecoded.Damage);
        Assert.Equal((short)700, fullDecoded.Damage!.EngineHp);
    }

    [Fact]
    public void EntitySpawnReq_AndOwnerTransfer_RoundTrip()
    {
        var req = new Snet2EntitySpawnReq
        {
            RequestId = 7u,
            Kind = Snet2EntityKind.Ped,
            Origin = Snet2EntityOrigin.Ambient,
            Flags = 1,
            ModelHash = 0xABCDEF1234567890UL,
            X = -100.5, Y = 200.25, Z = 3.5,
            HeadingRad = 1.25,
            Health = 200,
            Metadata = [9, 8, 7],
        };
        byte[] wire = Snet2EntityCodecs.EncodeEntitySpawnReq(req);
        Assert.Equal(7u, BitConverter.ToUInt32(wire, 0));
        Assert.Equal((byte)Snet2EntityKind.Ped, wire[4]);
        Assert.Equal((byte)Snet2EntityOrigin.Ambient, wire[5]);
        Assert.Equal(1, BitConverter.ToUInt16(wire, 6));
        Assert.Equal(41, wire.Length); // 38 fixed + 3 metadata
        // Repeated in selfcheck_entities.cpp.
        Assert.Equal("07000000020101009078563412efcdab6c77feff3a0e0300ac0d0000ee320000c80000000300090807", Convert.ToHexString(wire).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntitySpawnReq(wire, out Snet2EntitySpawnReq decoded));
        Assert.Equal(req.ModelHash, decoded.ModelHash);
        Assert.InRange(decoded.HeadingRad, req.HeadingRad - 0.001, req.HeadingRad + 0.001);
        Assert.Equal(req.Metadata, decoded.Metadata);

        var transfer = new Snet2OwnerTransfer
        {
            NetId = 0x10203040u,
            OwnerEpoch = 11u,
            Origin = Snet2EntityOrigin.Player,
            Reason = Snet2OwnerTransferReason.Claim,
            Flags = 1,
            OwnerPeerId = "owner-1",
        };
        byte[] transferWire = Snet2EntityCodecs.EncodeOwnerTransfer(transfer);
        Assert.True(Snet2EntityCodecs.TryDecodeOwnerTransfer(transferWire, out Snet2OwnerTransfer transferDecoded));
        Assert.Equal(transfer.NetId, transferDecoded.NetId);
        Assert.Equal(transfer.OwnerEpoch, transferDecoded.OwnerEpoch);
        Assert.Equal(transfer.Origin, transferDecoded.Origin);
        Assert.Equal(transfer.OwnerPeerId, transferDecoded.OwnerPeerId);
    }

    // The three vectors below are repeated in selfcheck_entities.cpp.
    [Fact]
    public void EntityRules_ExactLayout()
    {
        byte[] wire = Snet2EntityCodecs.EncodeEntityRules(new Snet2EntityRules
        {
            Mode = EntityAuthorityMode.Traffic, Flags = Snet2EntityRules.FlagShareAmbient, CellSizeMeters = 160,
            Generation = 0x01020304u, OwnCells = [new(-7, -14), new(3, 300)],
        });
        Assert.Equal("0201a0000403020102f9fff2ff03002c01", Convert.ToHexString(wire).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntityRules(wire, out Snet2EntityRules back));
        Assert.Equal(EntityAuthorityMode.Traffic, back.Mode);
        Assert.True(back.ShareAmbient);
        Assert.Equal([new Snet2EntityCell(-7, -14), new Snet2EntityCell(3, 300)], back.OwnCells);
        Assert.False(Snet2EntityCodecs.TryDecodeEntityRules(wire.AsSpan(0, wire.Length - 1), out _));
    }

    [Fact]
    public void EntityState_ExactLayout()
    {
        byte[] wire = Snet2EntityCodecs.EncodeEntityState(
            [new(0xE0000001u, 2, Snet2EntityStateKind.Ready), new(0xE0000002u, 1, Snet2EntityStateKind.Gone)]);
        Assert.Equal("02010000e00200000001020000e00100000003", Convert.ToHexString(wire).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntityState(wire, out Snet2EntityStateItem[] back));
        Assert.Equal(2, back.Length);
        Assert.Equal(Snet2EntityStateKind.Gone, back[1].State);
        wire[9] = 9;
        Assert.False(Snet2EntityCodecs.TryDecodeEntityState(wire, out _));
    }

    [Fact]
    public void EntityDamage_ExactLayout()
    {
        byte[] wire = Snet2EntityCodecs.EncodeEntityDamage(new Snet2EntityDamage
        {
            NetId = 0xE0000010u, WeaponHash = 0xA2719263u, Amount = 45, Kind = Snet2EntityDamageKind.Tyre, Component = 3, AttackerId = "pA",
        });
        Assert.Equal("100000e0639271a22d000403027041", Convert.ToHexString(wire).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntityDamage(wire, out Snet2EntityDamage back));
        Assert.Equal((45, Snet2EntityDamageKind.Tyre, (byte)3, "pA"), (back.Amount, back.Kind, back.Component, back.AttackerId));
    }

    [Fact]
    public void EntitySnapshot_CarriesTheSenderClock()
    {
        byte[] wire = Snet2EntityCodecs.EncodeEntitySnapshot(new Snet2EntitySnapshot { NetId = 1, OwnerEpoch = 1, Sequence = 1, SentMs = 0xBEEF });
        Assert.Equal(0xBEEF, BitConverter.ToUInt16(wire, 14));
        Assert.True(Snet2EntityCodecs.TryDecodeEntitySnapshot(wire, out Snet2EntitySnapshot back));
        Assert.Equal(0xBEEF, back.SentMs);
    }
}
