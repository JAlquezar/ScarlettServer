using System.IO;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The cars that somebody leaves in the world: how long they stay, and how they come back with the server.</summary>
public sealed class ParkedCarTests
{
    private const int Day = 1440;
    private static readonly DateTimeOffset Noon = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private long _now = 10_000_000;

    private sealed class World
    {
        public EntityRegistry Registry { get; }
        public LiveHub Hub { get; }

        public World(int keepMinutes = Day, EntityRegistryOptions? options = null)
        {
            Registry = new EntityRegistry(options);
            Registry.SetMode(EntityAuthorityMode.All);
            Registry.SetKeepCars(keepMinutes);
            Hub = new LiveHub(Registry);
        }
    }

    private void Place(World w, string id, double x, uint car = 0)
    {
        w.Registry.UpdatePeer(new EntityPeerUpdate(id, 0, x, 0, 0, car == 0 ? -1 : 0, car, Capable: true, IsBot: id == "bot"), _now);
        w.Hub.UpdatePeer(id, 0, x, 0, 0);
    }

    private void Enter(World w, string id, double x) { Place(w, id, x); w.Hub.Listen(id); }

    private uint _request;
    private uint Drive(World w, string id, double x)
    {
        EntityOutboundBatch b = w.Registry.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = ++_request, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 0x77, X = x, Health = 900, Metadata = [1, 2, 3] }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        Assert.NotEqual(0u, permit.NetId);
        Place(w, id, x, permit.NetId);
        return permit.NetId;
    }

    private void Pass(World w, long ms)
    {
        for (long left = ms; left > 0; left -= 30_000) { _now += Math.Min(left, 30_000); w.Registry.Tick(_now); w.Hub.Tick(_now); }
    }

    private List<EntityOutboundMessage> Say(World w, string from, LiveVehicleAct act) =>
        w.Hub.Handle(from, new Snet2Tlv((byte)Snet2Tag.VehicleAct, Snet2LiveWire.Encode(act)), _now).Messages;

    private void Ready(World w, string id, uint car)
    {
        w.Registry.Tick(_now += 300);
        Assert.True(w.Registry.TryGet(car, out EntityView e));
        w.Registry.HandleState(id, [new Snet2EntityStateItem(car, e.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
    }

    [Fact]
    public void ACarThatSomebodyLeft_IsStillThereHoursLater_AndNotForEver()
    {
        var w = new World();
        Enter(w, "A", 0);
        uint car = Drive(w, "A", 0);
        w.Registry.RemovePeer("A", _now);
        Pass(w, 20 * 3_600_000L);
        Assert.True(w.Registry.TryGet(car, out _));
        Pass(w, 5 * 3_600_000L);
        Assert.False(w.Registry.TryGet(car, out _));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("destroyed")]
    [InlineData("nobody drove it")]
    public void OthersStillGoAfterAMomentWithNobody(string why)
    {
        var w = new World(why == "off" ? 0 : Day);
        Enter(w, "A", 0);
        uint car = why == "nobody drove it" ? 0 : Drive(w, "A", 0);
        if (why == "destroyed") w.Registry.HandleSnapshot("A", new Snet2EntitySnapshot { NetId = car, OwnerEpoch = 1, Sequence = 1, Health = 0 }, _now);
        if (why == "nobody drove it")
        {
            (car, _) = w.Registry.CreateScripted("r", Snet2EntityKind.Vehicle, 0x1234567890ABCDEF, 0, 0, 0, 0, 0, _now);
            Assert.True(w.Registry.LetGo(car));
        }
        w.Registry.RemovePeer("A", _now);
        Pass(w, 85_000);
        Assert.True(w.Registry.TryGet(car, out _));
        Pass(w, 10_000);
        Assert.False(w.Registry.TryGet(car, out _));
        Assert.Empty(w.Registry.Parked(_now, Noon));
    }

    [Fact]
    public void WhereManyLeaveTheirs_TheOneNobodyUsedForLongestGoes_ButNeverInFrontOfSomebody()
    {
        var w = new World(options: new EntityRegistryOptions { ParkedNearby = 2 });
        List<uint> cars = [];
        for (int i = 0; i < 4; i++)
        {
            string id = "P" + i;
            Enter(w, id, i * 5);
            cars.Add(Drive(w, id, i * 5));
            w.Registry.RemovePeer(id, _now);
            _now += 1000;
        }
        Enter(w, "Near", 0);
        Pass(w, 200_000);
        Assert.Equal(4, w.Registry.Count);
        Place(w, "Near", 200);
        Pass(w, 30_000);
        Assert.Equal([cars[2], cars[3]], w.Registry.GetAll().Select(e => e.NetId));
    }

    [Fact]
    public void TheServerComesBackWithTheCarsAsTheyWere()
    {
        var before = new World();
        Enter(before, "A", 0);
        Enter(before, "bot", 50);
        uint car = Drive(before, "A", 0);
        Drive(before, "bot", 50);
        var damage = new Snet2VehicleDamageNode(car, 400, 500, 2, 1, 4, [7]);
        before.Registry.HandleSnapshot("A", new Snet2EntitySnapshot { NetId = car, OwnerEpoch = 1, Sequence = 1, X = 3, Y = 4, Z = 5, YawRaw = 1.5, PitchDeg = 2, RollDeg = 3, Health = 700, StateFlags = 9, Damage = damage, Metadata = [8, 9] }, _now);
        Say(before, "A", new LiveVehicleAct { NetId = car, Seq = 5, Fuel = 100, Dirt = 50, Plate = "ABC  123", Flags = LiveVehicleFlags.RoofDown | LiveVehicleFlags.Alarm | LiveVehicleFlags.Fire | LiveVehicleFlags.Lights });
        byte[] bent = new byte[6 + 6 + 2];
        (bent[0], bent[2]) = (1, 1);
        foreach (LiveVehicleShape piece in LiveShape.Split(car, 1, bent)) before.Hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.VehicleShape, Snet2LiveWire.Encode(piece)), _now);
        before.Registry.RemovePeer("A", _now);
        Pass(before, 600_000);

        string path = Path.Combine(Path.GetTempPath(), $"ss-parked-{Guid.NewGuid():N}.json");
        try
        {
            DataFile.Write(path, ParkedCars.Of(before.Registry, before.Hub, _now, Noon));
            List<ParkedCar> kept = DataFile.Read<List<ParkedCar>>(path)!;
            ParkedCar one = Assert.Single(kept);  // and not the one of the bot
            Assert.Equal(Noon.AddMinutes(-10), one.UsedUtc);

            _now = 5000;  // the computer started again too
            var after = new World();
            Assert.Equal(1, ParkedCars.Put(kept, after.Registry, after.Hub, _now, Noon.AddHours(1)).Cars);
            EntityView e = Assert.Single(after.Registry.GetAll());
            Assert.Equal((3.0, 4.0, 5.0, 1.5, 700, ""), (e.X, e.Y, e.Z, e.Yaw, e.Health, e.Owner));
            uint again = e.NetId;

            // Whoever arrives takes care of it, and is told how it was before anybody believes what its new copy looks like.
            Enter(after, "B", 20);
            EntityOutboundMessage made = after.Registry.Tick(_now += 300).Messages.Single(m => m.Tag == (byte)Snet2Tag.EntityCreate);
            Assert.True(Snet2EntityCodecs.TryDecodeEntityCreate(made.Payload, out Snet2EntityCreate create));
            Assert.Equal((400, 500, 2), (create.Damage!.EngineHp, create.Damage.BodyHp, create.Damage.TyreMask));
            Assert.Equal(new byte[] { 8, 9 }, create.Metadata);
            Assert.Equal(0u, create.StateFlags);
            Ready(after, "B", again);
            Assert.True(after.Registry.TryGet(again, out e));
            Assert.Equal("B", e.Owner);
            EntityOutboundMessage told = Assert.Single(Say(after, "B", new LiveVehicleAct { NetId = again, Seq = 1000, Fuel = 254 }));
            Assert.True(Snet2LiveWire.TryDecode(told.Payload, out LiveVehicleAct act));
            Assert.Equal(("B", again, (byte)100, (byte)50, "ABC  123", LiveVehicleFlags.RoofDown), (told.PlayerId, act.NetId, act.Fuel, act.Dirt, act.Plate, act.Flags));
            Assert.Contains(after.Hub.Tick(_now += 600).Messages, m => m.Tag == (byte)Snet2Tag.VehicleShape && m.PlayerId == "B");
            Assert.Equal((byte)100, after.Hub.StateOf(again)!.Fuel);
            Assert.Empty(Say(after, "B", new LiveVehicleAct { NetId = again, Seq = 1001, Fuel = 90 }));  // now it is the one who knows
            Assert.Equal((byte)90, after.Hub.StateOf(again)!.Fuel);
            Assert.True(after.Hub.Tick(_now += 600).IsEmpty);

            Assert.Equal(0, ParkedCars.Put(kept, new World().Registry, null, _now, Noon.AddDays(2)).Cars);  // it was too long ago
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void WhoInheritsACarThatIsAlreadyInItsGame_IsNotToldAgain()
    {
        var w = new World();
        Enter(w, "A", 0);
        Enter(w, "B", 10);
        uint car = Drive(w, "A", 0);
        Ready(w, "B", car);
        Assert.Single(Say(w, "A", new LiveVehicleAct { NetId = car, Seq = 1, Fuel = 200 }));
        w.Registry.RemovePeer("A", _now);
        Assert.True(w.Registry.TryGet(car, out EntityView e));
        Assert.Equal("B", e.Owner);
        Assert.True(w.Hub.Tick(_now += 600).IsEmpty);
        Assert.Empty(Say(w, "B", new LiveVehicleAct { NetId = car, Seq = 2, Fuel = 190 }));
        Assert.Equal((byte)190, w.Hub.StateOf(car)!.Fuel);
    }

    [Fact]
    public void WhatAScriptSaysOfACarThatNobodyMoves_WaitsForWhoeverTakesIt()
    {
        var w = new World();
        (uint car, _) = w.Registry.CreateScripted("r", Snet2EntityKind.Vehicle, 0x1234567890ABCDEF, 0, 0, 0, 0, 0, _now);
        w.Hub.Amend(car, a => a with { Fuel = 30 });
        Enter(w, "A", 5);
        Ready(w, "A", car);
        EntityOutboundMessage told = Assert.Single(w.Hub.Tick(_now += 600).Messages);
        Assert.True(Snet2LiveWire.TryDecode(told.Payload, out LiveVehicleAct act));
        Assert.Equal(("A", (byte)30, (byte)255), (told.PlayerId, act.Fuel, act.Tank));
    }

    [Fact]
    public async Task ARestart_KeepsThem_AndTheOrderTurnsThemOff()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "all");
        string path = Path.Combine(Path.GetTempPath(), $"ss-keep-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Assert.Equal(Day, srv.Config.KeepCarsMinutes);
            long now = Environment.TickCount64;
            srv.Relay.Entities.UpdatePeer(new EntityPeerUpdate("A", 0, 0, 0, 0, -1, 0, Capable: true), now);
            srv.Relay.Entities.HandleSpawn("A", new Snet2EntitySpawnReq { RequestId = 1, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 0x77, X = 2, Health = 900 }, now);
            uint car = srv.Relay.Entities.GetAll().Single().NetId;
            srv.Relay.Entities.UpdatePeer(new EntityPeerUpdate("A", 0, 2, 0, 0, 0, car, Capable: true), now);
            await srv.RestartAsync();
            EntityView e = Assert.Single(srv.Relay.Entities.GetAll());
            Assert.Equal((0x77UL, 2.0, ""), (e.ModelHash, e.X, e.Owner));

            Assert.True(Run("/keepcars off"));
            Assert.Equal(0, ServerConfigStore.Load(path).KeepCarsMinutes);
            await srv.RestartAsync();
            Assert.Empty(srv.Relay.Entities.GetAll());
            Assert.True(Run("/keepcars 90"));
            Assert.Equal(90, ServerConfigStore.Load(path).KeepCarsMinutes);
            Assert.True(Run("/keepcars on"));
            Assert.Equal(Day, srv.Config.KeepCarsMinutes);
        }
        finally { File.Delete(path); }
    }
}
