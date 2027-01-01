using System.Globalization;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The police of the roleplay with the cars of the street, and searching whoever is dead or gave up there.</summary>
public sealed class StreetRoleplayTests
{
    private const string Helper = """
        RegisterCommand('tsearch', function(_, a) print('asked', exports['scarlett-roleplay']:SearchBody(tonumber(a[1]), tonumber(a[2]))) end)
        RegisterCommand('thands', function(_, a) print('hands', ScarlettPedTasks(tonumber(a[1]), { { hands = true } })) end)
        RegisterCommand('tkind', function(_, a) print('kind', GetEntityPopulationType(tonumber(a[1])), GetEntityHealth(tonumber(a[1]))) end)
        RegisterCommand('tmake', function(_, a) print('made', CreatePed(4, 0x2234567812345678, 101.0, 0.0, 0.0, 0.0, true, true)) end)
        AddEventHandler('scarlett:bodySearched', function(player, ped, cash, things) print('searched', player, ped, type(cash), type(things)) end)
        """;

    private static CoreBench Open() => new("scarlett scarlett-roleplay scarlett-city", c => c.EntityAuthority = "all",
        ("server.cfg", "setr scarlett_language en\nset scarlett_needs off\nset scarlett_roleplay_minute 15000\n"),
        ("street/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\nserver_script 's.lua'\n"), ("street/s.lua", Helper));

    private static EntityClient Game(string id) => new(id) { CreateDelayMs = 0 };

    private static async Task<uint> MakeAsync(CoreBench s, EntityClient game, Snet2EntityKind kind, double x, double y, ushort model = 1)
    {
        uint[] before = [.. game.Copies.Keys];
        Assert.True(await s.Until(() => game.ShareAmbient && game.OwnCells.Count > 0, 8000), "what is in the street is not registered");
        game.RequestSpawn(0x2234567800000000u + model, x, y, 0, 0, Snet2EntityOrigin.Ambient, kind);
        Assert.True(await s.Until(() => game.Copies.Values.Any(c => !before.Contains(c.NetId) && c.Ready), 8000), "it was not made");
        return game.Copies.Keys.Except(before).Single();
    }

    private static string? List(CoreBench.Person p, uint id) => p.Client.State(ScriptWorld.EntityBag + id.ToString(CultureInfo.InvariantCulture), ScriptWorld.TasksKey);

    [Fact]
    public async Task ThePolice_StopsACar_TellsItsDriverWhatToDo_AndLetsThemGo()
    {
        await using CoreBench s = Open();
        EntityClient game = Game("cop");
        CoreBench.Person cop = await s.EnterAsync("cop", "Cop", 10, game: game);
        await cop.Told("Only who is working as police", "/pullover");
        s.Do("/setjob cop police 1");
        await cop.Told("Police: you are now Cadet");
        await cop.Told("You are working", "/duty");
        Assert.True(await s.Until(() => cop.Events("scarlett-roleplay:police").Any(e => e.Count > 0 && e[0] is not null)), "the police is not offered to stop cars");
        await cop.Told("no car of the street in front", "/pullover");

        uint car = await MakeAsync(s, game, Snet2EntityKind.Vehicle, 10, -14), driver = await MakeAsync(s, game, Snet2EntityKind.Ped, 10, -14);
        void Sits(bool inside)
        {
            game.Copies[car].PedSeats = inside ? [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = driver }] : [];
            game.Copies[driver].LinkedNetId = inside ? car : 0;
        }
        EntityView? Seen(uint id) => s.Server.Relay.Entities.TryGet(id, out EntityView? e) ? e : null;
        Sits(true);
        Assert.True(await s.Until(() => Seen(driver)?.ParentNetId == car), "nobody drives it");
        await cop.Told("no car of the street in front", "/pullover");  // it is behind
        game.SetPose(car, 10, 10, 0, 0, 0, 0);
        game.SetPose(driver, 10, 10, 0, 0, 0, 0);
        Assert.True(await s.Until(() => Seen(car)?.Y > 9), "it did not move");
        await cop.Told("You tell them to stop", "/pullover");
        Assert.True(await s.Until(() => List(cop, driver) is { Length: > 2 }), "its driver is not told");
        cop.Client.Emit(ScriptWorld.TaskSaidEvent, new MpWriter().Array(5).Int(driver).Int(1).Int(0).Bool(true).Text(""));
        await cop.Told("It has stopped");

        await cop.Opens("pullover", "Stopped car");
        Assert.Equal(["Out of the car", "Hands up", "On the ground", "Search", "Let them go"], cop.Labels);
        Assert.Equal("true", $"{cop.Option("Search")["off"]}".ToLowerInvariant());
        await cop.Picks("Hands up", "Stopped car");
        Sits(false);
        Assert.True(await s.Until(() => Seen(driver)?.ParentNetId == 0), "it is still inside");
        cop.Client.Emit(ScriptWorld.TaskSaidEvent, new MpWriter().Array(5).Int(driver).Int(2).Int(0).Bool(true).Text(""));
        await s.Quiet(500);
        game.SetPose(driver, 10, 1, 0, 0, 0, 0);
        Assert.True(await s.Until(() => Seen(driver)?.Y < 2), "it did not come");
        await cop.Opens("pullover", "Stopped car");
        Assert.NotEqual("true", $"{cop.Option("Search")["off"]}".ToLowerInvariant());
        await cop.Told("You are searching", () => { cop.Pick("Search"); return Task.CompletedTask; });
        await s.Say($"searched\t1\t{driver}\tnumber\ttable");

        await cop.Opens("pullover", "Stopped car");
        await cop.Told("They go on their way", () => { cop.Pick("Let them go"); return Task.CompletedTask; });
        Assert.True(await s.Until(() => s.Server.Relay.Entities.OrphanModeOf(driver) == EntityOrphanMode.Stays && List(cop, driver) is { } l && l.Length > 2), "it does not go back to its car");
        Sits(true);
        Assert.True(await s.Until(() => Seen(driver)?.ParentNetId == car), "it did not get in");
        cop.Client.Emit(ScriptWorld.TaskSaidEvent, new MpWriter().Array(5).Int(driver).Int(3).Int(0).Bool(true).Text(""));
        Assert.True(await s.Until(() => s.Server.Relay.Entities.OrphanModeOf(car) == EntityOrphanMode.Usual), "it is never traffic again");

        // Who leaves the work leaves the car too, and it can be switched off.
        await cop.Told("You tell them to stop", "/pullover");
        await cop.Told("You are no longer working", "/duty");
        Assert.True(await s.Until(() => s.Server.Relay.Entities.OrphanModeOf(car) == EntityOrphanMode.Usual, 6000), "it stays there for good");
        await cop.Told("You are working", "/duty");
        s.Do("/set scarlett_street_stops off");
        await cop.Told("This is off", "/pullover");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheDeadOfTheStreet_AreSearchedOnce_AndItIsNotALiving()
    {
        await using CoreBench s = Open();
        EntityClient game = Game("ana");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 100, game: game);
        long before = s.Money("ana").Cash;
        await ana.Told("nobody to search near", "/search");
        uint alive = await MakeAsync(s, game, Snet2EntityKind.Ped, 101, 0), far = await MakeAsync(s, game, Snet2EntityKind.Ped, 120, 0);
        game.Copies[far].Health = 0;
        Assert.True(await s.Until(() => s.Server.Relay.Entities.TryGet(far, out EntityView? e) && e.Dead), "it did not die");
        s.Do($"/tkind {far}");
        await s.Say("kind\t5\t0");
        foreach (uint one in new[] { alive, far })
        {
            int asked = s.Log.Count(l => l.Contains("asked\tfalse\tfar"));
            s.Do($"/tsearch 1 {one}");
            Assert.True(await s.Until(() => s.Log.Count(l => l.Contains("asked\tfalse\tfar")) > asked), "who is alive, or far away, is searched");
        }
        s.Do("/tmake");
        await s.Say("made\t");
        string made = s.Log.Last(l => l.Contains("made\t")).Split('\t')[1].Trim();
        s.Do($"/thands {made}");
        await s.Say("hands\ttrue");
        s.Do($"/tsearch 1 {made}");
        await s.Say("asked\tfalse\twho");

        game.Copies[alive].Health = 0;
        Assert.True(await s.Until(() => s.Server.Relay.Entities.TryGet(alive, out EntityView? e) && e.Dead), "it did not die");
        await ana.Told("You are searching", "/search");
        Assert.True(await s.Until(() => ana.Events("scarlett-roleplay:searching").Any()), "nobody sees that they search");
        await s.Say($"searched\t1\t{alive}");
        Assert.InRange(s.Money("ana").Cash - before, 0, 60);
        s.Do($"/tsearch 1 {alive}");
        await ana.Told("Somebody has already searched here");

        for (ushort i = 2; i < 10; i++)
        {
            uint body = await MakeAsync(s, game, Snet2EntityKind.Ped, 101, 1, i);
            game.Copies[body].Health = 0;
            Assert.True(await s.Until(() => s.Server.Relay.Entities.TryGet(body, out EntityView? e) && e.Dead), "it did not die");
            s.Do($"/tsearch 1 {body}");
            if (i < 9) await s.Say($"searched\t1\t{body}"); else await ana.Told("You have searched enough for now");
        }
        Assert.InRange(s.Money("ana").Cash - before, 0, 250);
        s.Do("/set scarlett_street_bodies off");
        await ana.Told("This is off", "/search");
        Assert.True(await s.Until(() => !game.ShareAmbient, 6000), "the street of a player alone goes on being registered for nothing");
        Assert.Empty(s.Complaints);
    }
}
