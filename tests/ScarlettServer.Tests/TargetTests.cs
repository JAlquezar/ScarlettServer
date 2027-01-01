using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What is chosen by looking at it: the scripts say it on the server, the players know it, and the server looks again at who uses it.</summary>
public sealed class TargetTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\ndependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script 's.lua'\n";

    private const string Bakery = """
        Scarlett.target('oven', { at = vector3(100.0, 0.0, 0.0), label = Scarlett.text('Oven', 'Horno'), use = function(player, what)
            print('oven', player, what.id, what.at.x)
            return { title = 'Oven', options = { { label = 'Bake', action = function() print('baked') return false end } } }
        end })
        Scarlett.target('people', { kind = 'player', reach = 3.0, options = {
            { label = 'Greet', use = function(player, what) print('greets', player, what.player) end },
            { label = 'Rob', note = 'At night', use = function(player, what) print('robs', player, what.player) end } } })
        Scarlett.target('bins', { model = { 'prop_bin_01a', 77 }, label = 'Search', use = function(player, what) print('bin', player, what.at.x, what.entity) end })
        stall = ScarlettPlacePed(0xE35F4C932B2E9C3F, 104.0, 0.0, 0.0, 180.0)
        Scarlett.target('stall', { placed = stall, label = 'Buy', use = function(player, what) print('stall', player, what.placed == stall, what.at.x) end })
        print('no stall', (pcall(Scarlett.target, 'none', { placed = 9999, label = 'Buy' })))
        RegisterCommand('closes', function() ScarlettRemovePlaced(stall) end)
        CreateThread(function()
            car = CreateVehicle(0xE35F4C932B2E9C3F, 103.0, 0.0, 0.0, 0.0)
            while not DoesEntityExist(car) do Wait(0) end
            print('car', NetworkGetNetworkIdFromEntity(car))
            Scarlett.target('boot', { entity = car, label = 'Boot', use = function(player, what) print('boot', player, what.entity == car) end })
            Scarlett.target('any', { kind = 'vehicle', label = 'Look', use = function(player, what) print('looks', player, what.entity == car) end })
            print('ready')
        end)
        print('nothing', (pcall(Scarlett.target, 'bad', { label = 'Bad' })))
        RegisterCommand('less', function() Scarlett.target('oven') end)
        RegisterCommand('hold', function(player) Scarlett.hold(player, true) end)
        """;

    private static MpWriter Use(string key, int option, long thing, double x = 0) => new MpWriter().Array(4).Text(key).Int(option).Int(thing).Vector(x, 0, 0);

    [Fact]
    public async Task WhatIsChosen_IsLookedAtAgainByTheServer()
    {
        await using CoreBench s = new("scarlett target", null, ("bakery/fxmanifest.lua", Manifest), ("bakery/s.lua", Bakery));
        await s.Say("ready");
        await s.Say("nothing\tfalse");
        long car = long.Parse(s.Log.First(l => l.Contains("\tcar\t") || l.Contains("] car\t")).Split('\t')[^1]);
        CoreBench.Person ana = await s.EnterAsync("a", "Ana", 101), bea = await s.EnterAsync("b", "Bea", 102), far = await s.EnterAsync("c", "Cai", 140);
        ana.Client.Emit("target:here", new MpWriter().Array(0));
        string All() => string.Join("\n", ana.Events("target:some").Select(e => e.ToJsonString()));
        Assert.True(await s.Until(() => All() is var t && new[] { "bakery/oven", "bakery/people", "bakery/bins", "bakery/boot", "bakery/any", "\"Oven\"", "At night" }.All(t.Contains)), All());

        void Does(CoreBench.Person who, string key, int option, long thing, double x = 0) => who.Client.Emit("target:use", Use(key, option, thing, x));
        int Times(string text) => s.Log.Count(l => l.Contains(text));
        Does(ana, "bakery/oven", 1, 0);
        await ana.Sees("Oven");  // what "use" answers opens as a menu
        await s.Say($"oven\t{ana.Number}\toven\t100.0");
        ana.Pick("Bake");
        await s.Say("baked");

        Does(ana, "bakery/people", 2, bea.Number);
        await s.Say($"robs\t{ana.Number}\t{bea.Number}");
        await s.Quiet(1000);  // there is a limit for each player
        Does(ana, "bakery/boot", 1, car);
        await s.Say($"boot\t{ana.Number}\ttrue");
        Does(ana, "bakery/any", 1, car);
        await s.Say($"looks\t{ana.Number}\ttrue");
        Does(ana, "bakery/bins", 1, 0, 100);
        await s.Say($"bin\t{ana.Number}\t100.0\tnil");

        await s.Quiet(1000);
        Does(ana, "bakery/stall", 1, 0);
        await s.Say($"stall\t{ana.Number}\ttrue\t104.0");
        await s.Say("no stall\tfalse");

        // From far away, and what is not so.
        Does(far, "bakery/oven", 1, 0);
        Assert.True(await s.Until(() => far.Events("target:far").Any()), "nobody says that it is too far away");
        await s.Quiet(1000);
        int before = s.Log.Length;
        Does(ana, "bakery/people", 1, far.Number);
        Does(ana, "bakery/people", 1, ana.Number);
        Does(ana, "bakery/oven", 2, 0);
        await s.Quiet(1500);
        Does(ana, "bakery/boot", 1, car + 1);
        Does(ana, "bakery/bins", 1, car);
        Does(ana, "other/oven", 1, 0);
        await s.Quiet(1500);
        ana.Client.Emit("target:use", new MpWriter().Array(2).Int(1).Text("x"));
        await s.Quiet();
        Assert.Equal(0, Times("greets"));
        Assert.DoesNotContain(s.Log[before..], l => l.Contains("[script:bakery]"));

        // Whoever is held does nothing with their hands.
        ana.Type("hold");
        await ana.Told("You cannot do that now", () => { Does(ana, "bakery/oven", 1, 0); return Task.CompletedTask; });
        Assert.Equal(1, Times("oven\t"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ItIsTakenAway_ByItsResourceAndByTheOwner()
    {
        await using CoreBench s = new("scarlett target", null, ("bakery/fxmanifest.lua", Manifest), ("bakery/s.lua", Bakery));
        await s.Say("ready");
        CoreBench.Person ana = await s.EnterAsync("a", "Ana", 101);
        ana.Client.Emit("target:here", new MpWriter().Array(0));
        bool Gone(string key) => ana.Events("target:some").SelectMany(e => e[0]!.AsArray()).LastOrDefault(t => $"{t!["key"]}" == key) is { } last && last["target"] is null;
        bool Here(string key) => ana.Events("target:some").SelectMany(e => e[0]!.AsArray()).LastOrDefault(t => $"{t!["key"]}" == key)?["target"] is not null;
        Assert.True(await s.Until(() => Here("bakery/oven") && Here("bakery/people")));
        ana.Type("less");
        Assert.True(await s.Until(() => Gone("bakery/oven") && !Gone("bakery/people")));
        // It starts again by itself, and what the others said is still known.
        s.Do("/resource restart target");
        Assert.True(await s.Until(() => s.Log.Count(l => l.Contains("[script:target] started")) == 2), string.Join("\n", s.Log.TakeLast(20)));
        int seen = ana.Client.Got.Count;
        ana.Client.Emit("target:here", new MpWriter().Array(0));
        Assert.True(await s.Until(() => ana.Events("target:some", seen).Any(e => e.ToJsonString() is var t && t.Contains("bakery/people") && !t.Contains("bakery/oven"))));
        s.Do("/resource stop bakery");
        Assert.True(await s.Until(() => Gone("bakery/people")));
        s.Do("/base target off");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("[script:target] stopped"))), string.Join("\n", s.Log.TakeLast(20)));
        Assert.Empty(s.Complaints);
    }
}
