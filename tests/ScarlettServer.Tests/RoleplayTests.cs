using System.IO;
using System.Net.Http.Json;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-roleplay: jobs, bosses, funds, bills, the police, hunger and wounds. A minute lasts 60 ms where the clock matters.</summary>
public sealed class RoleplayTests
{
    private const string Rp = "scarlett scarlett-roleplay";
    private static CoreBench Open(string on = Rp, string settings = "", params (string, string)[] files) =>
        new(on, null, [("server.cfg", "setr scarlett_language en\nset scarlett_needs off\n" + settings), .. files]);

    [Fact]
    public async Task ABoss_Hires_Promotes_Fires_AndHasTheFund()
    {
        await using CoreBench s = Open();
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10), ana = await s.EnterAsync("ana", "Ana", 12), eve = await s.EnterAsync("eve", "Eve", 11);
        s.Do("/setjob boss police");
        await boss.Told("Police: you are now Chief");
        s.Do("/setjob eve police 1");
        await eve.Told("Police: you are now Cadet");

        await boss.Opens("job", "Police");
        Assert.Equal(["Working", "The people", "The fund", "Leave the job"], boss.Labels);
        await boss.Picks("The people", "The people");
        await boss.Picks("Bring somebody in", "Who is near");
        Assert.Equal(["Ana"], boss.Labels);
        boss.Pick("Ana");
        await ana.Sees("Police");
        ana.Pick("Accept");
        await ana.Told("Police: you are now Cadet");
        await boss.Told("Ana is in");

        await boss.Opens("job", "Police");
        await boss.Picks("The people", "The people");
        Assert.Equal(["Bring somebody in", "Boss", "Ana", "Eve"], boss.Labels);
        await boss.Picks("Ana", "Ana");
        await ana.Told("you are now Officer", () => boss.Picks("Raise", "Ana"));
        await ana.Told("you are now Sergeant", () => boss.Picks("Raise", "Ana"));
        Assert.Equal("true", $"{boss.Option("Raise")["off"]}".ToLowerInvariant());  // the next one is the rank of the boss

        // A boss who no longer is one, with the menu still open.
        s.Do("/setjob boss police 2");
        await boss.Told("you are now Officer");
        await boss.Told("You may not decide that", () => { boss.Pick("Throw out"); return Task.CompletedTask; });
        s.Do("/setjob boss police 4");
        await boss.Told("Police: you are now Chief");

        // Somebody who is not here is fired too, and finds it when they come back.
        s.Forget(eve);
        s.Do("/kick eve bye");
        Assert.True(await s.Until(() => s.Server.Host.GetOnlineSessions().Count == 2), "Eve is still here");
        await boss.Opens("job", "Police");
        await boss.Picks("The people", "The people");
        Assert.Equal("Not here now", $"{boss.Option("Eve")["note"]}");
        await boss.Picks("Eve", "Eve");
        await boss.Picks("Throw out", "The people");
        Assert.DoesNotContain("Eve", boss.Labels);
        CoreBench.Person again = await s.EnterAsync("eve", "Eve", 11);
        await again.Opens("job", "You have no job");
        Assert.Equal(["Mechanic", "Taxi"], again.Labels);

        await boss.Back("Police");
        await boss.Picks("The fund", "The fund");
        Assert.Equal("There is $5,000", $"{boss.Menu["note"]}");
        await boss.Picks("Take out", "The fund", w => w.Int(4000));
        Assert.Equal((9000L, 15_000L), s.Money("boss"));
        await boss.Picks("Put in", "The fund", w => w.Int(500));
        Assert.Equal("There is $1,500", $"{boss.Menu["note"]}");
        Assert.Equal((8500L, 15_000L), s.Money("boss"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ThePolice_AndABill()
    {
        await using CoreBench s = Open(Rp + " scarlett-city");
        CoreBench.Person cop = await s.EnterAsync("cop", "Cop", 10, admin: true), ana = await s.EnterAsync("ana", "Ana", 12), far = await s.EnterAsync("far", "Far", 90);
        s.Do("/setjob cop police 1");
        s.Do("/setjob ana taxi 1");
        await cop.Told("Police: you are now Cadet");
        // Out of duty there is nothing to do to anybody.
        await cop.Opens("job", "Police");
        Assert.DoesNotContain("Fine", cop.Labels);
        await cop.Told("You are working: Police", () => cop.Picks("Working", "Police"));
        await cop.Picks("Fine", "Fine");
        Assert.Equal(["Ana"], cop.Labels);
        await cop.Picks("Ana", "Ana");
        await ana.Told("You are fined $250: Dangerous driving", () => { cop.Pick("Dangerous driving"); return Task.CompletedTask; });
        Assert.Equal((4750L, 15_000L), s.Money("ana"));

        // Only somebody in handcuffs is searched.
        await cop.Told("Here there is now", "place food");
        ana.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1));
        await ana.Sees("Food shop");
        await ana.Told("in your bag", () => ana.Picks("Burger", "Food shop"));
        await cop.Opens("job", "Police");
        await cop.Picks("Search", "Search");
        Assert.Empty(cop.Labels);
        await cop.Back("Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await ana.Told("You are in handcuffs", () => cop.Picks("Ana", "Handcuffs"));
        Assert.Equal("On", $"{cop.Option("Ana")["value"]}");
        string Held() => $"{ana.Events("scarlett:hold").LastOrDefault()?[0]}".ToLowerInvariant();
        Assert.True(await s.Until(() => Held() == "true"), "Ana can move");
        await ana.Told("You cannot do that now", "useitem burger");
        await cop.Back("Police");
        await cop.Picks("Search", "Search");
        await ana.Told("Cop is searching you", () => cop.Picks("Ana", "Ana"));
        await ana.Told("They take away: Burger", () => cop.Picks("Burger", "Ana"));
        await cop.Opens("bag", "Your bag");
        Assert.Equal(["Burger"], cop.Labels);

        // The taxi asks, and the other one decides. Not in handcuffs.
        ana.Type("duty");
        await ana.Told("You are working: Taxi");
        await ana.Opens("job", "Taxi");
        await ana.Picks("Ask for money", "Ask for money");
        ana.Pick("Cop", w => w.Int(100));
        await ana.Told("You cannot do that now");
        await ana.Closed();
        await cop.Opens("job", "Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await ana.Told("You are free", () => cop.Picks("Ana", "Handcuffs"));
        Assert.True(await s.Until(() => Held() == "false"), "Ana is still held");
        await ana.Opens("job", "Taxi");
        await ana.Picks("Ask for money", "Ask for money");
        (long cash, long bank) = s.Money("ana");
        ana.Pick("Cop", w => w.Int(100));
        await cop.Sees("Taxi");
        int bill = cop.Token;
        await ana.Told("They have just been asked something", () => ana.Picks("Cop", "Ask for money", w => w.Int(100)));
        await ana.Told("Cop pays $100. $50 is for you", () => { cop.Pick("Pay"); return Task.CompletedTask; });
        cop.Send(bill, 1);
        await s.Quiet();
        Assert.Equal((cash, bank + 50), s.Money("ana"));
        Assert.Equal((4900L, 15_000L), s.Money("cop"));
        await ana.Picks("Cop", "Ask for money", w => w.Int(100));
        await cop.Sees("Taxi");
        await ana.Told("Cop does not pay", () => { cop.Pick("Do not pay"); return Task.CompletedTask; });
        Assert.Equal((4900L, 15_000L), s.Money("cop"));
        // After a no they are left alone for a while.
        await ana.Told("They have just been asked something", () => ana.Picks("Cop", "Ask for money", w => w.Int(100)));

        // A call reaches the ones who are working.
        await ana.Told("Far, at 78 m: my car does not start", () => { far.Type("call taxi my car does not start"); return Task.CompletedTask; });
        await far.Told("nobody is working now", "call ambulance help");
        await ana.Opens("job", "Taxi");
        await ana.Picks("Calls", "Calls");
        ana.Pick("Far");
        Assert.True(await s.Until(() => ana.Events("scarlett-roleplay:mark").Any(e => $"{e[0]}" == "90")), "it is not on the map");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task SomebodyIsCarried_IfTheySayYes_AndLedByThePolice_InHandcuffs()
    {
        await using CoreBench s = Open();
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10), bea = await s.EnterAsync("bea", "Bea", 11), cop = await s.EnterAsync("cop", "Cop", 12), far = await s.EnterAsync("far", "Far", 60);
        string? Tie(CoreBench.Person who) => far.Client.State(ScarlettServer.Services.Scripting.ScriptWorld.PlayerBag + who.Number, ScarlettServer.Services.Scripting.ScriptWorld.TiedKey);
        string Held(CoreBench.Person who) => $"{who.Events("scarlett:hold").LastOrDefault()?[0]}".ToLowerInvariant();

        await far.Told("There is nobody near", "carry");
        ana.Type("carry");
        await bea.Sees("Ana");
        await ana.Told("Bea does not want to", () => { bea.Pick("No"); return Task.CompletedTask; });
        Assert.Null(Tie(bea));
        await ana.Told("They have just been asked something", "carry");


        // The other way round, and with a yes.
        bea.Type("carry");
        await ana.Sees("Bea");
        ana.Pick("Accept");
        await bea.Told("You carry Ana");
        Assert.True(await s.Until(() => Tie(ana) is { } t && t != "c0" && Held(ana) == "true"), "Ana is not carried");
        await cop.Told("It cannot be done now", "carry");  // who is nearest carries somebody
        ana.Type("carry");
        await bea.Told("no longer carrying");
        Assert.True(await s.Until(() => Tie(ana) == "c0" && Held(ana) == "false"), "Ana cannot get down");

        s.Do("/setjob cop police 1");
        await cop.Told("You are working: Police", "duty");
        await cop.Opens("job", "Police");
        await cop.Picks("Lead by the arm", "Lead by the arm");
        Assert.Empty(cop.Labels);
        await cop.Back("Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await bea.Told("You are in handcuffs", () => cop.Picks("Bea", "Handcuffs"));
        await cop.Back("Police");
        await cop.Picks("Lead by the arm", "Lead by the arm");
        Assert.Equal(["Bea"], cop.Labels);
        await cop.Told("You lead Bea", () => cop.Picks("Bea", "Lead by the arm"));
        Assert.True(await s.Until(() => Tie(bea) is { } t && t != "c0"), "Bea is not led");
        int before = bea.Notices.Count;
        bea.Type("carry");
        Assert.True(await s.Until(() => bea.Notices.Skip(before).Any(n => n.Contains("You cannot do that now"))), "they get free by themselves");
        await cop.Back("Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await bea.Told("You are free", () => cop.Picks("Bea", "Handcuffs"));
        Assert.True(await s.Until(() => Tie(bea) == "c0" && Held(bea) == "false"), "without handcuffs they are still led");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ThePay_Hunger_AndTheHandcuffs_GoWithTheClock()
    {
        await using CoreBench s = Open(Rp + " scarlett-city", "set scarlett_needs auto\nset scarlett_roleplay_minute 60\n");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10, admin: true), bea = await s.EnterAsync("bea", "Bea", 12);
        s.Do("/setjob ana mechanic 1");
        ana.Type("duty");
        await ana.Told("Your pay as Mechanic: $100, in the bank");
        await bea.Told("Help for who is not working: $40, in the bank");
        // Without a food shop on the map nobody is hungry.
        Assert.DoesNotContain(bea.Events("scarlett-roleplay:needs"), e => e.Count > 0 && e[0] is not null);
        ana.Type("place food");
        double Drink() => bea.Events("scarlett-roleplay:needs").LastOrDefault() is { Count: > 1 } e && e[1] is not null ? double.Parse($"{e[1]}", System.Globalization.CultureInfo.InvariantCulture) : 100;
        Assert.True(await s.Until(() => Drink() < 85, 8000), "no thirst");
        bea.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1));
        await bea.Sees("Food shop");
        await bea.Told("in your bag", () => bea.Picks("Water", "Food shop"));
        double before = Drink();
        bea.Type("useitem water");
        Assert.True(await s.Until(() => Drink() > before + 5), "the water does nothing");
        Assert.True(await s.Until(() => bea.Events("scarlett-city:health").Any()), "no health");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ThePoliceOfTheGame_ArrestsForThePoliceOfTheServer_AndLeavesItAlone()
    {
        const string bench = "RegisterCommand('arrest', function(_, a) TriggerEvent('scarlett:playerArrested', tonumber(a[1]), tonumber(a[2])) end) " +
            "RegisterCommand('most', function(_, a) print('most', a[1], Player(a[1]).state['scarlett:maxStars']) end)";
        await using CoreBench s = Open(files: [("bench/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"), ("bench/s.lua", bench)]);
        CoreBench.Person cop = await s.EnterAsync("cop", "Cop", 10), ana = await s.EnterAsync("ana", "Ana", 200);
        s.Do("/setjob cop police");
        await cop.Told("Police: you are now Chief");
        s.Do("/most " + cop.Number);
        await s.Say($"most\t{cop.Number}\tnil");
        await cop.Opens("job", "Police");
        await cop.Picks("Working", "Police");
        s.Do("/most " + cop.Number);
        await s.Say($"most\t{cop.Number}\t0");

        long before = s.Money("ana").Item1 + s.Money("ana").Item2;
        s.Do($"/arrest {ana.Number} 3");
        await ana.Told("You are arrested. You pay $600");
        await cop.Told("Ana has been arrested, with 3 stars");
        // To the street of a police station, and the agents leave them alone. The game arrests again until they are far: that costs nothing.
        Assert.True(await s.Until(() => ana.Events("scarlett-roleplay:arrested").Any()), "nobody takes them out of there");
        Assert.Equal(2, ana.Events("scarlett-roleplay:arrested").Single()[0]!.AsArray().Count(n => n is not null));
        s.Do("/most " + ana.Number);
        await s.Say($"most\t{ana.Number}\t0");
        s.Do($"/arrest {ana.Number} 3");
        await s.Quiet();
        Assert.Single(ana.Events("scarlett-roleplay:arrested"));
        Assert.DoesNotContain(ana.Notices, n => n.Contains("You are in handcuffs"));
        Assert.Empty(ana.Events("scarlett:hold"));
        Assert.Equal(before - 600, s.Money("ana").Item1 + s.Money("ana").Item2);
        await cop.Opens("job", "Police");
        await cop.Picks("The fund", "The fund");
        Assert.Equal("There is $5,600", $"{cop.Menu["note"]}");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoLeavesInHandcuffs_ComesBackWithThem()
    {
        await using CoreBench s = Open(Rp, "set scarlett_roleplay_minute 500\n");
        CoreBench.Person cop = await s.EnterAsync("cop", "Cop", 10), bea = await s.EnterAsync("bea", "Bea", 12);
        s.Do("/setjob cop police");
        cop.Type("duty");
        await cop.Told("You are working");
        await cop.Opens("job", "Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await bea.Told("You are in handcuffs", () => cop.Picks("Bea", "Handcuffs"));
        async Task<CoreBench.Person> Again(CoreBench.Person gone)
        {
            s.Do("/kick bea");
            s.Forget(gone);
            await s.Quiet();
            CoreBench.Person back = await s.EnterAsync("bea", "Bea", 12);
            back.Client.Emit("scarlett-roleplay:here", new MpWriter().Array(0));
            await s.Quiet();
            return back;
        }
        bea = await Again(bea);
        Assert.Contains(bea.Notices, n => n.Contains("You are in handcuffs"));
        Assert.Contains(bea.Events("scarlett:hold"), e => $"{e[0]}".Equals("true", StringComparison.OrdinalIgnoreCase));
        await cop.Opens("job", "Police");
        await cop.Picks("Handcuffs", "Handcuffs");
        await bea.Told("You are free", () => cop.Picks("Bea", "Handcuffs"));
        bea = await Again(bea);
        Assert.DoesNotContain(bea.Notices, n => n.Contains("You are in handcuffs"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AJobOfAnotherResource_AndWithoutAFramework()
    {
        await using CoreBench s = Open(Rp, "", ("baker/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\ndependency 'scarlett-roleplay'\nserver_script 's.lua'\n"), ("baker/s.lua", """
            print('added', exports['scarlett-roleplay']:AddJob('baker', { label = 'Baker', open = true, ranks = { { label = 'Helper', pay = 90 }, { label = 'Baker', pay = 130, boss = true } } }))
            print('refused', exports['scarlett-roleplay']:AddJob('two words', { ranks = {} }))
            AddEventHandler('scarlett:job', function(player, job) print(('job %d %s %s %s'):format(player, job and job.id, job and job.rank, job and job.duty)) end)
            """));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        await s.Say("added\ttrue");
        await s.Say("refused\tfalse");
        await ana.Opens("job", "You have no job");
        await ana.Picks("Baker", "Baker");
        await s.Say($"job {ana.Number} baker 1 false");
        await ana.Picks("Working", "Baker");
        await s.Say($"job {ana.Number} baker 1 true");
        await ana.Picks("Leave the job", "You have no job");
        s.Do("/setjob ana baker 1.5");
        await s.Say("The rank is a number like 1, 2 or 3");
        s.Do("/setjob ana baker 9");  // over the highest: the highest
        await ana.Told("Baker: you are now Baker");
        s.Do("/resource stop baker");
        await ana.Opens("job", "You have no job");
        Assert.DoesNotContain("Baker", ana.Labels);
        s.Do("/setgang ana tide");
        await ana.Told("Black Tide: you are now Leader");
        await ana.Opens("gang", "Black Tide");
        Assert.Equal(["The people", "The fund", "Leave the gang"], ana.Labels);
        ana.Type("setjob ana police");
        await s.Quiet();
        Assert.DoesNotContain(ana.Notices, n => n.Contains("Police"));
    }

    [Fact]
    public async Task TheFoodOfTheGame_TakesHungerAndThirstAway()
    {
        const string bench = "RegisterCommand('hungry', function(_, a) TriggerEvent('scarlett:consumed', tonumber(a[1]), { food = -50, drink = -60 }) end) " +
            "RegisterCommand('eat', function(_, a) TriggerEvent('scarlett:itemConsumed', tonumber(a[1]), a[2], '000000ab') end)";
        await using CoreBench s = Open(files: [("bench/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"), ("bench/s.lua", bench)]);
        s.Do("/set scarlett_needs on");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        async Task Has(int food, int drink) => await ana.Client.Until(() => ana.Client.Got.LastOrDefault(m => m.Name == "scarlett-roleplay:needs") is { } m && ScriptClient.Show(m.Data) == $"92{food:x2}{drink:x2}", $"it is not {food} and {drink}");
        s.Do("/hungry " + ana.Number);
        await Has(50, 40);
        s.Do($"/eat {ana.Number} food");
        await Has(65, 40);
        s.Do($"/eat {ana.Number} alcohol");
        await Has(65, 55);
    }

    [Fact]
    public async Task WithEsx_ItStaysQuiet()
    {
        await using CoreBench s = Open(Rp, "", ("es_extended/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"), ("es_extended/s.lua", "exports('getSharedObject', function() return { GetPlayerFromId = function() end } end)"));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        await ana.Told("decided by the framework", "job");
    }

    /// <summary>Turned on with ESX already there, it does not take its orders. When ESX goes, they are of this one.</summary>
    [Fact]
    public async Task TheOrdersOfAFramework_AreOfTheFramework()
    {
        await using CoreBench s = new("scarlett", null, ("es_extended/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"),
            ("es_extended/s.lua", "exports('getSharedObject', function() return { GetPlayerFromId = function() end } end)\nRegisterCommand('job', function() print('the job of ESX') end)"));
        s.Do("/mode roleplay");
        await s.Say("[script:scarlett-roleplay] started");
        s.Do("/job");
        await s.Say("the job of ESX");
        s.Do("/mode freeroam");
        s.Do("/mode roleplay");
        s.Do("/resource stop es_extended");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        await s.Quiet(1200);
        await ana.Opens("job", "You have no job");
    }

    /// <summary>An owner alone in the server tries it with /bot foot: it is somebody who can be found, fined, held and given a job.</summary>
    [Fact]
    public async Task TheBot_IsSomebodyToTryItWith()
    {
        await using CoreBench s = Open(Rp + " admin scarlett-city");
        CoreBench.Person me = await s.EnterAsync("me", "Me", 10, admin: true);
        s.Do("/setjob me police");
        me.Type("duty");
        await me.Told("You are working: Police");
        s.Do("/bot foot");
        await me.Told("ScarlettBot", () => { me.Type("players"); return Task.Delay(1500); });
        Assert.True(await s.Until(() => { return s.Server.Host.WorldSync.GetSnapshot().Entities.Any(e => e.PlayerId.StartsWith("scarlett-bot", StringComparison.Ordinal)); }), "the bot is nowhere");
        await me.Opens("job", "Police");
        await me.Picks("Fine", "Fine");
        await me.Picks("ScarlettBot", "ScarlettBot");
        await me.Told("ScarlettBot pays $250", () => { me.Pick("Dangerous driving"); return Task.CompletedTask; });
        await me.Opens("job", "Police");
        await me.Picks("Handcuffs", "Handcuffs");
        await me.Picks("ScarlettBot", "Handcuffs");
        Assert.Equal("On", $"{me.Option("ScarlettBot")["value"]}");
        await me.Back("Police");
        await me.Picks("Search", "Search");
        await me.Picks("ScarlettBot", "ScarlettBot");
        await me.Told("ScarlettBot", "setjob scarlettbot taxi 1");
        await me.Told("Nothing can hurt ScarlettBot", async () => { await me.Opens("admin", "Administration"); await me.Picks("Players", "Players"); await me.Picks("ScarlettBot", "ScarlettBot"); me.Type("heal scarlettbot"); await me.Told("heal: ScarlettBot"); me.Type("god scarlettbot"); });
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WithoutTheCoreForAWhile_TheClockGoesOn()
    {
        await using CoreBench s = Open(Rp, "set scarlett_needs auto\nset scarlett_roleplay_minute 40\n");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        await ana.Told("Help for who is not working");
        s.Do("/resource stop scarlett");
        await s.Quiet(500);
        s.Do("/resource start scarlett");
        await s.Quiet(200);
        int before = ana.Notices.Count(n => n.Contains("Help for who"));
        Assert.True(await s.Until(() => ana.Notices.Count(n => n.Contains("Help for who")) > before + 1), string.Join("\n", s.Log.TakeLast(10)));
    }

    [Fact]
    public async Task TheMode_TurnsItOnAndOff_AndClosesTheOldShop()
    {
        await using CoreBench s = new("scarlett scarlett-city");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10);
        bool Runs() => s.Server.Host.Resources.IsRunning("scarlett-roleplay");
        Assert.False(Runs());
        Assert.Equal("off", s.Server.Host.StateOfBase("scarlett-roleplay"));
        s.Do("/mode roleplay");
        Assert.True(await s.Until(Runs), "it did not start");
        Assert.Equal("roleplay", s.Server.Host.WorldSync.GameMode);
        await ana.Opens("job", "You have no job");
        async Task<string> Buy() => await (await s.Server.Http.PostAsJsonAsync("/api/economy/buy", new { sessionToken = s.Server.Host.GetOnlineSessions()[0].SessionToken, itemId = "sanchez" })).Content.ReadAsStringAsync();
        Assert.Contains("\"roleplay\"", await Buy());
        Assert.Equal((5000L, 15_000L), s.Money("ana"));
        s.Do("/base roleplay off");
        Assert.True(await s.Until(() => !Runs()), "it did not stop");
        Assert.Contains("\"ok\":true", (await Buy()).Replace(" ", ""));
        Assert.Equal(("freeroam", "freeroam"), (s.Server.Config.GameMode, s.Server.Host.WorldSync.GameMode));
        s.Do("/base roleplay on");
        Assert.True(await s.Until(Runs), "it did not start again");
        Assert.Equal("roleplay", s.Server.Config.GameMode);

        // Without what it needs it is not there either, and turning on the city brings it back.
        s.Do("/base menus off");
        Assert.True(await s.Until(() => !Runs() && !s.Server.Host.Resources.IsRunning("scarlett-city")), "they run without the menus");
        s.Do("/base city on");
        Assert.True(await s.Until(() => Runs() && s.Server.Host.Resources.IsRunning("scarlett-city") && s.Server.Host.Resources.IsRunning("scarlett-garage")), string.Join("\n", s.Server.Host.FormatBaseResources()));

        // A copy of the owner follows the mode too.
        s.Do("/base roleplay copy");
        string config = Path.Combine(s.Server.Host.Resources.DirectoryPath, "scarlett-roleplay", "config.lua");
        Assert.True(File.Exists(config));
        Assert.True(await s.Until(Runs) && !s.Server.Host.Resources.IsBase("scarlett-roleplay"), "the copy does not run");
        s.Do("/mode freeroam");
        Assert.True(await s.Until(() => !Runs()), "the copy goes on");
        s.Do("/mode roleplay");
        Assert.True(await s.Until(Runs), "the copy did not start");
        // Stopped by hand it stays stopped, whatever else is changed in the world.
        s.Do("/resource stop scarlett-roleplay");
        s.Do("/time 5");
        await s.Quiet();
        Assert.False(Runs());

        // The copies of a module go with their module.
        s.Do("/base city copy");
        Assert.True(await s.Until(() => s.Server.Host.Resources.IsRunning("scarlett-city") && !s.Server.Host.Resources.IsBase("scarlett-city")), "the copy of the city does not run");
        s.Do("/base city off");
        Assert.True(await s.Until(() => !s.Server.Host.Resources.IsRunning("scarlett-city") && !s.Server.Host.Resources.IsRunning("scarlett-garage")), "the copy of the city goes on");
    }
}
