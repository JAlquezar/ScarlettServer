using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The traffic that gets stuck, and the dimensions with their own traffic, people and police.</summary>
public sealed class StreetsTests
{
    private long _now = 100_000;
    private uint _request, _sequence;
    private readonly Dictionary<uint, (double X, uint Driver)> _cars = [];

    private EntityRegistry New(bool clears = true)
    {
        var r = new EntityRegistry(new EntityRegistryOptions { SpawnsPerSecond = 1000, SnapshotsPerSecond = 100_000 }) { ClearsJams = clears };
        r.SetMode(EntityAuthorityMode.All);
        return r;
    }

    private void Place(EntityRegistry r, string id, double x, int bucket = 0) => r.UpdatePeer(new EntityPeerUpdate(id, bucket, x, 80, 0, -1, 0, true, false), _now);

    private Snet2SpawnPermit Ask(EntityRegistry r, string id, double x, Snet2EntityKind kind = Snet2EntityKind.Vehicle, Snet2SpawnFlags flags = 0)
    {
        EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = ++_request, Kind = kind, Origin = Snet2EntityOrigin.Ambient, Flags = (ushort)flags, ModelHash = 0x77, X = x, Y = 80, Health = 1000 }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        return permit;
    }

    private uint Car(EntityRegistry r, double x, bool driven = true)
    {
        uint car = Ask(r, "A", x).NetId, driver = driven ? Ask(r, "A", x, Snet2EntityKind.Ped, Snet2SpawnFlags.Seated).NetId : 0;
        Assert.True(car != 0 && (driver != 0 || !driven));
        _cars[car] = (x, driver);
        return car;
    }

    /// <summary>Everybody says where they are, and the cars that "moving" names go on.</summary>
    private void Wait(EntityRegistry r, int seconds, params uint[] moving)
    {
        for (int i = 0; i < seconds * 2; i++, _now += 500)
        {
            foreach ((uint id, (double x, uint driver)) in _cars.ToArray())
            {
                if (!r.TryGet(id, out EntityView e)) { _cars.Remove(id); continue; }
                double at = moving.Contains(id) ? x + (i % 40) : x;
                r.HandleSnapshot("A", new Snet2EntitySnapshot { NetId = id, OwnerEpoch = e.OwnerEpoch, Sequence = ++_sequence, X = at, Y = 80, Health = 900, SeatOccupants = driver != 0 ? [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = driver }] : [] }, _now);
            }
            Place(r, "A", 1000);
            Place(r, "B", 990);
            r.Tick(_now);
        }
    }

    [Fact]
    public void AJam_IsUndoneFromTheFront_AndOneThatMovesOrIsNearStays()
    {
        EntityRegistry r = New();
        Wait(r, 2);
        uint[] jam = [.. Enumerable.Range(0, 5).Select(i => Car(r, 1150 + 8 * i))];
        uint moving = Car(r, 1110), parked = Car(r, 1120, driven: false), near = Car(r, 1040);
        Wait(r, 50, moving);
        Assert.All(jam, id => Assert.True(r.TryGet(id, out _)));
        Wait(r, 13, moving);
        // One at a time: the rest may go on without it. With fewer than four they wait as one that is alone.
        Assert.InRange(jam.Count(id => r.TryGet(id, out _)), 3, 4);
        Wait(r, 30, moving);
        Assert.Equal(3, jam.Count(id => r.TryGet(id, out _)));
        Wait(r, 60, moving);
        Assert.Equal(0, jam.Count(id => r.TryGet(id, out _)));
        Assert.All(new[] { moving, parked, near }, id => Assert.True(r.TryGet(id, out _)));
        Assert.Equal(5, r.Counters.Unstuck);
    }

    [Fact]
    public void OneLeftInTheRoad_GoesLater_AndWithTheOptionOffNothingGoes()
    {
        EntityRegistry r = New();
        Wait(r, 2);
        uint left = Car(r, 1150);
        Wait(r, 20);
        _cars[left] = (1150, 0);
        Wait(r, 260);
        Assert.True(r.TryGet(left, out _));
        Wait(r, 30);
        Assert.False(r.TryGet(left, out _));

        r = New(clears: false);
        Wait(r, 2);
        uint[] jam = [.. Enumerable.Range(0, 5).Select(i => Car(r, 1150 + 8 * i))];
        Wait(r, 200);
        Assert.All(jam, id => Assert.True(r.TryGet(id, out _)));
    }

    [Fact]
    public void ADimensionWithoutTraffic_RefusesIt_AndTheStreetOfTheRestStaysFull()
    {
        EntityRegistry r = New();
        Wait(r, 2);
        uint car = Car(r, 1020);
        uint walker = Ask(r, "A", 1030, Snet2EntityKind.Ped).NetId;
        Assert.NotEqual(0u, walker);
        r.SetEmpty(5, traffic: true, people: true);
        Wait(r, 1);
        Assert.True(r.TryGet(car, out _) && r.TryGet(walker, out _));
        for (int i = 0; i < 6; i++, _now += 500) { Place(r, "C", 1000, 5); Place(r, "D", 1010, 5); Place(r, "A", 1000); Place(r, "B", 990); r.Tick(_now); }
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Ask(r, "C", 1010).Result);
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Ask(r, "D", 1010).Result);
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Ask(r, "C", 1010, Snet2EntityKind.Ped).Result);
        r.SetEmpty(0, traffic: false, people: true);
        Wait(r, 1);
        Assert.True(r.TryGet(car, out _));
        Assert.False(r.TryGet(walker, out _));
        // Whoever travels in a car is traffic.
        Assert.NotEqual(0u, Ask(r, "A", 1020, Snet2EntityKind.Ped, Snet2SpawnFlags.Seated).NetId);
        r.SetEmpty(5, traffic: false, people: false);
        Assert.NotEqual(Snet2SpawnPermitResult.NotSpawner, new[] { Ask(r, "C", 1010).Result, Ask(r, "D", 1010).Result }.Min());
    }

    [Fact]
    public void APlaceWithoutTraffic_IsOnlyThatPlace()
    {
        EntityRegistry r = New();
        Wait(r, 2);
        uint inside = Car(r, 1020), outside = Car(r, 1090);
        uint walker = Ask(r, "A", 1030, Snet2EntityKind.Ped).NetId;
        r.SetEmptyAreas([new StreetArea(0, 1020, 80, 0, 40, NoTraffic: true, NoPeople: false), new StreetArea(5, 1090, 80, 0, 40, true, true)]);
        Wait(r, 1);
        Assert.False(r.TryGet(inside, out _));
        Assert.True(r.TryGet(outside, out _) && r.TryGet(walker, out _));
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Ask(r, "A", 1025).Result);
        Assert.NotEqual(0u, Ask(r, "A", 1025, Snet2EntityKind.Ped).NetId);
        Assert.NotEqual(0u, Ask(r, "A", 1100).NetId);
        r.SetEmptyAreas([]);
        Assert.NotEqual(0u, Ask(r, "A", 1025).NetId);
    }

    [Fact]
    public async Task TheResourcesSayHowEachDimensionIs_AndItIsAsBeforeWithoutThem()
    {
        var log = new List<string>();
        bool Said(string text) { lock (log) return log.Any(l => l.Contains(text)); }
        string All() { lock (log) return string.Join("\n", log); }
        await using var srv = new UdpTestServer(c => { }, host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            foreach ((string name, string script) in new[] { ("a", """
                SetRoutingBucketPopulationEnabled(7, false)
                ScarlettSetPopulation(0, 0.5, nil, true)
                RegisterCommand('more', function()
                    print('more', ScarlettSetPopulation(0, nil, nil, nil), ScarlettSetPopulation(-1, 0.0), ScarlettSetPopulation(7, 9.0, 0.25, false))
                    SetPlayerRoutingBucket(GetPlayers()[1], 7)
                end)
                local concert = ScarlettAddPopulationArea(vector3(100.0, 20.0, 5.0), 80.0, 0.0, 0.5)
                local race = ScarlettAddPopulationArea(1.0, 2.0, 3.0, 10.0, 0, nil, 7)
                print('places', concert, race, ScarlettAddPopulationArea(1.0, 2.0, 3.0, 0.0, 0), ScarlettAddPopulationArea(1.0, 2.0, 3.0, 9000.0, 0))
                RegisterCommand('less', function() print('less', ScarlettRemovePopulationArea(concert), ScarlettRemovePopulationArea(concert)) end)
                """), ("b", "ScarlettSetPopulation(7, 0.75) RegisterCommand('theirs', function() print('theirs', ScarlettRemovePopulationArea(2)) end)") })
            {
                string dir = Path.Combine(host.Resources.DirectoryPath, name);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
                File.WriteAllText(Path.Combine(dir, "s.lua"), script);
            }
        });
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        uint sequence = 0;
        c.Extra = () => [(Movement("p", ++sequence, 100), false)];
        string? Of(int bucket) => c.State(ScriptWorld.GlobalBag, ScriptWorld.PopulationKey + (bucket == 0 ? "" : ":" + bucket));
        static string Is(double traffic, double people, int police) => ScriptClient.Show(new MpWriter().Array(3).Number(traffic).Number(people).Int(police).ToArray());
        await c.Until(() => Of(0) == Is(0.5, -1, 1) && Of(7) == Is(0, 0, -1), "it was not told: " + Of(0) + " " + Of(7) + "\n" + All());
        string? Areas() => c.State(ScriptWorld.GlobalBag, ScriptWorld.PopulationAreasKey);
        static void Area(MpWriter w, int bucket, double x, double y, double z, double metres, double traffic, double people) =>
            w.Array(7).Int(bucket).Number(x).Number(y).Number(z).Number(metres).Number(traffic).Number(people);
        MpWriter two = new MpWriter().Array(2), one = new MpWriter().Array(1);
        Area(two, 0, 100, 20, 5, 80, 0, 0.5);
        foreach (MpWriter w in new[] { two, one }) Area(w, 7, 1, 2, 3, 10, 0, -1);
        await c.Until(() => Said("places\t1\t2\tnil\tnil") && Areas() == ScriptClient.Show(two.ToArray()), "the places: " + Areas() + "\n" + All());
        ConsoleCommandProcessor.TryExecute("/less", srv.Host, srv.Config);
        ConsoleCommandProcessor.TryExecute("/theirs", srv.Host, srv.Config);
        await c.Until(() => Said("less\ttrue\tfalse") && Said("theirs\tfalse") && Areas() == ScriptClient.Show(one.ToArray()), "one place less: " + Areas() + "\n" + All());
        ConsoleCommandProcessor.TryExecute("/more", srv.Host, srv.Config);
        await c.Until(() => Said("more\ttrue\tfalse\ttrue") && Of(0) == "c0" && Of(7) == Is(0.75, 0.25, 0) && c.State(ScriptWorld.PlayerBag + c.Number, ScriptWorld.BucketKey) == "07", "it did not change: " + Of(7) + "\n" + All());
        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => Of(7) == Is(0.75, -1, -1), "what a resource said stays without it: " + Of(7));
        await c.Until(() => Areas() == "c0", "its places stay without it: " + Areas());
    }
}
