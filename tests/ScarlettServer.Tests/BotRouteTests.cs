using System.IO;
using System.Text;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>What a player did, in a file, and a bot that does it again.</summary>
public sealed class BotRouteTests
{
    private const ulong Model = 0xE35F4C932B2E9C3F;

    private static Snet2Tlv Move(double x, int seat = -1, uint car = 0, uint stamp = 0) => new((byte)Snet2Tag.NodeMovement,
        Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode("ana-prado", 1, x, 2, 3, 0, 0, 0, 0, 1, 0, 0, 0, seat, car, car != 0 ? Model : 0, 1, 50, 200, 0, 0, 0f, 0f, 0,
            DisplayName: "Ana Prado", StampMs: stamp)));
    private static Snet2Tlv Act(byte jumps) => new((byte)Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Player = "ana-prado", Seq = jumps, Jumps = jumps, TargetPlayer = "luis" }));

    /// <summary>Two seconds on foot, two in a car and one on foot again.</summary>
    private static BotRoute Recorded()
    {
        var r = new BotRouteRecorder("uno", "ana-prado") { Look = Snet2NodeCodecs.EncodeAppearance(new Snet2AppearanceNode("ana-prado", 9, [1, 2])) };
        r.Hear(Act(200), 900);  // before the first place: it means nothing
        for (int ms = 0; ms <= 5000; ms += 50)
        {
            bool inside = ms is >= 2000 and <= 4000;
            r.Hear(Move(ms / 100.0, inside ? 0 : -1, inside ? 0xE0000007 : 0, stamp: 70_000 + (uint)ms), 1000 + ms);
            if (ms == 500) r.Hear(Act(250), 1000 + ms);
            if (ms == 1000) r.Hear(Act(251), 1000 + ms);
            r.Hear(new Snet2Tlv((byte)Snet2Tag.Posture, BodyPoseTests.Pose((uint)ms / 50 + 1, ms / 100.0)), 1000 + ms);
        }
        r.Hear(new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, "CHAT:ana-prado|a secret"u8.ToArray()), 6000);
        r.Hear(new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, "SHOT:ana-prado|1|2|3|4|5|6|0x32"u8.ToArray()), 6000);
        return r.Finish()!;
    }

    private static byte[] FileOf(BotRoute route)
    {
        using var to = new MemoryStream();
        route.Save(to);
        return to.ToArray();
    }

    [Fact]
    public void TheFileGivesBackTheSame_AndDoesNotSayWhoItWas()
    {
        BotRoute route = Recorded();
        BotRoute again = BotRoute.Load(new MemoryStream(FileOf(route)))!;
        Assert.Equal(route.Steps.Select(s => (s.AtMs, s.Tag, Convert.ToHexString(s.Payload))), again.Steps.Select(s => (s.AtMs, s.Tag, Convert.ToHexString(s.Payload))));
        Assert.Equal((5000, 2.0, 41), (again.LengthMs, again.Start.Y, again.Cars.Count));
        Assert.Contains(again.Steps, s => s.Tag == (byte)Snet2Tag.NodeAppearance);
        foreach (RouteStep s in again.Steps)
            foreach (string word in new[] { "ana-prado", "Ana Prado", "luis", "secret" })
                Assert.DoesNotContain(word, Encoding.Latin1.GetString(s.Payload), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatIsNotARoute_IsNotRead()
    {
        byte[] good = FileOf(Recorded());
        Assert.Null(BotRoute.Load(new MemoryStream([])));
        Assert.Null(BotRoute.Load(new MemoryStream("hello, how are you"u8.ToArray())));
        Assert.Null(BotRoute.From([new RouteStep(0, (byte)Snet2Tag.PlayerAct, Act(1).Payload)]));
        foreach (RouteStep bad in new[]
        {
            new RouteStep(0, (byte)Snet2Tag.ScriptPart, [1, 2, 3]), new RouteStep(0, (byte)Snet2Tag.NodeMovement, [1, 2, 3]),
            new RouteStep(0, BotRoute.CarTag, new byte[3]), new RouteStep(0, (byte)Snet2Tag.LegacyTextTunnel, "HIT:me|you|1|200"u8.ToArray()),
            new RouteStep(BotRoute.MostMs + 1, (byte)Snet2Tag.NodeMovement, Move(1).Payload),
        })
        {
            BotRoute with = BotRoute.From([new RouteStep(0, (byte)Snet2Tag.NodeMovement, Move(1).Payload), bad])!;
            Assert.Null(BotRoute.Load(new MemoryStream(FileOf(with))));
        }
        // Broken anywhere, it never throws.
        for (int i = 8; i < good.Length; i += 37)
        {
            byte[] broken = [.. good];
            broken[i] ^= 0x5A;
            _ = BotRoute.Load(new MemoryStream(broken));
        }
    }

    [Fact]
    public void TheSecondTimeGoesOnFromTheFirst()
    {
        BotRoute route = Recorded();
        var body = new BotDouble("bot", new EntityClient("bot")) { Original = BotRoute.Who, Body = true, Meters = 0, Harmless = true };
        body.Stand(0);
        var replay = new BotReplay("uno", route, once: false, restMs: 500);
        var said = new List<(long At, Snet2Tlv Tlv)>();
        long now = 50_000;
        for (; now < 62_000; now += 10)
        {
            replay.Step(body, now);
            said.AddRange(body.Step().Select(s => (now, s.Tlv)));
        }
        Assert.Equal(2, replay.Times);
        List<BodyPoseHeader> poses = said.Where(s => s.Tlv.Tag == (byte)Snet2Tag.Posture).Select(s => { Assert.True(Snet2BodyPose.TryRead(s.Tlv.Payload, out BodyPoseHeader h)); return h; }).ToList();
        Assert.InRange(poses.Count, 202, 230);
        for (int i = 1; i < poses.Count; i++) Assert.True(poses[i].Seq == poses[i - 1].Seq + 1 && unchecked((int)(poses[i].StampMs - poses[i - 1].StampMs)) > 0, $"posture {i}");
        // A jump is one jump, and to begin again is none.
        List<byte> jumps = said.Where(s => s.Tlv.Tag == (byte)Snet2Tag.PlayerAct).Select(s => { Assert.True(Snet2LiveWire.TryDecode(s.Tlv.Payload, out LivePlayerAct a)); return a.Jumps; }).ToList();
        Assert.Equal([0, 1, 1, 2, 2], jumps.Select(j => (int)j));
    }

    [Fact]
    public void TheCarWaitsWhereItWasFound_AndStaysWhereItWasLeft()
    {
        BotRoute route = Recorded();
        var body = new BotDouble("bot", new EntityClient("bot")) { Original = BotRoute.Who, Body = true };
        var replay = new BotReplay("uno", route, once: true, restMs: 0);
        RouteRide? At(long ms, double x)
        {
            for (; replay.AtMs < ms; _clock += 10) replay.Step(body, _clock);
            return replay.Ride(new TrailPoint(x, 2, 3, 0, 0, 0), 9);
        }
        Assert.Null(At(500, 5));           // it begins at 20 m: still far
        RouteRide ride = At(1500, 15)!.Value;
        Assert.Equal((BotRoute.FirstCar, Model, false, 20.0), (ride.Car, ride.Model, replay.IsInside(ride), replay.CarOf(ride).At.X));
        ride = At(3020, 30)!.Value;
        Assert.True(replay.IsInside(ride));
        Assert.Equal(30.2, replay.CarOf(ride).At.X, 1);
        // Without the car the clock stands still.
        replay.Waits = true;
        long stands = replay.AtMs;
        for (int i = 0; i < 100; i++) replay.Step(body, _clock += 10);
        Assert.Equal(stands, replay.AtMs);
        replay.Waits = false;
        ride = At(4800, 48)!.Value;
        Assert.Equal((false, 40.0), (replay.IsInside(ride), replay.CarOf(ride).At.X));
        At(5050, 50);
        Assert.Equal(1, replay.Times);
    }

    private long _clock = 1000;

    [Theory]
    [InlineData("Salto", "salto")]
    [InlineData("pelea_2-b", "pelea_2-b")]
    [InlineData("../config", null)]
    [InlineData("a b", null)]
    [InlineData("-x", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ANameIsOnlyAName(string? asked, string? name) => Assert.Equal(name, BotRoutes.NameOf(asked));
}
