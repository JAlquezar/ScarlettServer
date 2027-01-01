using System.IO;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the owner puts on the map: safe zones, territories and events. Nothing happens without a place, and the prizes come from here.</summary>
public sealed class ZonesTests
{
    /// <summary>Somebody who is on foot, where the test says.</summary>
    private sealed class Walker
    {
        private uint _sequence = 1000;
        public double X;
        public Walker(CoreBench.Person who, string id, double x)
        {
            X = x;
            who.Client.Extra = () => [(UdpTestServer.Movement(id, ++_sequence, X), false)];
        }
    }

    /// <summary>A copy of one of ours with another config.lua, as an owner has it.</summary>
    private static CoreBench Open(string on, string resource, Func<string, string> change, params (string Path, string Content)[] more)
    {
        string from = Path.Combine(OfficialScript.Repo, "bazaar", resource);
        var files = Directory.EnumerateFiles(from).Select(f => (Path.GetFileName(f), File.ReadAllText(f)))
            .Select(f => ($"{resource}/{f.Item1}", f.Item1 == "config.lua" ? change(f.Item2) : f.Item2));
        return new CoreBench(on + " " + resource, null, [.. files, .. more]);
    }

    private static string Changed(string config, string from, string to) { Assert.Contains(from, config); return config.Replace(from, to); }

    [Fact]
    public async Task ASafeZone_ProtectsWhoIsInside_AndGoesWithItsOwner()
    {
        await using CoreBench s = new("scarlett scarlett-safezones");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Ana", 500);
        Walker her = new(ana, "ana", 500);
        PvpService pvp = s.Server.Host.Pvp;
        ana.Type("safezone add mine");
        await s.Quiet();
        Assert.Empty(ana.Notices.Where(n => n.Contains("mine")));  // only who has permission
        Assert.True(pvp.MayHurt("ana", "boss"));

        await boss.Told("square: here, 30 metres around you", "safezone add square 30");
        await boss.Told("Safe zone: here nobody is hurt");
        Assert.False(pvp.MayHurt("ana", "boss"));
        Assert.False(pvp.MayHurt("boss", "ana"));
        Assert.True(await s.Until(() => ana.Events("scarlett-safezones:zones:safezone").Any()), "it is not on the map");
        her.X = 20;
        await ana.Told("Safe zone: here nobody is hurt");
        Assert.True(pvp.IsSafe("ana"));
        her.X = 500;
        await ana.Told("You leave the safe zone");
        Assert.False(pvp.IsSafe("ana"));

        // In another dimension it is another place.
        s.Server.Relay.SetPlayerRoutingBucket("boss", 4);
        Assert.True(await s.Until(() => !pvp.IsSafe("boss")), "it followed them to another dimension");
        s.Server.Relay.SetPlayerRoutingBucket("boss", 0);
        Assert.True(await s.Until(() => pvp.IsSafe("boss")), "it was not there when they came back");
        s.Do("/resource stop scarlett-safezones");
        Assert.True(await s.Until(() => !pvp.IsSafe("boss")), "it stayed without the resource");
        s.Do("/resource start scarlett-safezones");
        Assert.True(await s.Until(() => pvp.IsSafe("boss")), "it was not kept");
        await boss.Told("Removed: square", "safezone remove square");
        Assert.True(await s.Until(() => !pvp.IsSafe("boss")), "it stayed after it was removed");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ATerritory_IsOfWhoHoldsIt_AndPays()
    {
        (string, string)[] gangs =
        [
            ("listener/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"),
            ("listener/s.lua", "AddEventHandler('scarlett-territories:taken', function(name, who, people) print('taken', name, who, #people) end)"),
        ];
        await using CoreBench s = Open("scarlett scarlett-roleplay", "scarlett-territories", c => Changed(Changed(c, "hold = 60", "hold = 2"), "pay_every = 15", "pay_every = 0.1"), gangs);
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 900, admin: true), ana = await s.EnterAsync("ana", "Ana", 500), bea = await s.EnterAsync("bea", "Bea", 520);
        Walker him = new(boss, "boss", 1), her = new(ana, "ana", 500), other = new(bea, "bea", 520);
        await s.Quiet(600);
        await boss.Told("port: here", "territory add port 50");
        him.X = 900;
        boss.Type($"setgang {ana.Number} flamingos 3");
        boss.Type($"setgang {bea.Number} tide 3");
        await s.Quiet(500);

        her.X = 5;
        await ana.Told("You are taking port: hold it for 2 seconds");
        await ana.Told("port is yours");
        await s.Say("taken\tport\tgang:flamingos\t1");
        await ana.Told("port pays $500 to your fund");
        Assert.Equal(5000L, s.Money("ana").Cash);

        // While there are two gangs nobody wins it.
        other.X = 10;
        await bea.Told("port, territory of Flamingos");
        await s.Quiet(3500);
        Assert.DoesNotContain(bea.Notices, n => n.Contains("is yours"));
        her.X = 500;
        await ana.Told("Black Tide are taking port from you");
        await bea.Told("port is yours");
        await ana.Told("You have lost port: now it is of Black Tide");
        await ana.Opens("territories", "Territories");
        Assert.Equal("Black Tide", $"{ana.Option("port")["value"]}");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AGroupOfFriends_HasItsStreets_UntilItEnds()
    {
        await using CoreBench s = Open("scarlett scarlett-groups", "scarlett-territories", c => Changed(Changed(c, "hold = 60", "hold = 1"), "pay_every = 15", "pay_every = 0.05"));
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 1, admin: true), ana = await s.EnterAsync("ana", "Ana", 300), bea = await s.EnterAsync("bea", "Bea", 300);
        Walker him = new(boss, "boss", 1), her = new(ana, "ana", 300), other = new(bea, "bea", 300);
        await boss.Told("port: here", "territory add port 50");
        await s.Quiet(2500);  // who is in no group takes nothing
        Assert.DoesNotContain(boss.Notices, n => n.Contains("is yours"));
        him.X = 900;
        ana.Type("group invite Bea");
        await s.Quiet();
        bea.Type("group accept");
        await s.Quiet();
        her.X = 2;
        await bea.Told("port is yours");
        await bea.Told("port pays you $250");
        Assert.True(s.Money("bea").Cash >= 5250);
        bea.Type("group leave");
        await ana.Opens("territories", "Territories");
        Assert.True(await s.Until(() => ana.Events("scarlett-territories:zones:territory").Last()[0]!.ToString().Contains("nobody")), "the streets stayed with a group that is not there");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Events_StartOnlyWithAPlace_AndPayOnce()
    {
        await using CoreBench s = Open("scarlett scarlett-races", "scarlett-events", c => Changed(Changed(c, "{ notice = 3, lasts = 5, prize = 400 }", "{ notice = 0.01, lasts = 0.03, prize = 400 }"), "lasts = 10, prizes", "lasts = 0.2, prizes"));
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 1, admin: true), ana = await s.EnterAsync("ana", "Ana", 1000);
        Walker him = new(boss, "boss", 1), her = new(ana, "ana", 1000);
        await ana.Told("This server has no events", "events");
        await boss.Told("First put a place", "event now");
        await boss.Told("square: here", "event add square 30");
        await s.Quiet(600);
        Assert.Empty(ana.Events("scarlett-events:mark"));

        // Only who was there when it ends, and half of the time.
        await boss.Told("Meeting at square", "event now meeting");
        await boss.Told("There is one now: Meeting: square", "event now first");
        await boss.Told("You win $400");
        await ana.Told("The meeting is over: 1 were there");
        Assert.Equal((5400L, 5000L), (s.Money("boss").Cash, s.Money("ana").Cash));

        // Who was already there does not get there.
        await boss.Told("Get to square first", "event now first");
        await s.Quiet(1200);
        her.X = 5;
        await ana.Told("You win $1,000");
        her.X = 1000;
        await s.Quiet(700);
        her.X = 5;
        await s.Quiet(1500);
        Assert.Equal((5400L, 6000L), (s.Money("boss").Cash, s.Money("ana").Cash));
        await boss.Told("The event was called off", "event stop");
        Assert.Null(ana.Events("scarlett-events:mark").Last().ElementAtOrDefault(0));
        await boss.Told("That one cannot be now", "event now race");  // there is no track
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheThingsOfTheDay_AreCountedHere_AndPaidOnce()
    {
        const string Tasks = """
            Config = { each_day = 2, all = 100, tasks = {
                { id = 'walk', kind = 'walk', amount = 30, prize = 40, label = 'Walk' },
                { id = 'race', kind = 'race', amount = 1, prize = 60, label = 'Race' },
                { id = 'streets', kind = 'territory', amount = 1, prize = 9999, label = 'Streets' },
            } }
            """;
        await using CoreBench s = Open("scarlett scarlett-races", "scarlett-daily", _ => Tasks, ("listener/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"),
            ("listener/s.lua", "RegisterCommand('won', function(player) TriggerEvent('scarlett-races:finished', player, 'x', 1, 1000) end)"));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 1);
        Walker her = new(ana, "ana", 1);
        await ana.Opens("daily", "Today");
        Assert.Equal(["Race", "Walk"], ana.Labels.Order());  // without scarlett-territories there is nothing to take
        await s.Quiet(2500);
        her.X = 900;  // a jump is not walking
        await s.Quiet(4500);
        await ana.Opens("daily", "Today");
        Assert.Equal("0.0 / 0.0 km", $"{ana.Option("Walk")["value"]}");
        for (int i = 0; i < 40; i++) { her.X += 1; await s.Quiet(150); }
        await ana.Told("Done: Walk. $40 in the bank");
        await ana.Told("All of today done: $100 more in the bank", "won");
        ana.Type("won");
        await s.Quiet();
        Assert.Equal((5000L, 15_200L), s.Money("ana"));

        // It is kept: with the resource again, it is done already.
        s.Do("/resource stop scarlett-daily");
        s.Do("/resource start scarlett-daily");
        await s.Quiet();
        ana.Type("won");
        await ana.Opens("daily", "Today");
        Assert.Equal("Done", $"{ana.Option("Race")["value"]}");
        Assert.Equal((5000L, 15_200L), s.Money("ana"));
        Assert.Empty(s.Complaints);
    }
}
