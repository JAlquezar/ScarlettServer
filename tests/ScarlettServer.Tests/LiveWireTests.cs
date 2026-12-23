using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The same bytes as in ScarlettLauncher/native/ScarlettNet/live_vectors.inc. A change in one side fails here or there.</summary>
public sealed class LiveWireTests
{
    private static readonly LivePlayerAct Act = new()
    {
        Player = "p1", Seq = 9, Move = LiveMove.Climb, Flags = LivePlayerFlags.Reload | LivePlayerFlags.Horn, Jumps = 1, Climbs = 2, Reloads = 3, Strikes = 255,
        X = 1.5, Y = -2.25, Z = 30, Heading = Math.PI, Strike = 0xAABBCCDD, TargetPlayer = "p2", TargetNet = 0xE0000001, Scenario = 5, AimX = 10, AimY = 20, AimZ = -1,
    };

    private static readonly LiveWorldEvent Event = new()
    {
        Player = "p1", Id = 3, Kind = LiveEventKind.Thrown, What = 200, Model = 0x1122334455667788, X = 1, Y = 2, Z = 3, VelX = 1.5, VelY = -1.5, VelZ = 0.25,
    };

    private static readonly LiveNpcAct Npc = new()
    {
        NetId = 0xE0000002, Seq = 4, Flags = LiveNpcFlags.Aiming | LiveNpcFlags.Firing, Shots = 6, Strikes = 1, Weapon = 50, Strike = 77, TargetPlayer = "p2", AimX = 4, AimY = 5, AimZ = 6,
    };

    private static readonly LiveVehicleAct Car = new()
    {
        NetId = 0xE0000003, Seq = 8, Flags = LiveVehicleFlags.Left | LiveVehicleFlags.Wreck, Doors = [255, 0, 0, 0, 0, 128], Windows = 0x0801, Dirt = 12, Tank = 200,
    };

    private static readonly LiveNpcHit Hit = new(0xE0000002, "p2", 50, 25);

    [Fact]
    public void BothSidesWriteTheSameBytes()
    {
        Assert.Equal("010107000000", Hex(Snet2LiveWire.Encode(new LiveHello(true, 7))));
        Assert.Equal("02703109000000021200010203ffdc05000036f7ffff307500000080ddccbbaa027032010000e00500000010270000204e000018fcffff", Hex(Snet2LiveWire.Encode(Act)));
        Assert.Equal("0270310300000002c80000008877665544332211e8030000d0070000b80b000096006aff1900", Hex(Snet2LiveWire.Encode(Event)));
        Assert.Equal("020000e00400000003000601320000004d00000002703200000000a00f00008813000070170000", Hex(Snet2LiveWire.Encode(Npc)));
        Assert.Equal("020000e0027032320000001900", Hex(Snet2LiveWire.Encode(Hit)));
        Assert.Equal("030000e00800000001010000ff000000008001080cc8", Hex(Snet2LiveWire.Encode(Car)));
    }

    [Fact]
    public void WhatIsWrittenIsReadBack()
    {
        Assert.True(Snet2LiveWire.TryDecode(Snet2LiveWire.Encode(Act), out LivePlayerAct act));
        Assert.Equal(Act with { Heading = act.Heading }, act);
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
        for (int n = 0; n < car.Length; n++) Assert.False(Snet2LiveWire.TryDecode(car.AsSpan(0, n), out LiveVehicleAct _));
        for (int n = 0; n < npc.Length; n++) Assert.False(Snet2LiveWire.TryDecode(npc.AsSpan(0, n), out LiveNpcAct _));
        act[7] = 99;  // a movement that does not exist
        e[7] = 0;
        Assert.False(Snet2LiveWire.TryDecode(act, out LivePlayerAct _));
        Assert.False(Snet2LiveWire.TryDecode(e, out LiveWorldEvent _));
        Assert.False(Snet2LiveWire.TryDecode((byte[])[0, 1, 0, 0, 0, 0], out LiveHello _));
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
