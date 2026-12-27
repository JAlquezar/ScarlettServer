using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>How many times per second each game tells how it goes, and how much traffic it shares: both change with players inside.</summary>
public sealed class SyncRatesTests
{
    [Fact]
    public void Rates_StayWithinWhatTheGamesUnderstand()
    {
        Assert.Equal(SyncRates.Normal, default(SyncRates).Valid);
        Assert.Equal(new SyncRates(60, 5, 30), new SyncRates(500, 1, 500).Valid);
        Assert.Equal(new SyncRates(40, 45, 10), SyncRates.Normal.With("cars", 45));
        Assert.Null(SyncRates.Normal.With("boats", 45));
        Assert.Equal(1, SyncRates.Preset("low")!.Value.Load);
        Assert.Equal(1.5, SyncRates.Preset("HIGH")!.Value.Load);
        Assert.Equal(3, SyncRates.Preset("max")!.Value.Load);
        Assert.All(SyncRates.Presets, p => Assert.Equal(p.Rates, p.Rates.Valid));
    }

    // The vector is repeated in selfcheck_entities.cpp.
    [Fact]
    public void Rates_TravelAfterTheCells_WhereAnOlderGameDoesNotLook()
    {
        var rules = new Snet2EntityRules
        {
            Mode = EntityAuthorityMode.Traffic, Flags = Snet2EntityRules.FlagShareAmbient, CellSizeMeters = 160,
            Generation = 0x01020304u, OwnCells = [new(-7, -14), new(3, 300)], Rates = new SyncRates(60, 30, 15),
        };
        byte[] wire = Snet2EntityCodecs.EncodeEntityRules(rules);
        Assert.Equal("0201a0000403020102f9fff2ff03002c013c1e0f", Convert.ToHexString(wire).ToLowerInvariant());
        Assert.True(Snet2EntityCodecs.TryDecodeEntityRules(wire, out Snet2EntityRules back));
        Assert.Equal(rules.Rates, back.Rates);
        Assert.True(Snet2EntityCodecs.TryDecodeEntityRules(wire.AsSpan(0, wire.Length - 3), out Snet2EntityRules old));
        Assert.Equal(default, old.Rates);
        Assert.False(Snet2EntityCodecs.TryDecodeEntityRules(wire.AsSpan(0, wire.Length - 1), out _));
    }

    [Fact]
    public void Rates_ReachEveryGameAtOnce_AndChangeItsPace()
    {
        var r = new EntityRegistry();
        r.SetMode(EntityAuthorityMode.All);
        var game = new EntityClient("a") { CreateDelayMs = 0 };
        long now = 100_000;
        void Hear(EntityOutboundBatch b) { foreach (EntityOutboundMessage m in b.Messages) game.OnMessage(new Snet2Tlv(m.Tag, m.Payload), now); }
        Hear(r.UpdatePeer(new EntityPeerUpdate("a", 0, 0, 0, 0, -1, 0, true), now));
        Assert.Equal(SyncRates.Normal, game.Rates);
        game.RequestSpawn(0x77, 0, 0, 0, 0);
        foreach (var (tlv, _) in game.Step(now))
            if (tlv.Tag == (byte)Snet2Tag.EntitySpawnReq && Snet2EntityCodecs.TryDecodeEntitySpawnReq(tlv.Payload, out Snet2EntitySpawnReq req)) Hear(r.HandleSpawn("a", req, now));
        uint car = Assert.Single(game.Copies).Key;

        int Poses()
        {
            int n = 0;
            for (long end = now + 1000; now < end; now += 5)
            {
                game.SetPose(car, 0, 0, 0, 0, 10, 0);
                n += game.Step(now).Count(m => m.Tlv.Tag == (byte)Snet2Tag.EntitySnapshot);
            }
            return n;
        }
        Assert.InRange(Poses(), 19, 21);
        Hear(r.SetRates(new SyncRates(40, 50, 10)));
        Assert.InRange(Poses(), 48, 51);
        Assert.True(r.SetRates(new SyncRates(40, 50, 10)).IsEmpty);  // nothing changed, nothing is said
    }

    [Fact]
    public void Pacer_WithMoreToSend_LetsMoreThrough()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(null, () => now);
        int Heard()
        {
            int n = 0;
            for (int i = 0; i < 100; i++)
            {
                now += 10;
                pacer.OfferMovement("me", 0, 0, 0, 0, (uint)i, new byte[60]);
                pacer.OfferPose("me", 7, 250, new byte[60]);
                pacer.BeginTurn();
                n += pacer.TakeTurn("me", 0, 350).Count;
            }
            return n;
        }
        int usual = Heard();
        pacer.SetPace(3);
        int more = Heard();
        Assert.InRange(usual, 7, 10);   // from far away, one each 120 ms
        Assert.InRange(more, 23, 26);   // and now one each 40
        pacer.SetPace(1);
        Assert.InRange(Heard(), 7, 10);
    }

    [Fact]
    public void Inherited_MoreThanFitsInAGame_LosesWhatNobodyHasNear()
    {
        // The fifth game: a connection went silent again and again, and the other game ended up with 109 cars and a quota of 64.
        var r = new EntityRegistry(new EntityRegistryOptions { SpawnsPerSecond = 1000, AmbientVehiclesPerOwner = 6, AmbientVehiclesPerViewer = 20, AmbientPerGame = 40, CreatesPerPass = 100 });
        r.SetMode(EntityAuthorityMode.All);
        long now = 100_000;
        void Place(string id, double x) => r.UpdatePeer(new EntityPeerUpdate(id, 0, x, 80, 0, -1, 0, true), now);
        uint request = 0;
        uint Car(string id, double x)
        {
            EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = ++request, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Ambient, ModelHash = 0x77, X = x, Y = 80, Health = 1000 }, now);
            Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
            Assert.Equal(Snet2SpawnPermitResult.Granted, permit.Result);
            return permit.NetId;
        }
        void Tick() { now += 500; r.Tick(now); }
        Place("a", 80);
        Place("b", 240);
        Tick();
        for (int i = 0; i < 4; i++) Car("a", 60 + i * 10);
        uint[] theirs = [.. new[] { 170.0, 175, 200, 205, 210, 215 }.Select(x => Car("b", x))];
        Tick();
        foreach (uint id in theirs) r.HandleState("a", [new Snet2EntityStateItem(id, 1, Snet2EntityStateKind.Ready)], now);
        // Their connection goes silent while they are far away, and those cars are ours now.
        Place("b", 400);
        for (int i = 0; i < 12; i++)
        {
            Tick();
            foreach (EntityView e in r.GetAll().Where(e => e.Owner == "a"))
                r.HandleSnapshot("a", new Snet2EntitySnapshot { NetId = e.NetId, OwnerEpoch = e.OwnerEpoch, Sequence = (uint)i + 1, X = e.X, Y = 80, Health = 1000 }, now);
        }
        Assert.Equal(6, r.Count);
        Assert.All(r.GetAll(), e => Assert.Equal("a", e.Owner));
        Assert.Equal([60.0, 70, 80, 90, 170, 175], r.GetAll().Select(e => e.X).Order());
        r.SetTrafficLimit(5);
        Tick();
        Assert.Equal(6, r.Count);  // those that are left are in sight, and nothing vanishes in front of anybody
    }

    [Fact]
    public async Task Commands_ChangeThemWithPlayersInside_AndKeepThem()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "all");
        string path = Path.Combine(Path.GetTempPath(), $"ss-hz-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Assert.Equal(SyncRates.Normal, srv.Relay.Rates);
            Assert.True(Run("/synchz high"));
            Assert.Equal(new SyncRates(60, 30, 15), srv.Relay.Rates);
            Assert.True(Run("/synchz cars 45"));
            Assert.Equal(new SyncRates(60, 45, 15), srv.Relay.Rates);
            Assert.True(Run("/synchz"));  // asking does not change it
            ServerConfig saved = ServerConfigStore.Load(path);
            Assert.Equal((60, 45, 15), (saved.SyncHzFoot, saved.SyncHzCars, saved.SyncHzTraffic));
            Assert.True(Run("/trafficlimit 40"));
            Assert.Equal(40, ServerConfigStore.Load(path).TrafficLimit);
            Assert.True(Run("/synchz normal"));
            Assert.Equal(SyncRates.Normal, srv.Relay.Rates);
        }
        finally { File.Delete(path); }
    }
}
