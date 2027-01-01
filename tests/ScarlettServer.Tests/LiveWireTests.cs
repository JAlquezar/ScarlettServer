using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The same bytes as in ScarlettLauncher/native/ScarlettNet/live_vectors.inc. A change in one side fails here or there.</summary>
public sealed class LiveWireTests
{
    private static readonly LivePlayerAct Act = new()
    {
        Player = "p1", Seq = 9, Move = LiveMove.Climb, Flags = LivePlayerFlags.Reload | LivePlayerFlags.Horn, Jumps = 1, Climbs = 2, Reloads = 3, Strikes = 255,
        X = 1.5, Y = -2.25, Z = 30, Heading = Math.PI, Strike = 0xAABBCCDD, StrikeSet = 0x01020304, TargetPlayer = "p2", TargetNet = 0xE0000001, Scenario = 5, AimX = 10, AimY = 20, AimZ = -1,
        Wet = 200, Ride = 0xE0000003, RideX = 0.5, RideY = -1.25, RideZ = 1, RideTurn = Math.PI / 2,
    };

    private static readonly LivePlayerAct Door = new() { Player = "p1", Seq = 10, X = 1, Y = 2, Z = 3, Board = LiveBoard.In, BoardCar = 0xE0000003, BoardSeat = 2 };

    private static readonly LiveWorldEvent Event = new()
    {
        Player = "p1", Id = 3, Kind = LiveEventKind.Thrown, What = 200, Model = 0x1122334455667788, X = 1, Y = 2, Z = 3, VelX = 1.5, VelY = -1.5, VelZ = 0.25,
    };

    private static readonly LiveNpcAct Npc = new()
    {
        NetId = 0xE0000002, Seq = 4, Flags = LiveNpcFlags.Aiming | LiveNpcFlags.Firing, Shots = 6, Strikes = 1, Weapon = 50, Strike = 77, StrikeSet = 78, TargetPlayer = "p2", AimX = 4, AimY = 5, AimZ = 6,
    };

    private static readonly LiveVehicleAct Car = new()
    {
        NetId = 0xE0000003, Seq = 8, Flags = LiveVehicleFlags.Left | LiveVehicleFlags.Wreck, Doors = [255, 0, 0, 0, 0, 128], Windows = 0x0801, Dirt = 12, Tank = 200,
    };

    private static readonly LiveNpcHit Hit = new(0xE0000002, "p2", 50, 25);
    /// <summary>One point, one group and one lost part.</summary>
    private static readonly byte[] Bent = Convert.FromHexString("010001000100" + "0a00f6ff2c01" + "0100" + "44332211");
    private static readonly LiveObjectMove Push = new()
    {
        Player = "p1", Seq = 6, Rest = true, Model = 0x1122334455667788, HomeX = 1, HomeY = 2, HomeZ = 3, X = 1.5, Y = 2.5, Z = 3.5, Pitch = 10, Roll = -20, Yaw = 90,
    };

    [Fact]
    public void BothSidesWriteTheSameBytes()
    {
        Assert.Equal("03010700000003000000", Hex(Snet2LiveWire.Encode(new LiveHello(true, 7, LiveParts.Dents | LiveParts.Blows))));
        Assert.Equal("0301070000000100000001000000", Hex(Snet2LiveWire.Encode(new LiveHello(true, 7, LiveParts.Dents | LiveParts.People))));
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString("0301070000000100000001000000"), out LiveHello both));
        Assert.Equal(LiveParts.Dents | LiveParts.People, both.Off);
        Assert.Equal("02703109000000021200010203ffdc05000036f7ffff307500000080ddccbbaa04030201027032010000e00500000010270000204e000018fcffffc8030000e0320083ff64000040", Hex(Snet2LiveWire.Encode(Act)));
        Assert.Equal("0270310300000002c80000008877665544332211e8030000d0070000b80b000096006aff1900", Hex(Snet2LiveWire.Encode(Event)));
        Assert.Equal("020000e00400000003000601320000004d0000004e00000002703200000000a00f00008813000070170000", Hex(Snet2LiveWire.Encode(Npc)));
        Assert.Equal("020000e0027032320000001900", Hex(Snet2LiveWire.Encode(Hit)));
        Assert.Equal("030000e00800000001010000ff000000008001080cc8ff0000000000000000", Hex(Snet2LiveWire.Encode(Car)));
        Assert.Equal("030000e0090000000001" + Hex(Bent), Hex(Snet2LiveWire.Encode(Assert.Single(LiveShape.Split(0xE0000003, 9, Bent)))));
        Assert.Equal("02703106000000018877665544332211e8030000d0070000b80b0000dc050000c4090000ac0d0000e80330f82823", Hex(Snet2LiveWire.Encode(Push)));
        Assert.Equal("0270310a00000000000000000000e8030000d0070000b80b000000000000000000000000000000000000000000000000000000000000000000000000000001030000e002", Hex(Snet2LiveWire.Encode(Door)));
        Assert.Equal("030000e009000000003c0500000000000000000000ffff0000000000000000", Hex(Snet2LiveWire.Encode(new LiveVehicleAct
        {
            NetId = 0xE0000003, Seq = 9, Flags = LiveVehicleFlags.Cabin | LiveVehicleFlags.Searchlight | (LiveVehicleFlags)(3u << 12 | 5u << 16),
        })));
        const string papers = "030000e00a00000000002001000000000000000000ff7f454e342020373654";
        var given = new LiveVehicleAct { NetId = 0xE0000003, Seq = 10, Flags = (LiveVehicleFlags)(2u << 20) | LiveVehicleFlags.GearUp, Fuel = 127, Plate = "EN4  76T" };
        Assert.Equal(papers, Hex(Snet2LiveWire.Encode(given)));
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(papers), out LiveVehicleAct back) && back.Fuel == 127 && back.Plate == "EN4  76T" && (uint)(back.Flags & LiveVehicleFlags.Lock) >> 20 == 2);
        // Of a game that does not know them, and a plate that no game would write.
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(papers[..^18]), out back) && back.Fuel == LiveVehicleAct.NoFuel && back.Plate == "" && back.Tank == 255);
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(papers[..^2] + "3c"), out back) && back.Fuel == 127 && back.Plate == "");
    }

    [Fact]
    public void TheRadioOfAVehicle_IsBehindTheRest_AndTheSongOnlyWhenThereIsOne()
    {
        const string plays = "030000e00b00000000000000000000000000000000ffff0000000000000000443322110807060504030201ffeeddcc";
        const string silent = "030000e00c00000000000000000000000000000000ffff000000000000000045917e07";
        var rock = new LiveVehicleAct { NetId = 0xE0000003, Seq = 11, Station = 0x11223344, SongList = 0x05060708, Song = 0x01020304, SongBegan = 0xCCDDEEFF };
        Assert.Equal(plays, Hex(Snet2LiveWire.Encode(rock)));
        Assert.Equal(silent, Hex(Snet2LiveWire.Encode(new LiveVehicleAct { NetId = 0xE0000003, Seq = 12, Station = LiveVehicleAct.RadioOff })));
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(plays), out LiveVehicleAct back));
        Assert.Equal((rock.Station, rock.SongList, rock.Song, rock.SongBegan), (back.Station, back.SongList, back.Song, back.SongBegan));
        // Cut in the middle of the song, and of a game that does not know about radios.
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(plays[..^4]), out back) && back is { Station: 0x11223344, SongList: 0, Song: 0, SongBegan: 0 });
        Assert.True(Snet2LiveWire.TryDecode(Convert.FromHexString(silent[..^8]), out back) && back is { Station: 0, Song: 0, Fuel: LiveVehicleAct.NoFuel });
    }

    [Fact]
    public void TheDoorOfAVehicle_IsBehindTheRest_AndAnOlderGameDoesNotSayIt()
    {
        byte[] wire = Snet2LiveWire.Encode(Door);
        Assert.True(Snet2LiveWire.TryDecode(wire, out LivePlayerAct back));
        Assert.Equal((LiveBoard.In, 0xE0000003u, (byte)2), (back.Board, back.BoardCar, back.BoardSeat));
        Assert.True(Snet2LiveWire.TryDecode(wire.AsSpan(0, wire.Length - 6), out back));
        Assert.Equal((LiveBoard.None, 0u, 9.9), (back.Board, back.BoardCar, 9.9));
        wire[^6] = 7;  // a way that nobody knows
        Assert.True(Snet2LiveWire.TryDecode(wire, out back));
        Assert.Equal(LiveBoard.None, back.Board);
    }

    [Fact]
    public void WhatIsWrittenIsReadBack()
    {
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Act), out LivePlayerAct act));
        Assert.Equal(Act with { Heading = act.Heading, RideTurn = act.RideTurn }, act);
        Assert.Equal(Math.PI / 2, act.RideTurn, 3);
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Act with { Ride = 0 }), out act));
        Assert.Equal((0u, 0.0), (act.Ride, act.RideY));
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Push), out LiveObjectMove push));
        Assert.Equal(Push, push);
        Assert.Equal(Math.PI, act.Heading, 3);
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Event), out LiveWorldEvent e));
        Assert.Equal(Event, e);
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Npc), out LiveNpcAct npc));
        Assert.Equal(Npc, npc);
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Hit), out LiveNpcHit hit));
        Assert.Equal(Hit, hit);
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Car), out LiveVehicleAct car));
        Assert.Equal(Car.Doors, car.Doors);
        Assert.Equal(Car with { Doors = car.Doors }, car);
    }

    [Fact]
    public void CutOrUnknownMessagesAreRefused()
    {
        byte[] act = Snet2LiveWire.Encode(Act), e = Snet2LiveWire.Encode(Event), car = Snet2LiveWire.Encode(Car), npc = Snet2LiveWire.Encode(Npc);
        for (int n = 0; n < act.Length; n++) Assert.False(Snet2LiveWire.TryDecode(act.AsSpan(0, n), out LivePlayerAct _));
        for (int n = 0; n < e.Length; n++) Assert.False(Snet2LiveWire.TryDecode(e.AsSpan(0, n), out LiveWorldEvent _));
        for (int n = 0; n < car.Length - 1 - LiveVehicleAct.PlateLetters; n++) Assert.False(Snet2LiveWire.TryDecode(car.AsSpan(0, n), out LiveVehicleAct _));
        for (int n = 0; n < npc.Length; n++) Assert.False(Snet2LiveWire.TryDecode(npc.AsSpan(0, n), out LiveNpcAct _));
        byte[] move = Snet2LiveWire.Encode(Push);
        for (int n = 0; n < move.Length; n++) Assert.False(Snet2LiveWire.TryDecode(move.AsSpan(0, n), out LiveObjectMove _));
        act[7] = 99;  // a movement that does not exist
        e[7] = 0;
        Assert.False(Snet2LiveWire.TryDecode(act, out LivePlayerAct _));
        Assert.False(Snet2LiveWire.TryDecode(e, out LiveWorldEvent _));
        Assert.False(Snet2LiveWire.TryDecode((byte[])[0, 1, 0, 0, 0, 0], out LiveHello _));
        Assert.True(Snet2LiveWire.TryDecode((byte[])[1, 1, 7, 0, 0, 0], out LiveHello old));   // a client of before
        Assert.Equal(1, old.Version);
        Assert.False(Snet2LiveWire.TryDecode((byte[])[2, 1, 7, 0, 0, 0], out LiveHello _));
    }

    [Fact]
    public void TheShapeOfAVehicleIsJoinedAndCheckedAsAWhole()
    {
        byte[] big = new byte[6 + 400 * 6 + 5 * 2];
        (big[0], big[1], big[2]) = (400 & 255, 400 >> 8, 5);
        for (int i = 6; i < 6 + 400 * 6; i++) big[i] = (byte)i;
        for (int i = 0; i < 5; i++) big[6 + 400 * 6 + i * 2] = (byte)(i * 3);
        Assert.True(LiveShape.IsValid(big));
        List<LiveVehicleShape> pieces = LiveShape.Split(1, 7, big).ToList();
        Assert.Equal(3, pieces.Count);
        var joined = new LiveShapeBuilder(7, pieces.Count);
        Assert.Null(joined.Add(pieces[2]));
        Assert.Null(joined.Add(pieces[0]));
        Assert.Null(joined.Add(pieces[0]));
        Assert.Equal(big, joined.Add(pieces[1]));
        Assert.True(LiveShape.IsValid(new byte[6]));                   // repaired
        Assert.True(LiveShape.IsValid(Bent));
        Assert.False(LiveShape.IsValid(big.AsSpan(0, big.Length - 1)));
        Assert.False(LiveShape.IsValid((byte[])[1, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0]));   // points that belong to nobody
        Assert.False(LiveShape.IsValid([255, 255, 1, 0, 0, 0]));
        big[^4] = 1;                                                   // the groups are not in order
        Assert.False(LiveShape.IsValid(big));
        byte[] wire = Snet2LiveWire.Encode(pieces[0]);
        Assert.False(Snet2LiveWire.TryDecode(wire.AsSpan(0, 10), out LiveVehicleShape _));
        wire[8] = 3;                                                   // piece 3 of 3
        Assert.False(Snet2LiveWire.TryDecode(wire, out LiveVehicleShape _));
    }

    [Fact]
    public void AppearanceTellsWhatTheCharacterWears()
    {
        var node = new Snet2AppearanceNode("p1", 0x1122334455667788, [0xAABBCCDD]) { Worn = [0x00000002B54C9127] };
        byte[] with = Snet2NodeCodecs.EncodeAppearance(node), old = Snet2NodeCodecs.EncodeAppearance(node with { Worn = [] });
        Assert.Equal("027031887766554433221101ddccbbaa0127914cb502000000", Hex(with));
        Assert.Equal("027031887766554433221101ddccbbaa", Hex(old));
        Assert.True(Snet2NodeCodecs.TryDecodeAppearance(with, out Snet2AppearanceNode read));
        Assert.Equal((node.PlayerId, node.PedModel, node.OutfitItems[0], node.Worn[0]), (read.PlayerId, read.PedModel, read.OutfitItems[0], Assert.Single(read.Worn)));
        Assert.True(Snet2NodeCodecs.TryDecodeAppearance(old, out read));
        Assert.Empty(read.Worn);
        for (int n = 0; n < with.Length; n++) Assert.Equal(n == old.Length, Snet2NodeCodecs.TryDecodeAppearance(with.AsSpan(0, n), out Snet2AppearanceNode _));
        Assert.Equal(1 + 2 + 8 + 1 + 4 + 1 + 64 * 8, Snet2NodeCodecs.EncodeAppearance(node with { Worn = new ulong[90] }).Length);
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}
