using System.Text.Json;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Traffic for players at the speed of a highway, and what the log says of it.</summary>
public sealed class EntityMotionTests
{
    private long _now = 100_000;
    private uint _request;
    private readonly List<JsonElement> _lines = [];

    private EntityRegistry New(EntityRegistryOptions? options = null)
    {
        var r = new EntityRegistry(options ?? new EntityRegistryOptions { SpawnsPerSecond = 1000 })
        {
            Journal = new EntityJournal(line => _lines.Add(JsonDocument.Parse(line).RootElement.Clone()), () => _now),
        };
        r.SetMode(EntityAuthorityMode.All);
        return r;
    }

    private void Place(EntityRegistry r, string id, double x, double y = 80) =>
        r.UpdatePeer(new EntityPeerUpdate(id, 0, x, y, 0, -1, 0, true, false), _now);

    /// <summary>Two seconds on the road, until "x". The others stay where they were.</summary>
    private void Drive(EntityRegistry r, string id, double x, double speed)
    {
        for (int ms = 2000; ms >= 0; ms -= 50)
        {
            Place(r, id, x - speed * ms / 1000);
            r.Tick(_now);
            _now += 50;
        }
    }

    private Snet2SpawnPermit Spawn(EntityRegistry r, string id, double x, Snet2EntityOrigin origin = Snet2EntityOrigin.Ambient)
    {
        EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = ++_request, Kind = Snet2EntityKind.Vehicle, Origin = origin, ModelHash = 0x77, X = x, Y = 80, Health = 1000 }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        return permit;
    }

    private static bool Sees(EntityRegistry r, uint net, string id) => r.TryGet(net, out EntityView e) && e.Scope.Contains(id);
    private IEnumerable<JsonElement> Said(string what) => _lines.Where(l => l.GetProperty("ev").GetString() == what);

    [Theory]
    [InlineData(0, false)]
    [InlineData(50, true)]
    public void AFullQuota_AtSpeed_WhatStaysBehindGivesItsPlaceToWhatComes(double speed, bool taken)
    {
        EntityRegistry r = New(new EntityRegistryOptions { SpawnsPerSecond = 1000, AmbientVehiclesPerOwner = 3 });
        Drive(r, "A", 1000, speed);
        uint near = Spawn(r, "A", 1000 - 45).NetId, behind = Spawn(r, "A", 1000 - 90).NetId, ahead = Spawn(r, "A", 1000 + 190).NetId;
        Assert.DoesNotContain(0u, new[] { near, behind, ahead });
        Assert.Equal(taken ? Snet2SpawnPermitResult.Granted : Snet2SpawnPermitResult.Quota, Spawn(r, "A", 1000 + 150).Result);
        Assert.Equal(!taken, r.TryGet(behind, out _));
        // What is ahead has more future than what is beside, and what is beside is in sight.
        Assert.True(r.TryGet(ahead, out _));
        Assert.True(r.TryGet(near, out _));
        Assert.Equal(Snet2SpawnPermitResult.Quota, Spawn(r, "A", 1000 + 150).Result);
        if (taken) Assert.Equal("gave its place", Assert.Single(Said("despawn")).GetProperty("why").GetString());
    }

    [Fact]
    public void AFullQuota_WhatSomebodyElseHasNear_StaysAlthoughItsOwnerLeavesIt()
    {
        EntityRegistry r = New(new EntityRegistryOptions { SpawnsPerSecond = 1000, AmbientVehiclesPerOwner = 1 });
        Place(r, "B", 900);
        Drive(r, "A", 1000, 50);
        uint behind = Spawn(r, "A", 910).NetId;
        Assert.Equal(Snet2SpawnPermitResult.Quota, Spawn(r, "A", 1150).Result);
        Assert.True(r.TryGet(behind, out _));
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(50, true, false)]
    public void WhatComesIsToldEarlier_AndWhatWasPassedLeavesSooner(double speed, bool farAhead, bool farBehind)
    {
        EntityRegistry r = New();
        Place(r, "Ahead", 1310);
        Place(r, "Behind", 810);
        r.Tick(_now += 500);
        uint ahead = Spawn(r, "Ahead", 1300).NetId, behind = Spawn(r, "Behind", 820).NetId;
        Drive(r, "A", 1000, speed);
        Assert.Equal((farAhead, farBehind), (Sees(r, ahead, "A"), Sees(r, behind, "A")));
        // Never from the other end of the city, however fast one goes.
        Drive(r, "A", 1300 - 340, speed);
        Assert.False(Sees(r, ahead, "A"));
    }

    [Fact]
    public void AJump_IsNotSpeed()
    {
        EntityRegistry r = New();
        Place(r, "Ahead", 5310);
        r.Tick(_now += 500);
        uint ahead = Spawn(r, "Ahead", 5300).NetId;
        Drive(r, "A", 1000, 0);
        Place(r, "A", 5000);  // a teleport
        r.Tick(_now += 500);
        Assert.False(Sees(r, ahead, "A"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(50, true)]
    public void TheCellsOfTheWay_AreTakenBeforeArriving(double speed, bool taken)
    {
        EntityRegistry r = New();
        Drive(r, "A", 1000, speed);
        // From 1280 to 1440: 280 meters ahead.
        Assert.Equal(taken, Said("take").Any(l => (l.GetProperty("cx").GetInt32(), l.GetProperty("cy").GetInt32()) == (8, 0)));
    }

    [Fact]
    public void TheLog_TellsTheWholeLifeOfAVehicle()
    {
        EntityRegistry r = New();
        Place(r, "player-one", 70);  // nearer to the middle of the cell: the traffic of there is theirs
        Place(r, "player-two", 30);
        r.Tick(_now += 500);
        string net = $"0x{Spawn(r, "player-one", 40).NetId:X}";
        r.Tick(_now += 500);
        JsonElement create = Said("create").Single(l => l.GetProperty("who").GetString() == "player-t");
        Assert.Equal((net, "car", 10.0, "player-o"), (create.GetProperty("net").GetString(), create.GetProperty("tag").GetString(), create.GetProperty("d").GetDouble(), create.GetProperty("own").GetString()));
        uint id = Convert.ToUInt32(net, 16);
        r.HandleState("player-two", [new Snet2EntityStateItem(id, 1, Snet2EntityStateKind.Ready)], _now);
        Assert.Single(Said("ready"));
        // The owner leaves: it changes hands, and later nobody has it.
        r.RemovePeer("player-one", _now);
        JsonElement owner = Assert.Single(Said("owner"));
        Assert.Equal(("player-t", "player-o"), (owner.GetProperty("own").GetString(), owner.GetProperty("before").GetString()));
        r.RemovePeer("player-two", _now);
        for (int i = 0; i < 200 && r.Count > 0; i++) r.Tick(_now += 500);
        Assert.Equal(net, Assert.Single(Said("despawn")).GetProperty("net").GetString());
        // The same number of the request in the game and here, also when the answer is no.
        Place(r, "player-one", 0);
        Assert.NotEqual(Snet2SpawnPermitResult.Granted, Spawn(r, "player-one", 2000).Result);
        JsonElement no = Assert.Single(Said("refused"));
        Assert.Equal((_request, "NotSpawner"), (no.GetProperty("rq").GetUInt32(), no.GetProperty("why").GetString()));
        Assert.All(_lines, l => Assert.Equal("server", l.GetProperty("at").GetString()));
    }

    [Fact]
    public void ThePhotoOfTheWorld_HasEverythingOncePerSecond()
    {
        EntityRegistry r = New();
        Place(r, "player-one", 0);
        r.Tick(_now += 500);
        uint net = Spawn(r, "player-one", 20).NetId;
        _lines.Clear();
        for (int i = 0; i < 40; i++) r.Tick(_now += 50);
        Assert.InRange(Said("view").Count(), 2, 3);
        JsonElement view = Said("view").Last(), car = Assert.Single(view.GetProperty("cars").EnumerateArray());
        Assert.Equal((net & 0xFFFFF, "player-o", 20.0), (car[0].GetUInt32(), view.GetProperty("owners")[car[1].GetInt32()].GetString(), car[2].GetDouble()));
        Assert.Equal("player-o", Assert.Single(view.GetProperty("players").EnumerateArray())[0].GetString());
    }
}
