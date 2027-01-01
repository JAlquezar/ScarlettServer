using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>BaseResources/admin: each order, only for who may give it, also when it is chosen in the menu.</summary>
public sealed class AdminTests
{
    private static List<(string Type, Dictionary<string, string> Payload)> Queued(CoreBench s, string id) => [.. s.Server.Host.Commands.PollForPlayer(id).Select(c => (c.Type, c.Payload))];

    private static async Task<Dictionary<string, string>> Queues(CoreBench s, string id, string type)
    {
        Dictionary<string, string>? got = null;
        Assert.True(await s.Until(() => (got = Queued(s, id).LastOrDefault(c => c.Type == type).Payload) is not null), $"'{type}' did not reach {id}\n{string.Join("\n", s.Log.TakeLast(8))}");
        return got!;
    }

    private static System.Text.Json.Nodes.JsonArray? Order(CoreBench.Person p, string name) => p.Events("scarlett:order").LastOrDefault(e => $"{e[0]}" == name);

    [Theory]
    [InlineData("admin")]
    [InlineData("admin scarlett")]
    public async Task TheOrders_WorkWithAndWithoutTheCore(string on)
    {
        await using CoreBench s = new(on);
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Ana Belen", 50);
        foreach (string order in new[] { "god", "fly", "heal boss", "car sultan", "money boss take 100", "tp 1 2 3", "time 3", "freeze boss", "admin", "dv", "nopolice", "wanted 5 boss", "clearcars", "tpm", "back boss" }) ana.Type(order);
        await s.Quiet();
        Assert.Empty(Queued(s, "ana"));
        Assert.Empty(Queued(s, "boss"));
        Assert.DoesNotContain(ana.Client.Got, m => m.Name is "admin:fly" or "admin:god" or "admin:mark");

        boss.Type("god");
        Assert.Equal("true", (await Queues(s, "boss", "godmode"))["enabled"]);
        await boss.Told("Nothing can hurt Boss");
        boss.Type("god");
        Assert.Equal("false", (await Queues(s, "boss", "godmode"))["enabled"]);
        boss.Type("god ana belen");
        Assert.Equal("true", (await Queues(s, "ana", "godmode"))["enabled"]);
        await ana.Told("Nothing can hurt Ana Belen");
        boss.Type("heal ana");
        await Queues(s, "ana", "heal");
        boss.Type("car sultan");
        Dictionary<string, string> car = await Queues(s, "boss", "spawn_entity");
        Assert.Equal(("sultan", "true"), (car["entity"], car["warpInto"]));
        await boss.Told("not the name of a model", "car x;/stop");
        boss.Type("give 2 pistol");
        Dictionary<string, string> gun = await Queues(s, "ana", "give_item");
        Assert.Equal(("pistol", "1"), (gun["itemId"], gun["quantity"]));
        await boss.Told("none of the things of the list", "give ana tank");
        boss.Type("give ana WEAPON_HeavySniper 20");
        Assert.True(await s.Until(() => (gun = Queued(s, "ana").LastOrDefault(c => c.Type == "give_item").Payload ?? gun)["itemId"] == "weapon_heavysniper"), "not given");
        Assert.Equal("20", gun["quantity"]);

        // The police of the game.
        boss.Type("nopolice");
        Assert.Equal("true", (await Queues(s, "boss", "never_wanted"))["enabled"]);
        await boss.Told("The police does not look for Boss");
        boss.Type("nopolice");
        Assert.Equal("false", (await Queues(s, "boss", "never_wanted"))["enabled"]);
        boss.Type("nopolice ana");
        Assert.Equal("true", (await Queues(s, "ana", "never_wanted"))["enabled"]);
        await ana.Told("The police does not look for Ana Belen");
        boss.Type("wanted 3 ana");
        Assert.Equal("3", (await Queues(s, "ana", "wanted"))["level"]);
        boss.Type("nopolice ana");  // the stars had already turned it off
        Assert.Equal("true", (await Queues(s, "ana", "never_wanted"))["enabled"]);
        await boss.Told("from 0 to 6", "wanted 9");
        await boss.Told("nowhere to go back", "back");
        boss.Type("tpm");
        Assert.True(await s.Until(() => boss.Client.Got.Any(m => m.Name == "admin:mark")), "it does not go to the mark");
        boss.Type("tp 100.5 -20 30");
        Dictionary<string, string> to = await Queues(s, "boss", "teleport");
        Assert.Equal(("100.5", "-20", "30"), (to["x"], to["y"], to["z"]));
        boss.Type("back");
        to = await Queues(s, "boss", "teleport");
        Assert.Equal("10", to["x"]);
        await boss.Told("0 vehicles removed", "clearcars");
        await boss.Told("There is no vehicle", "fix");
        await boss.Told("There is no vehicle", "dv");

        await boss.Told("+ $250: Ana Belen", "money ana give 250");
        Assert.Equal((5250L, 15_000L), s.Money("ana"));
        await boss.Told("+ $50: Ana Belen", "money ana bank 50");
        Assert.Equal((5250L, 15_050L), s.Money("ana"));
        await boss.Told("does not have that much", "money ana take 90000");
        await boss.Told("- $20,300: Ana Belen", "money ana take 20300");
        Assert.Equal((0L, 0L), s.Money("ana"));

        boss.Type("freeze ana");
        Assert.True(await s.Until(() => $"{ana.Events("admin:freeze").LastOrDefault()?[0]}".ToLowerInvariant() == "true"), "not frozen");
        await boss.Told("weather: rain", "weather rain");
        Assert.True(await s.Until(() => s.Server.Config.Weather == "rain"), "the weather is the same");
        boss.Type("time 23 5");
        Assert.True(await s.Until(() => (s.Server.Config.GameHour, s.Server.Config.GameMinute) == (23, 5)), "the time is the same");
        Assert.Empty(s.Complaints);
    }

    /// <summary>A name is chosen by its player: the id of somebody else is not a name, and an order never goes to who carries it.</summary>
    [Fact]
    public async Task AnOrderGoesToTheId_AndABanTakesThemOut()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person first = await s.EnterAsync("eve", "ana", 20), boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Belen", 50), late = await s.EnterAsync("zoe", "ANA", 30);
        Assert.Equal("Player", s.Server.Host.GetOnlineSessions().Single(p => p.PlayerId == "zoe").Username);
        s.Do("/god ana on");
        Assert.Equal("true", (await Queues(s, "ana", "godmode"))["enabled"]);
        Assert.Empty(Queued(s, "eve"));
        Assert.Empty(Queued(s, "zoe"));

        boss.Type("ban belen for cheating");
        Assert.True(await s.Until(() => s.Server.Host.GetOnlineSessions().All(p => p.PlayerId != "ana")), "still here");
        Assert.Equal(("ana", "for cheating"), s.Server.Host.Moderation.GetActiveBans().Select(b => (b.PlayerId, b.Reason)).Single());
        Assert.False(s.Server.Host.IsPlayerOnline("ana"));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Server.JoinAsync("ana", "Belen"));
        Assert.Null(s.Server.Host.Moderation.GetActiveBans().Single().ExpiresUtc);
        // Also who is not here, by the id. And nobody by a name that is not known.
        s.Do("/kick eve");
        s.Do("/ban eve");
        s.Do("/ban nobody");
        Assert.Equal(["ana", "eve"], s.Server.Host.Moderation.GetActiveBans().Select(b => b.PlayerId).Order());
        Assert.Empty(s.Complaints);
    }

    /// <summary>What the owner copies to change it is still ours in what it may do, and is turned on and off as before.</summary>
    [Fact]
    public async Task ACopyOfTheOwner_DoesTheSame_AndFollowsBase()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true);
        ServerApiHost host = s.Server.Host;
        s.Do("/base admin copy");
        Assert.True(await s.Until(() => host.Resources.IsRunning("admin") && !host.Resources.IsBase("admin")), "the copy does not run");
        await s.Say("Copied to");
        await boss.Told("heal: Boss", "heal");
        await Queues(s, "boss", "heal");
        Assert.Equal("the one of your folder", host.StateOfBase("admin"));
        s.Do("/base admin copy");
        await s.Say("Not copied, because your folder already has it: admin");
        s.Do("/base admin off");
        Assert.True(await s.Until(() => !host.Resources.IsRunning("admin")), "the copy goes on");
        Assert.Equal("off", host.StateOfBase("admin"));
        s.Do("/base admin on");
        Assert.True(await s.Until(() => host.Resources.IsRunning("admin")), "the copy did not come back");
        // The owner stops it by hand: a change of the weather does not wake it up, and /base does.
        s.Do("/resource stop admin");
        s.Do("/weather rain");
        await s.Quiet();
        Assert.False(host.Resources.IsRunning("admin"));
        s.Do("/base admin on");
        Assert.True(await s.Until(() => host.Resources.IsRunning("admin")), "it does not start");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhenItIsTurnedOff_NobodyKeepsWhatItGave()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true);
        boss.Type("god");
        Assert.Equal("true", (await Queues(s, "boss", "godmode"))["enabled"]);
        boss.Type("nopolice");
        Assert.Equal("true", (await Queues(s, "boss", "never_wanted"))["enabled"]);
        s.Do("/base admin off");
        List<(string Type, Dictionary<string, string> Payload)> got = [];
        Assert.True(await s.Until(() => { got.AddRange(Queued(s, "boss")); return got.Count >= 2; }), "nothing was taken away");
        Assert.All(["godmode", "never_wanted"], type => Assert.Equal("false", got.Last(c => c.Type == type).Payload["enabled"]));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Flying_EndsWithThePermission()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true);
        string? Flies() => boss.Events("admin:fly").LastOrDefault()?[0]?.ToString().ToLowerInvariant();
        boss.Type("fly");
        Assert.True(await s.Until(() => Flies() == "true"), "does not fly");
        boss.Type("fly");
        Assert.True(await s.Until(() => Flies() == "false"), "still flies");
        boss.Type("fly");
        Assert.True(await s.Until(() => Flies() == "true"), "does not fly again");
        s.Server.Host.Access.SetRole("boss", "player");
        Assert.True(await s.Until(() => Flies() == "false", 7000), "still flies without permission");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Watching_NobodySeesThem_AndTheyComeBackWhereTheyWere()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Ana", 50);
        System.Text.Json.Nodes.JsonArray? Last() => boss.Events("admin:spectate").LastOrDefault();
        ana.Type("spectate Boss");
        boss.Type("spectate");  // nobody is being watched yet
        boss.Type("spectate Ana");
        Assert.True(await s.Until(() => Last() is { Count: > 1 } told && told[0]?.ToString() == ana.Client.Number.ToString()), "does not watch");
        Assert.True(s.Server.Host.UdpRelay!.IsHidden("boss"));
        Assert.Empty(ana.Events("admin:spectate"));
        // Wherever she goes: also to another part of the world.
        s.Server.Host.UdpRelay.SetPlayerRoutingBucket("ana", 7);
        Assert.True(await s.Until(() => s.Server.Host.UdpRelay.FindPlayer("boss")?.Bucket == 7, 5000), "stays in the other world");
        boss.Type("spectate");
        Assert.True(await s.Until(() => Last()?[0]?.ToString().ToLowerInvariant() == "false"), "goes on watching");
        Assert.True(await s.Until(() => !s.Server.Host.UdpRelay.IsHidden("boss") && s.Server.Host.UdpRelay.FindPlayer("boss")?.Bucket == 0, 5000), "nobody sees them again");
        // Without the permission it ends by itself, and with the resource too.
        boss.Type("spectate Ana");
        Assert.True(await s.Until(() => s.Server.Host.UdpRelay.IsHidden("boss")), "does not watch again");
        s.Do("/base admin off");
        Assert.True(await s.Until(() => !s.Server.Host.UdpRelay.IsHidden("boss") && s.Server.Host.UdpRelay.FindPlayer("boss")?.Bucket == 0, 5000), "hidden for ever");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheMenu_DoesTheSame_AndAsksAgainWhetherTheyMay()
    {
        await using CoreBench s = new("admin scarlett");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Ana", 50);
        await boss.Opens("admin", "Administration");
        string[] all = ["Players", "Myself", "Go to the mark on the map", "Go back to where I was", "Fly", "Vehicles", "The world", "Shops and other places"];
        Assert.Equal(all, boss.Labels);
        // Also with the key, that only opens it to who may.
        ana.Client.Emit("admin:open", new MpWriter().Array(0));
        boss.Client.Emit("admin:open", new MpWriter().Array(0));
        await s.Quiet();
        Assert.False(ana.IsOpen);
        Assert.Equal(all, boss.Labels);
        await boss.Picks("Players", "Players");
        Assert.Equal("40 m", $"{boss.Option("Ana")["value"]}");
        await boss.Picks("Ana", "Ana");
        await boss.Picks("Heal", "Ana");
        await Queues(s, "ana", "heal");
        await boss.Picks("Nothing hurts them", "Ana");
        Assert.Equal("Yes", $"{boss.Option("Nothing hurts them")["value"]}");
        await boss.Picks("The police does not look for them", "Ana");
        Assert.Equal("Yes", $"{boss.Option("The police does not look for them")["value"]}");
        await boss.Picks("Stars", "Ana", w => w.Int(3));
        Assert.Equal("2", (await Queues(s, "ana", "wanted"))["level"]);
        s.Do("/wanted 4 ana");  // in the console, both ways
        Assert.Equal("4", (await Queues(s, "ana", "wanted"))["level"]);
        s.Do("/wanted ana 1");
        Assert.Equal("1", (await Queues(s, "ana", "wanted"))["level"]);
        Assert.Equal("No", $"{boss.Option("The police does not look for them")["value"]}");
        await boss.Picks("Give", "Ana", w => w.Int(4));
        Assert.Equal("pistol", (await Queues(s, "ana", "give_item"))["itemId"]);
        await boss.Picks("Give money", "Ana", w => w.Int(300));
        Assert.Equal((5300L, 15_000L), s.Money("ana"));
        await boss.Picks("Take out for a time", "Take out for a time");
        Assert.Equal(["30 minutes", "2 hours", "1 day", "7 days", "30 days"], boss.Labels);
        await boss.Back("Ana");
        await boss.Picks("Warn", "Ana", w => w.Text("too loud; /ban"));
        await s.Say("Boss: /warn Ana too loud; /ban");

        await boss.Back("Players");
        await boss.Back("Administration");
        await boss.Picks("The world", "The world");
        await boss.Picks("Weather", "The world", w => w.Int(5));
        Assert.True(await s.Until(() => s.Server.Config.Weather == "fog"), "the weather is the same");
        await boss.Back("Administration");
        await boss.Picks("Vehicles", "Vehicles");
        boss.Pick("sultan");
        await boss.Closed();
        Assert.Equal("sultan", (await Queues(s, "boss", "spawn_entity"))["entity"]);

        // The permission goes while the menu is open.
        await boss.Opens("admin", "Administration");
        await boss.Picks("Players", "Players");
        await boss.Picks("Ana", "Ana");
        s.Server.Host.Access.SetRole("boss", "player");
        await boss.Told("You may not use /money", () => { boss.Pick("Give money", w => w.Int(300)); return Task.CompletedTask; });
        Assert.Equal((5300L, 15_000L), s.Money("ana"));

        // A mod sees only what a mod may do.
        s.Server.Host.Access.SetRole("ana", "mod");
        ana.Type("admin");
        await s.Quiet();
        Assert.False(ana.IsOpen);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ABan_MayBeForATime_WrittenOrInTheMenu()
    {
        await using CoreBench s = new("admin scarlett");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true);
        await s.EnterAsync("ana", "Ana", 50);
        await s.EnterAsync("eve", "Eve", 60);
        await s.EnterAsync("zoe", "Zoe", 70);
        async Task<BanRecord> Banned(string id)
        {
            BanRecord? ban = null;
            Assert.True(await s.Until(() => (ban = s.Server.Host.Moderation.FindActiveBan(id, null)) is not null && !s.Server.Host.IsPlayerOnline(id)), $"{id} is still here\n{string.Join("\n", s.Log.TakeLast(8))}");
            return ban!;
        }
        static double Hours(BanRecord ban) => (ban.ExpiresUtc!.Value - ban.CreatedUtc).TotalHours;

        boss.Type("ban ana 7d for cheating");
        BanRecord written = await Banned("ana");
        Assert.Equal("for cheating", written.Reason);
        Assert.Equal(168, Hours(written), 2);

        await boss.Opens("admin", "Administration");
        await boss.Picks("Players", "Players");
        await boss.Picks("Eve", "Eve");
        await boss.Picks("Take out for a time", "Take out for a time");
        boss.Pick("2 hours", w => w.Text("too loud"));
        BanRecord chosen = await Banned("eve");
        Assert.Equal("too loud", chosen.Reason);
        Assert.Equal(2, Hours(chosen), 2);

        // For good is for good, whatever the reason begins with.
        await boss.Opens("admin", "Administration");
        await boss.Picks("Players", "Players");
        await boss.Picks("Zoe", "Zoe");
        boss.Pick("Take out for good", w => w.Text("2h of insults"));
        BanRecord forGood = await Banned("zoe");
        Assert.Equal(("2h of insults", null), (forGood.Reason, forGood.ExpiresUtc));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WithoutTheCore_TheMenuSaysWhatItNeeds()
    {
        await using CoreBench s = new("admin");
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true);
        boss.Type("admin");
        Assert.True(await s.Until(() => boss.Notices.Any(n => n.Contains("scarlett"))), "nothing was said");
    }

    /// <summary>With the server stopped, what is turned off in the panel does not start with it.</summary>
    [Fact]
    public void ACopyIsTurnedOff_AlsoBeforeTheServerStarts()
    {
        string root = Path.Combine(Path.GetTempPath(), $"ss-copy-{Guid.NewGuid():N}");
        try
        {
            string path = Path.Combine(root, "server-config.json");
            var config = new ServerConfig { EnableMasterDirectory = false, EnableLanDiscovery = false };
            ServerConfigStore.Save(config, path);
            using var host = new ServerApiHost(path);
            host.UpdateConfig(config);  // the same object, as the panel does
            void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, host, config, path), line);
            Do("/base city copy");
            Assert.Equal((true, "scarlett-city,scarlett-garage"), (host.Resources.IsRunning("scarlett-city"), ServerConfigStore.Load(path).CopiedResources));
            Do("/base city off");
            Assert.False(host.Resources.IsRunning("scarlett-city") || host.Resources.IsRunning("scarlett-garage"));
            Do("/base city on");
            Assert.True(host.Resources.IsRunning("scarlett-city") && host.Resources.IsRunning("scarlett-garage"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void TheConsole_DoesItToo()
    {
        string root = Path.Combine(Path.GetTempPath(), $"ss-god-{Guid.NewGuid():N}");
        try
        {
            string path = Path.Combine(root, "server-config.json");
            var config = new ServerConfig { BaseResources = "off", EnableMasterDirectory = false, EnableLanDiscovery = false };
            ServerConfigStore.Save(config, path);
            using var host = new ServerApiHost(path);
            foreach (string line in new[] { "/god", "/god nobody", "/car nobody sultan", "/give", "/heal nobody", "/fix nobody", "/ban", "/ban nobody", "/nopolice", "/nopolice nobody", "/wanted nobody 9" }) Assert.True(ConsoleCommandProcessor.TryExecute(line, host, config, path), line);
            foreach (string name in new[] { "god", "heal", "fix", "car", "give", "ban", "nopolice", "wanted" }) Assert.NotNull(ConsoleCatalog.Find(name));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
