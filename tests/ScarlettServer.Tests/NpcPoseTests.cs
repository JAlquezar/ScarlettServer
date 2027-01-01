using System.Buffers.Binary;
using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The real posture of the characters of the street: who may say it, who hears it and how often.</summary>
public sealed class NpcPoseTests
{
    private readonly EntityRegistry _registry = new(new EntityRegistryOptions { PursuitPedsPerOwner = 64 });
    private LiveHub _hub;
    private long _now = 100_000;

    public NpcPoseTests()
    {
        _registry.SetMode(EntityAuthorityMode.All);
        _registry.AcceptPursuit = true;
        _hub = new LiveHub(_registry);
    }

    private void Enter(string id, double x, bool understands = true)
    {
        _registry.UpdatePeer(new EntityPeerUpdate(id, 0, x, 0, 0, -1, 0, Capable: true, Wanted: 1), _now);
        _hub.UpdatePeer(id, 0, x, 0, 0);
        _hub.Listen(id, understands, understands);
    }

    private uint Character(uint request, double x, params string[] viewers) => Crowd(request, 1, x, viewers)[0];

    private uint[] Crowd(uint first, int count, double x, params string[] viewers)
    {
        uint[] nets = [.. Enumerable.Range(0, count).Select(i => Permit(first + (uint)i, x))];
        for (int pass = 0; pass <= count / 12; pass++)   // so many are told in each pass
        {
            _registry.Tick(_now += 500);
            foreach (uint net in nets)
            {
                Assert.True(_registry.TryGet(net, out EntityView e));
                foreach (string id in viewers) _registry.HandleState(id, [new Snet2EntityStateItem(net, e.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
            }
        }
        return nets;
    }

    private uint Permit(uint request, double x)
    {
        EntityOutboundBatch b = _registry.HandleSpawn("A", new Snet2EntitySpawnReq
        {
            RequestId = request, Kind = Snet2EntityKind.Ped, Origin = Snet2EntityOrigin.Ambient, Flags = (ushort)Snet2SpawnFlags.Pursuit, ModelHash = 0x77, X = x, Health = 200,
        }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        Assert.NotEqual(0u, permit.NetId);
        return permit.NetId;
    }

    private static byte[] Message(uint netId, uint seq, double x)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, netId);
        return [.. b, .. BodyPoseTests.Pose(seq, x)];
    }

    private List<EntityOutboundMessage> Say(string from, uint netId, uint seq = 1, double x = 0) =>
        _hub.Handle(from, new Snet2Tlv((byte)Snet2Tag.NpcPosture, Message(netId, seq, x)), _now).Messages;

    [Fact]
    public void OnlyItsOwnerSaysIt_ToWhoeverIsNearAndHasItsCopy()
    {
        Enter("A", 0); Enter("B", 8); Enter("Away", 70); Enter("Without", 9); Enter("Old", 7, understands: false);
        uint net = Character(1, 2, "B", "Away", "Old");
        EntityOutboundMessage m = Assert.Single(Say("A", net, x: 2));
        Assert.Equal(("B", (byte)Snet2Tag.NpcPosture, false, net), (m.PlayerId, m.Tag, m.Reliable, m.PoseOf));
        Assert.Equal(Message(net, 1, 2), m.Payload);
        Assert.Equal(6, m.Meters, 0.01);
        Assert.Empty(Say("B", net, x: 2));
        Assert.Empty(Say("Old", net, x: 2));
        Assert.Empty(Say("A", net + 50, x: 2));
        Assert.Empty(Say("A", net, x: 40));   // it is not there
        Assert.Contains("people=1/1", _hub.Format());
    }

    [Fact]
    public void WhatDoesNotMeasureWhatItSays_IsNotOne()
    {
        Enter("A", 0); Enter("B", 8);
        uint net = Character(1, 2, "B");
        byte[] good = Message(net, 1, 2);
        for (int n = 0; n < good.Length; n++) Assert.Empty(_hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.NpcPosture, good[..n]), _now += 20).Messages);
        Assert.Empty(_hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.NpcPosture, [.. good, 0]), _now).Messages);
        Assert.Single(_hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.NpcPosture, good), _now).Messages);
    }

    /// <summary>How many of each character somebody hears in two seconds, when each one is said eleven times each second.</summary>
    private int[] TwoSeconds(uint[] nets, double x)
    {
        var heard = new int[nets.Length];
        for (uint round = 0; round < 22; round++, _now += 90)
            for (int i = 0; i < nets.Length; i++) heard[i] += Say("A", nets[i], round + 1, x).Count;
        return heard;
    }

    [Fact]
    public void FurtherAway_AndInACrowd_FewerOfThem()
    {
        _hub = new LiveHub(_registry, new LiveOptions { NpcPosesPerSecond = 1000 });
        Enter("A", 0); Enter("B", 10);
        uint[] nets = Crowd(1, 30, 2, "B");
        Assert.Equal(22, TwoSeconds(nets[..1], 2)[0]);
        _hub.UpdatePeer("B", 0, 35, 0, 0);
        _now += 3000;
        _hub.Tick(_now);
        Assert.InRange(TwoSeconds(nets[..1], 2)[0], 10, 12);
        _hub.UpdatePeer("B", 0, 10, 0, 0);
        _now += 3000;
        _hub.Tick(_now);
        int[] crowd = TwoSeconds(nets, 2);
        Assert.Equal(24, crowd.Count(n => n > 0));
        Assert.InRange(crowd.Sum(), 150, 290);   // as ten of them whole, more or less
    }

    [Fact]
    public void SwitchedOff_NobodyHearsIt()
    {
        _hub = new LiveHub(_registry) { Off = LiveParts.People };
        Enter("A", 0); Enter("B", 8);
        Assert.Empty(Say("A", Character(1, 2, "B"), x: 2));
    }
}
