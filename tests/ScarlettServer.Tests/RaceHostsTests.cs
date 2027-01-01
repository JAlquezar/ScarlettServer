using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-races: who stands at the start of a track, with the menu of its races.</summary>
public sealed class RaceHostsTests
{
    private sealed class Body
    {
        private uint _sequence = 1000;
        public double X;
        public uint Car;
        public Body(CoreBench.Person who, string id, double x) { X = x; who.Client.Extra = () => [(UdpTestServer.Movement(id, ++_sequence, X, car: Car), false)]; }
    }

    private static List<string> Said(CoreBench.Person who) => [.. who.Events("scarlett-races:tell").Select(e => string.Join('|', e.Select(x => $"{x}")))];

    private static async Task<string> Says(CoreBench s, CoreBench.Person who, string order, string key)
    {
        int before = Said(who).Count;
        who.Type(order);
        Assert.True(await s.Until(() => Said(who).Skip(before).Any(t => t.Split('|')[0] == key)), $"'{key}' was not said, but: {string.Join(" / ", Said(who).Skip(before))}\n{string.Join("\n", s.Complaints)}");
        return Said(who).Skip(before).First(t => t.Split('|')[0] == key);
    }

    private static void Talks(CoreBench.Person who, string track) => who.Client.Emit("scarlett-races:talk", new MpWriter().Array(1).Text(track));
    private static void Looks(CoreBench.Person who, string track) => who.Client.Emit("target:use", new MpWriter().Array(4).Text("scarlett-races/host:" + track).Int(1).Int(0).Vector(0, 0, 0));
    private static string Hosts(CoreBench.Person who) => who.Events("scarlett-races:hosts").LastOrDefault()?.ToJsonString() ?? "";

    /// <summary>A way of 300 metres from 0, and back to it, recorded by the boss.</summary>
    private static async Task Record(CoreBench s, CoreBench.Person boss, Body him, string name, double from = 0)
    {
        uint car = s.Server.Relay.CreateScriptEntity("test", Snet2EntityKind.Vehicle, 0x1234567890ABCDEF, from, 0, 0, 0, 0);
        (him.X, him.Car) = (from, car);
        Assert.True(await s.Until(() => s.Server.Relay.FindPlayer("boss")?.VehicleNetId == car));
        await Says(s, boss, "race record " + name, "recording");
        foreach (double x in new[] { 100.0, 200, 300, 400, 0 }) { him.X = from + x; await s.Quiet(300); }
        await Says(s, boss, "race save", "saved");
        (him.X, him.Car) = (from, 0);
        await s.Quiet(300);
    }

    [Fact]
    public async Task SomebodyStands_WhereTheOwnerSays_AndOpensTheRaces()
    {
        await using CoreBench s = new("scarlett target scarlett-races");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 0, admin: true), ana = await s.EnterAsync("ana", "Ana", 2);
        Body him = new(boss, "boss", 0), her = new(ana, "ana", 2);
        ana.Client.Emit("scarlett-races:here", new MpWriter().Array(0));
        await s.Quiet();
        Assert.Equal("", Hosts(ana));  // nobody, until the owner puts them
        await Record(s, boss, him, "port");
        await Record(s, boss, him, "dam", from: 2000);
        him.X = 0;
        await s.Quiet();

        await Says(s, ana, "race host port", "not_allowed");
        await Says(s, boss, "race host nothing", "no_track");
        await Says(s, boss, "race host dam", "host_far");
        await Says(s, boss, "race host port off", "no_host");
        await Says(s, boss, "race host port", "host_put");
        Assert.True(await s.Until(() => Hosts(ana).Contains("port")), "it is not on the map of everybody");
        Assert.True(await s.Until(() => ana.Client.Got.Any(m => m.Kind == ScriptMessageKind.BagSet && m.Key.StartsWith(ScriptWorld.PlacedKey, StringComparison.Ordinal))), "nobody stands there");
        Assert.True(await s.Until(() => ana.Events("target:some").Any(e => e.ToJsonString().Contains("scarlett-races/host:port"))), "they are not chosen by looking");

        // By looking at them, and with the key.
        Looks(ana, "port");
        await ana.Sees("port");
        Assert.Equal(["Start a race", "Best times", "Other tracks"], ana.Labels);
        Assert.Contains("circuit, by road", $"{ana.Menu["note"]}");
        await ana.Picks("Best times", "Best times", w => w.Int(2));
        Assert.Equal("port, laps: 2", $"{ana.Menu["note"]}");
        await ana.Back("port");
        await ana.Picks("Other tracks", "Other tracks");
        Assert.Equal(["dam"], ana.Labels);
        await ana.Picks("dam", "dam");
        ana.Pick("Show me the way");
        Assert.True(await s.Until(() => ana.Events("scarlett-races:way").Any(e => $"{e[0]}".StartsWith("2000", StringComparison.Ordinal))), "the map does not show the way");
        await ana.Closed();

        // On foot one opens it and brings the vehicle afterwards.
        Talks(ana, "port");
        await ana.Sees("port");
        ana.Pick("Start a race", w => w.Int(3));
        await ana.Closed();
        Assert.True(await s.Until(() => Said(ana).Contains("open|Ana|port|3|30") && Said(ana).Any(t => t == "bring")), string.Join(" / ", Said(ana)));
        Talks(boss, "port");
        await boss.Sees("port");
        Assert.Equal(["Join the race", "Who races", "Best times", "Other tracks"], boss.Labels);
        await boss.Picks("Who races", "Who races");
        Assert.Equal(["1. Ana"], boss.Labels);
        await boss.Back("port");
        boss.Pick("Join the race");
        Assert.True(await s.Until(() => Said(ana).Contains("joined|Boss|2")));

        // From far away nobody answers.
        her.X = 60;
        await s.Quiet();
        int menus = ana.Events("scarlett:menu").Count();
        Talks(ana, "port");
        Looks(ana, "port");
        await s.Quiet(500);
        Assert.Equal(menus, ana.Events("scarlett:menu").Count());

        // They are there again when the resource starts, and they go with their track.
        s.Do("/resource restart scarlett-races");
        await s.Quiet(600);
        ana.Client.Emit("scarlett-races:here", new MpWriter().Array(0));
        Assert.True(await s.Until(() => Hosts(ana).Contains("port")), "nobody is there after it starts again");
        await Says(s, boss, "race host port", "host_put");
        await Says(s, boss, "race delete port", "deleted");
        Assert.True(await s.Until(() => ana.Events("scarlett-races:hosts").Last()[0]!.AsArray().Count == 0), Hosts(ana));
        Assert.Empty(s.Complaints);
    }

    /// <summary>Without the resource "scarlett" there are no menus: they answer in the chat.</summary>
    [Fact]
    public async Task WithoutTheMenus_TheyAnswerInTheChat()
    {
        await using CoreBench s = new("scarlett-races");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 0, admin: true);
        Body him = new(boss, "boss", 0);
        await Record(s, boss, him, "port");
        await Says(s, boss, "race host port", "host_put");
        Talks(boss, "port");
        Assert.True(await s.Until(() => Said(boss).Contains("host_help|port|port")), string.Join(" / ", Said(boss)));
        Assert.Contains(Said(boss), t => t.StartsWith("track|port|", StringComparison.Ordinal));
        await Says(s, boss, "race host port off", "host_gone");
        Talks(boss, "port");
        await s.Quiet();
        Assert.Single(Said(boss), t => t.StartsWith("host_help", StringComparison.Ordinal));
        Assert.Empty(s.Complaints);
    }
}
