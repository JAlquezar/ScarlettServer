using System.Buffers.Binary;
using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The real posture of the players: what is taken for one, who hears it and how often.</summary>
public sealed class BodyPoseTests
{
    /// <summary>The same bytes as in ScarlettLauncher/native/ScarlettNet/pose_vector.inc. A change in one side fails here or there.</summary>
    private const string Vector = "010270110100f0ffffff2d03bebafecabd94f6a6f720f140003b7a96001fff900102000000000000d0070100c80070fe384a00040303ff002302ff00ff00d30100003f0003200002209b6013d22137a1269e23cfe1396a2527a484722cb7a496222e53892abf7398a3959bc8e49c03082080";

    private readonly LiveHub _hub = new(new EntityRegistry()) { Slots = new PlayerSlots() };
    private readonly Dictionary<string, uint> _seqs = [];
    private long _now = 100_000;

    /// <summary>A posture with no bones, which is already a whole one.</summary>
    internal static byte[] Pose(uint seq, double x, double y = 0, double z = 0)
    {
        byte[] b = new byte[Snet2BodyPose.HeaderBytes + 2];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(2), seq);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(6), seq * 45);
        b[10] = 45;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), 0xCAFE);
        int v = (int)Math.Round(z / 0.002);
        (b[22], b[23], b[24]) = ((byte)v, (byte)(v >> 8), (byte)(v >> 16));
        return Snet2BodyPose.Moved(b, x, y);
    }

    private void Enter(string id, double x, int bucket = 0, bool poses = true)
    {
        _hub.UpdatePeer(id, bucket, x, 0, 0);
        _hub.Listen(id, poses);
    }

    private List<EntityOutboundMessage> Say(string from, byte[] payload) => _hub.Handle(from, new Snet2Tlv((byte)Snet2Tag.Posture, payload), _now).Messages;

    private List<EntityOutboundMessage> Say(string from, double x = 0) => Say(from, Pose(_seqs[from] = _seqs.GetValueOrDefault(from) + 1, x));

    /// <summary>How many of the postures of `from` each one hears in two seconds.</summary>
    private Dictionary<string, int> TwoSeconds(string from)
    {
        var heard = new Dictionary<string, int>();
        for (int i = 0; i < 44; i++, _now += 45)
            foreach (EntityOutboundMessage m in Say(from))
                if (m.Tag == (byte)Snet2Tag.Posture) heard[m.PlayerId] = heard.GetValueOrDefault(m.PlayerId) + 1;
        return heard;
    }

    [Fact]
    public void TheServerReadsWhatTheGameWrites()
    {
        byte[] wire = Convert.FromHexString(Vector);
        Assert.True(Snet2BodyPose.TryRead(wire, out BodyPoseHeader h));
        Assert.Equal((0x0201, 70_000u, 0xFFFFFFF0u, 45, 3, 0xCAFEBABEu, 2), ((int)h.Slot, h.Seq, h.StampMs, (int)h.StepMs, (int)h.Flags, h.Rig, h.Shifts));
        Assert.Equal(-1234.567, h.X, 0.002);
        Assert.Equal(4321.1, h.Y, 0.002);
        Assert.Equal(33.25, h.Z, 0.002);
        Assert.Equal(10, h.Joints);
    }

    [Fact]
    public void WhatDoesNotMeasureWhatItSays_IsNotOne()
    {
        byte[] wire = Convert.FromHexString(Vector);
        for (int n = 0; n < wire.Length; n++) Assert.False(Snet2BodyPose.TryRead(wire.AsSpan(0, n), out _));
        Assert.False(Snet2BodyPose.TryRead([.. wire, 0], out _));
        Assert.False(Snet2BodyPose.TryRead(new byte[Snet2BodyPose.MostBytes + 1], out _));
        var rnd = new Random(5);
        byte[] noise = new byte[600];
        for (int i = 0; i < 20_000; i++)
        {
            rnd.NextBytes(noise);
            _ = Snet2BodyPose.TryRead(noise.AsSpan(0, rnd.Next(noise.Length)), out _);
        }
    }

    [Fact]
    public void ItIsMovedAndNamed_AndNothingElseChanges()
    {
        byte[] wire = Convert.FromHexString(Vector);
        Assert.True(Snet2BodyPose.TryRead(wire, out BodyPoseHeader before));
        byte[] moved = Snet2BodyPose.WithSlot(Snet2BodyPose.Moved(wire, 4.5, -2), 9);
        Assert.True(Snet2BodyPose.TryRead(moved, out BodyPoseHeader h));
        Assert.Equal(before.X + 4.5, h.X, 0.003);
        Assert.Equal(before.Y - 2, h.Y, 0.003);
        Assert.Equal(before with { Slot = 9, X = h.X, Y = h.Y }, h);
        Assert.Equal(wire[22..], moved[22..]);
    }

    [Fact]
    public void WhoeverIsNearHearsIt_AfterTheNameOfItsPlayer()
    {
        Enter("A", 0); Enter("B", 5); Enter("Old", 6, poses: false); Enter("Other", 5, bucket: 2); Enter("Far", 80);
        List<EntityOutboundMessage> first = Say("A");
        Assert.Equal([("B", (byte)Snet2Tag.PlayerCard, true), ("B", (byte)Snet2Tag.Posture, false)], first.Select(m => (m.PlayerId, m.Tag, m.Reliable)));
        Assert.True(Snet2LiveWire.TryDecode(first[0].Payload, out LivePlayerCard card));
        Assert.True(Snet2BodyPose.TryRead(first[1].Payload, out BodyPoseHeader h));
        Assert.Equal(("A", h.Slot), (card.Player, card.Slot));
        Assert.Equal((uint)h.Slot, first[1].PoseOf);
        _now += 45;
        Assert.Equal([(byte)Snet2Tag.Posture], Say("A").Select(m => m.Tag));
        // Another connection knows nothing: the name is said again.
        _hub.Listen("B", poses: true);
        _now += 45;
        Assert.Equal(2, Say("A").Count);
        Assert.Empty(Say("Old"));
    }

    [Fact]
    public void FurtherAwayFewerOfThemArrive()
    {
        Enter("A", 0); Enter("Beside", 5); Enter("Mid", 25); Enter("Further", 50); Enter("Away", 70);
        Dictionary<string, int> heard = TwoSeconds("A");
        Assert.Equal(44, heard["Beside"]);
        Assert.Equal(22, heard["Mid"]);
        Assert.Equal(11, heard["Further"]);
        Assert.False(heard.ContainsKey("Away"));
    }

    [Fact]
    public void InACrowdEachOneIsSeenLessOften()
    {
        Enter("Me", 0);
        List<string> crowd = [.. Enumerable.Range(0, 24).Select(i => $"p{i}")];
        foreach (string id in crowd) Enter(id, 3);
        int heard = 0;
        for (int i = 0; i < 88; i++, _now += 45)
            foreach (string id in crowd)
                if (Say(id, 3).Any(m => m.PlayerId == "Me" && m.Tag == (byte)Snet2Tag.Posture) && i >= 44) heard++;
        // As many as six players with all of theirs, and not as twenty-four.
        Assert.InRange(heard, 200, 340);
    }

    [Fact]
    public void WhatIsNotTrueIsNotRepeated()
    {
        Enter("A", 0); Enter("B", 5);
        Assert.NotEmpty(Say("A", Pose(10, 1)));
        _now += 45;
        Assert.Empty(Say("A", Pose(10, 1)));          // the same again
        Assert.Empty(Say("A", Pose(9, 1)));           // one that came late
        Assert.Empty(Say("A", Pose(11, 60)));         // from where its player is not
        Assert.Empty(Say("A", [1, 2, 3]));
        Assert.NotEmpty(Say("A", Pose(12, 1)));
        _now += 45;
        Assert.NotEmpty(Say("A", Pose(uint.MaxValue - 5000, 1)));  // its game began to count again
        int taken = 0;
        for (uint i = 0; i < 200; i++) if (Say("A", Pose(i + 1, 1)).Count > 0) taken++;
        Assert.InRange(taken, 0, 31);
    }

    [Fact]
    public void SwitchedOff_NobodyHearsThem()
    {
        var hub = new LiveHub(new EntityRegistry()) { Off = LiveParts.Posture };
        foreach (string id in new[] { "A", "B" }) { hub.UpdatePeer(id, 0, 0, 0, 0); hub.Listen(id, poses: true); }
        Assert.Empty(hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.Posture, Pose(1, 0)), _now).Messages);
    }

    [Fact]
    public void AShortNumberIsNotGivenAgainAtOnce()
    {
        var slots = new PlayerSlots();
        ushort a = slots.Of("A"), b = slots.Of("B");
        Assert.NotEqual(a, b);
        Assert.NotEqual(0, a);
        Assert.Equal(a, slots.Of("a"));
        slots.Forget("A");
        ushort again = slots.Of("A");
        Assert.NotEqual(a, again);
        for (int i = 0; i < 70_000; i++) { ushort s = slots.Of("x"); Assert.True(s != 0 && s != b && s != again); slots.Forget("x"); }
    }

    [Fact]
    public void WhenTheyDoNotFit_TheMovementGoesFirst()
    {
        long now = 0;
        var pacer = new DeliveryPacer(new DeliveryPacerOptions { BytesPerSecond = 20_000 }, () => now);
        int moves = 0, poses = 0, offered = 0;
        for (int turn = 0; turn < 400; turn++, now += 15)
        {
            pacer.OfferMovement("me", 0, 0, 0, 0, (uint)turn + 1, new byte[60]);
            if (turn % 3 == 0)
            {
                offered++;
                for (uint i = 0; i < 6; i++)
                {
                    pacer.OfferMovement($"p{i}", 0, 5, 0, 0, (uint)turn + 1, new byte[60]);
                    pacer.OfferPose("me", i + 1, 5, new byte[520], (byte)Snet2Tag.Posture);
                }
            }
            pacer.BeginTurn();
            foreach (Snet2Tlv t in pacer.TakeTurn("me", 0, 400)) if (t.Tag == (byte)Snet2Tag.NodeMovement) moves++; else poses++;
        }
        Assert.True(moves > offered * 6 * 0.9, $"{moves} of {offered * 6}");
        Assert.InRange(poses, 50, offered * 6 / 2);
    }
}
