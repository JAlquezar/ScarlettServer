using System.Globalization;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The traffic of the street that a resource stops, orders around and lets go. The game of a player made it, and another one may end up moving it.</summary>
public sealed class StreetPeopleTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\nserver_script 's.lua'\n";
    private const string Script = """
        ScarlettWatchStreet(true)
        AddEventHandler('scarlett:task', function(_, what, step, word, why) print('told', what, step, word, why) end)
        RegisterCommand('snear', function(_, a)
            local all = ScarlettGetStreetCars(100.0, 0.0, 0.0, a[1] and tonumber(a[1]) + 0.0)
            print('near', #all, all[1] and all[1].car, all[1] and all[1].driver, all[1] and math.floor(all[1].distance + 0.5), all[1] and all[1].busy)
        end)
        RegisterCommand('sstop', function(_, a) print('stop', ScarlettStopStreetCar(tonumber(a[1]))) end)
        RegisterCommand('sfree', function(_, a) print('free', ScarlettFreeStreetCar(tonumber(a[1]))) end)
        RegisterCommand('sout', function(_, a) print('out', ScarlettPedTasks(tonumber(a[1]), { { leave = true }, { stay = true } })) end)
        RegisterCommand('sgo', function(_, a) print('go', ScarlettPedTasks(tonumber(a[1]), { drive = vector3(300.0, 0.0, 0.0), speed = 12.0 })) end)
        """;

    private uint _car, _driver;

    private sealed class Game(string id) { public EntityClient Entities { get; } = new(id) { CreateDelayMs = 0 }; public CoreBench.Person Who = null!; }

    private static async Task<Game> EnterAsync(CoreBench s, string id, double x)
    {
        var g = new Game(id);
        g.Who = await s.EnterAsync(id, id, x, game: g.Entities);
        return g;
    }

    /// <summary>A server, a player and a car of the street with somebody at the wheel, that their game makes.</summary>
    private async Task<(CoreBench, Game)> OpenAsync(params (string, string)[] more)
    {
        CoreBench s = new("street thief", c => c.EntityAuthority = "all", [("street/fxmanifest.lua", Manifest), ("street/s.lua", Script), .. more]);
        Game a = await EnterAsync(s, "a", 100);
        Assert.True(await s.Until(() => a.Entities.ShareAmbient && a.Entities.OwnCells.Count > 0, 8000), "the game of the player makes no traffic");
        a.Entities.RequestSpawn(0xC5DFEB180225A12A, 110, 0, 0, 0, Snet2EntityOrigin.Ambient);
        a.Entities.RequestSpawn(0x2234567812345678, 110, 0, 0, 0, Snet2EntityOrigin.Ambient, Snet2EntityKind.Ped);
        Assert.True(await s.Until(() => a.Entities.Copies.Values.Count(c => c.Ready && a.Entities.IsMine(c)) == 2, 8000), "there is no traffic");
        _car = a.Entities.Copies.Values.Single(c => c.Kind == Snet2EntityKind.Vehicle).NetId;
        _driver = a.Entities.Copies.Values.Single(c => c.Kind == Snet2EntityKind.Ped).NetId;
        Sits(a, true);
        Assert.True(await s.Until(() => Seen(s, _driver)?.ParentNetId == _car), "nobody drives it");
        return (s, a);
    }

    private static EntityView? Seen(CoreBench s, uint id) => s.Server.Relay.Entities.TryGet(id, out EntityView? e) ? e : null;
    private void Sits(Game g, bool inside)
    {
        g.Entities.Copies[_car].PedSeats = inside ? [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = _driver }] : [];
        g.Entities.Copies[_driver].LinkedNetId = inside ? _car : 0;
    }
    private string? List(Game g) => g.Who.Client.State(ScriptWorld.EntityBag + _driver.ToString(CultureInfo.InvariantCulture), ScriptWorld.TasksKey);
    private void Says(Game g, long series, long done, bool well = true) => g.Who.Client.Emit(ScriptWorld.TaskSaidEvent, new MpWriter().Array(5).Int(_driver).Int(series).Int(done).Bool(well).Text(""));
    private string Steps(int series, params PedTaskStep[] steps) => ScriptClient.Show(PedTaskStep.Write(series, ScriptWorld.TaskStreet, steps));
    private EntityOrphanMode Kept(CoreBench s, uint id) => s.Server.Relay.Entities.OrphanModeOf(id);

    [Fact]
    public async Task ACarOfTheStreet_IsFound_Stopped_AndLetGo()
    {
        (CoreBench s, Game a) = await OpenAsync();
        await using CoreBench _ = s;
        s.Do("/snear");
        await s.Say($"near\t1\t{_car}\t{_driver}\t10\tfalse");
        s.Do("/snear 5");
        await s.Say("near\t0\tnil");

        s.Do($"/sstop {_car}");
        await s.Say($"stop\ttrue\t{_driver}");
        string list = Steps(1, new PedTaskStep(PedTask.Pull, Car: _car), new PedTaskStep(PedTask.Stay));
        Assert.True(await s.Until(() => List(a) == list), $"the game was not told: {List(a)}");
        Assert.Equal((EntityOrphanMode.Stays, EntityOrphanMode.Stays), (Kept(s, _car), Kept(s, _driver)));
        s.Do("/snear");
        await s.Say($"near\t1\t{_car}\t{_driver}\t10\ttrue");
        Says(a, 1, 0);
        await s.Say("told\tstep\t1\tpull\tnil");
        s.Do($"/sstop {_car}");  // it already is
        await s.Quiet();
        Assert.Equal(list, List(a));

        s.Do($"/sgo {_driver}");
        Assert.True(await s.Until(() => List(a) == Steps(2, new PedTaskStep(PedTask.Drive, Car: _car, X: 300, Speed: 12, Near: 8))), "it does not go on");
        s.Do($"/sfree {_car}");
        await s.Say("free\ttrue");
        Assert.True(await s.Until(() => List(a) == "c0"), "it is still told what to do");
        Assert.Equal((EntityOrphanMode.Usual, EntityOrphanMode.Usual), (Kept(s, _car), Kept(s, _driver)));
        s.Do($"/sfree {_car}");
        await s.Say("free\tfalse\tnobody has it");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoGotOut_GetsInAgain_BeforeItIsTrafficOnceMore()
    {
        (CoreBench s, Game a) = await OpenAsync();
        await using CoreBench _ = s;
        s.Do($"/sout {_driver}");
        await s.Say("out\ttrue");
        Assert.True(await s.Until(() => List(a) is { Length: > 2 }), "the game was not told");
        Sits(a, false);
        Assert.True(await s.Until(() => Seen(s, _driver)?.ParentNetId == 0 && Seen(s, _car)?.PedSeats.Count == 0), "it is still inside");
        Says(a, 1, 0);
        await s.Say("told\tstep\t1\tleave\tnil");
        s.Do($"/sstop {_car}");
        await s.Say("stop\tfalse\tnobody of the street drives it");

        s.Do($"/sfree {_driver}");
        await s.Say("free\ttrue");
        Assert.True(await s.Until(() => List(a) == Steps(2, new PedTaskStep(PedTask.Enter, Car: _car, Speed: 1, Number: -1, Ms: 30_000))), $"it does not go back to its car: {List(a)}");
        Assert.Equal(EntityOrphanMode.Stays, Kept(s, _car));
        Sits(a, true);
        Assert.True(await s.Until(() => Seen(s, _driver)?.ParentNetId == _car), "it did not get in");
        Says(a, 2, 0);
        await s.Say("told\tdone\t1\tenter\tnil");
        Assert.True(await s.Until(() => Kept(s, _car) == EntityOrphanMode.Usual && Kept(s, _driver) == EntityOrphanMode.Usual), "it is never traffic again");
    }

    [Fact]
    public async Task WhoeverTakesItOver_GoesOnStoppingIt()
    {
        (CoreBench s, Game a) = await OpenAsync();
        await using CoreBench _ = s;
        Game b = await EnterAsync(s, "b", 130);
        Assert.True(await s.Until(() => b.Entities.Copies.TryGetValue(_car, out EntityClient.Copy? c) && c.Ready && b.Entities.Copies.TryGetValue(_driver, out c) && c.Ready, 8000), "the other one does not see it");
        s.Do($"/sstop {_car}");
        string list = Steps(1, new PedTaskStep(PedTask.Pull, Car: _car), new PedTaskStep(PedTask.Stay));
        Assert.True(await s.Until(() => List(b) == list), "the other one does not know what it does");
        s.Forget(a.Who);
        s.Server.Relay.DisconnectPlayer("a", "test");
        Assert.True(await s.Until(() => b.Entities.Owns(_car) && b.Entities.Owns(_driver), 8000), "nobody takes it over");
        Assert.Equal(list, List(b));
        Says(b, 1, 0);
        await s.Say("told\tstep\t1\tpull\tnil");
    }

    [Fact]
    public async Task WhatAnotherResourceHas_IsNotTouched_AndWithItsResourceItIsOver()
    {
        (CoreBench s, Game a) = await OpenAsync(("thief/fxmanifest.lua", Manifest), ("thief/s.lua", """
            RegisterCommand('tstop', function(_, a) print('theirs', ScarlettStopStreetCar(tonumber(a[1]))) end)
            RegisterCommand('tfree', function(_, a) print('theirs', ScarlettFreeStreetCar(tonumber(a[1]))) end)
            """));
        await using CoreBench _ = s;
        s.Do("/fullsync tasks off");
        s.Do($"/sstop {_car}");
        await s.Say("stop\tfalse\tthe characters are off");
        s.Do("/fullsync tasks on");
        s.Do($"/sstop {_car}");
        await s.Say("stop\ttrue");
        s.Do($"/tstop {_car}");
        s.Do($"/tfree {_car}");
        Assert.True(await s.Until(() => s.Log.Count(l => l.Contains("theirs\tfalse\tanother resource has it")) == 2), "another resource took it");
        s.Do("/resource stop street");
        Assert.True(await s.Until(() => List(a) is "c0" or null && Kept(s, _car) == EntityOrphanMode.Usual), "it stays there for good");
        s.Do($"/tstop {_car}");
        await s.Say("theirs\ttrue");
    }
}
