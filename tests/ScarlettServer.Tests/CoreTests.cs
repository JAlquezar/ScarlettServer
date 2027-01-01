using System.IO;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>BaseResources/scarlett: menus, notices, money, bag and places, as another resource uses them.</summary>
public sealed class CoreTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\ndependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script 's.lua'\n";
    private static CoreBench Open(string code, params (string, string)[] more) => new("scarlett", null, [("shop/fxmanifest.lua", Manifest), ("shop/s.lua", code), .. more]);

    private const string Shop = """
        local sold = 0
        Scarlett.item('water', { label = 'Water', most = 3, use = function(player) print('drinks', player) end })
        Scarlett.item('stone', { label = 'Stone', use = function() print('refused') return false end })
        local function shop(player)
            return { title = 'Shop', note = 'Sold ' .. sold, options = {
                { label = 'Water', value = Scarlett.cash(100), action = function(player)
                    if not Scarlett.bag.give(player, 'water', 1) then return Scarlett.notify(player, 'No room', 'bad') end
                    if not Scarlett.money.take(player, 100, 'shop: water') then Scarlett.bag.take(player, 'water', 1) return Scarlett.notify(player, 'No money', 'bad') end
                    sold = sold + 1
                    Scarlett.notify(player, Scarlett.text('Bought for %s', 'Comprado por %s', Scarlett.cash(100)), 'good')
                end },
                false,
                { label = 'More', menu = function() return { title = 'More', options = {
                    { label = 'Colour', choices = { 'red', { value = 7, label = 'blue' } }, chosen = 7, action = function(_, colour) print('colour', colour) end },
                    { label = 'How many', ask = { type = 'number', min = 2, max = 9 }, action = function(_, n) print('many', math.type(n), n) end },
                    { label = 'Name', ask = { type = 'text', length = 5 }, action = function(_, text) print('name', '<' .. text .. '>') end },
                    { label = 'Only to read' },
                    { label = 'Done', action = function() return false end },
                    { label = 'Broken', action = function() error('it broke') end },
                } } end },
            } }
        end
        Scarlett.command('shop', { help = 'Opens the shop' }, function(player) Scarlett.menu(player, shop) end)
        Scarlett.command('slow', {}, function(player) Scarlett.menu(player, { title = 'Slow', options = {
            { label = 'Wait', action = function() Wait(400) print('waited') end },
            { label = 'Leave', action = function(player) Scarlett.close(player) end },
        } }) end)
        Scarlett.command('hands', {}, function(player) Scarlett.hold(player, true) end)
        Scarlett.command('ask', {}, function(player) Scarlett.ask(player, { title = 'Your age', type = 'number', max = 120 }, function(_, n) print('age', n) return false end) end)
        Scarlett.command('stone', {}, function(player) print('stone', Scarlett.bag.give(player, 'stone', 2)) end)
        Scarlett.command('sum', { console = true, args = { { name = 'a', type = 'number', min = 1, max = 5 }, { name = 'who', type = 'player', optional = true }, { name = 'rest', type = 'text', optional = true } } },
            function(player, a, who, rest) print('sum', player, a, who, rest) end)
        Scarlett.place('kiosk', { label = 'Kiosk', reach = 3, use = function(player, place) print('at', place.id, place.kind, place.at.x) return shop end })
        RegisterCommand('keep', function(player, a) print('kept', Scarlett.data.set(player, 'x', a[1]), Scarlett.data.get(player, 'x'), Scarlett.owner(player) ~= nil, Scarlett.name(player)) end)
        RegisterCommand('near', function(player) for _, o in ipairs(Scarlett.near(player, 10)) do print('near', o.name, math.floor(o.metres)) end end)
        """;

    [Fact]
    public async Task AMenu_AnswersOnlyToWhoHasIt_AndOnce()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await a.Opens("shop", "Shop");
        Assert.Equal(["Water", "More"], a.Labels);
        Assert.Equal("$100", $"{a.Option("Water")["value"]}");
        int first = a.Token;
        await a.Told("Bought for $100", () => a.Picks("Water", "Shop"));
        Assert.Equal("Sold 1", $"{a.Menu["note"]}");
        Assert.Equal((4900L, 15_000L), s.Money("a"));

        // The same answer again, the one of another player, and what is not a line of it.
        a.Send(first, 1);
        b.Send(a.Token, 1);
        a.Send(a.Token, 9);
        a.Send(a.Token, -7);
        a.Client.Emit("scarlett:picked", new MpWriter().Array(4).Text("shop").Int(a.Number).Int(a.Token).Int(1));
        a.Client.Emit("scarlett:use", new MpWriter().Array(3).Text("shop").Int(a.Number).Text("water"));
        await s.Quiet();
        Assert.Equal((4900L, 15_000L), s.Money("a"));
        Assert.Equal((5000L, 15_000L), s.Money("b"));
        Assert.DoesNotContain(s.Log, l => l.Contains("drinks"));

        await a.Picks("More", "More");
        Assert.Equal("2", $"{a.Menu["depth"]}");
        a.Pick("Only to read");
        a.Pick("Colour", w => w.Int(3));
        a.Pick("Colour", w => w.Text("red"));
        a.Pick("How many", w => w.Int(1));
        a.Pick("How many", w => w.Number(2.5));
        a.Pick("How many", w => w.Int(10));
        a.Pick("How many");
        a.Pick("Name", w => w.Text("   "));
        a.Pick("Name", w => w.Text("too long"));
        a.Pick("Name", w => w.Int(5));
        await s.Quiet();
        Assert.DoesNotContain(s.Log, l => l.Contains("colour\t") || l.Contains("many\t") || l.Contains("name\t"));
        Assert.Equal("2", $"{a.Option("Colour")["chosen"]}");
        await a.Picks("Colour", "More", w => w.Int(2));
        await s.Say("colour\t7");
        await a.Picks("How many", "More", w => w.Text("4"));
        await s.Say("many\tinteger\t4");
        await a.Picks("Name", "More", w => w.Text(" a\nb "));
        await s.Say("name\t<a b>");
        await a.Picks("Broken", "More");
        await s.Say("it broke");
        await a.Back("Shop");
        await a.Picks("More", "More");
        a.Pick("Done");
        await a.Closed();
    }

    [Fact]
    public async Task TheMoneyIsPaidOnce_AndTheBagHasALimit()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana", 10), b = await s.EnterAsync("b", "Bea", 12);
        s.Server.Host.Players.TryMoveMoney("a", -19_850);  // 150 are left
        await a.Opens("shop", "Shop");
        await a.Told("Bought", () => a.Picks("Water", "Shop"));
        await a.Told("No money", () => a.Picks("Water", "Shop"));
        Assert.Equal((0L, 50L), s.Money("a"));
        await a.Opens("bag", "Your bag");
        Assert.Equal("1 / 3", $"{a.Option("Water")["value"]}");
        await a.Picks("Water", "Water");
        Assert.Equal(["Use", "Give to somebody", "Throw one away"], a.Labels);
        await a.Picks("Give to somebody", "Water");
        await b.Told("Ana gives you: Water", async () => { a.Pick("Bea"); await Task.CompletedTask; });
        await b.Opens("bag", "Your bag");
        await b.Picks("Water", "Water");
        b.Pick("Use");
        await s.Say($"drinks\t{b.Number}");
        await b.Sees("Your bag");  // there is none left, so its page is not there either
        Assert.Empty(b.Labels);

        await b.Opens("shop", "Shop");
        for (int i = 0; i < 3; i++) await b.Told("Bought", () => b.Picks("Water", "Shop"));
        await b.Told("No room", () => b.Picks("Water", "Shop"));
        Assert.Equal((4700L, 15_000L), s.Money("b"));
        // What refuses to be used is still there.
        b.Type("stone");
        await s.Say("stone\ttrue");
        b.Type("useitem stone");
        await s.Say("refused");
        await b.Opens("bag", "Your bag");
        Assert.Equal("2 / 10", $"{b.Option("Stone")["value"]}");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ThePlaces_AreWhereTheOwnerPutsThem()
    {
        await using CoreBench s = Open(Shop, ("server.cfg", "setr scarlett_language en\nsetr scarlett_place_hint 0\n"));
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 100, admin: true), a = await s.EnterAsync("a", "Ana", 101), far = await s.EnterAsync("c", "Cai", 140);
        boss.Client.Emit("scarlett:here", new MpWriter().Array(0));
        a.Client.Emit("scarlett:here", new MpWriter().Array(0));
        await boss.Told("no shops yet");
        a.Type("place kiosk");
        await s.Quiet();
        await boss.Told("Here there is now: Kiosk", "place kiosk");
        await a.Client.Until(() => a.Events("scarlett:places").Any(e => e[0]!.AsArray().Count == 1), "the place does not reach the others");
        Assert.DoesNotContain(a.Notices, n => n.Contains("no shops"));

        a.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1));
        await a.Sees("Shop");
        await s.Say("at\t1\tkiosk\t100.0");
        far.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1));
        a.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Text("1"));
        await s.Quiet();
        Assert.False(far.IsOpen);

        // The menu of a place is not used from far away.
        uint sequence = 5000;
        a.Client.Extra = () => [(UdpTestServer.Movement("a", ++sequence, 130), false)];
        await s.Quiet();
        await a.Told("too far away", () => { a.Pick("Water"); return Task.CompletedTask; });
        await a.Closed();
        Assert.Equal((5000L, 15_000L), s.Money("a"));

        // It is still there after a restart, and without its resource it is not seen.
        int before = boss.Client.Got.Count;
        s.Do("/resource stop shop");
        await boss.Client.Until(() => boss.Events("scarlett:places", before).Any(e => e[0]!.AsArray().Count == 0), "it is seen without its resource");
        before = boss.Client.Got.Count;
        s.Do("/resource start shop");
        await boss.Client.Until(() => boss.Events("scarlett:places", before).Any(e => e[0]!.AsArray().Count == 1), "it did not come back");
        await boss.Opens("place", "Put a place here");
        Assert.Equal("1", $"{boss.Option("Kiosk")["value"]}");
        await boss.Picks("The ones that there are", "Places of the map");
        await boss.Picks("Kiosk", "Kiosk");
        await boss.Told("Removed: Kiosk", () => boss.Picks("Remove it", "Places of the map"));
        Assert.Empty(boss.Labels);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Orders_AreCheckedBeforeTheyRun()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana Belen", 10), b = await s.EnterAsync("b", "Anton", 15);
        await a.Told("/sum <a> [who] [rest]", "sum");
        await a.Told("a: a number from 1 to 5", "sum 9");
        await a.Told("a: a number from 1 to 5", "sum nan");
        await a.Told("There are several", "sum 3 an");
        await a.Told("no player zoe", "sum 3 zoe");
        a.Type("sum 3 anto and the rest");
        await s.Say($"sum\t{a.Number}\t3\t{b.Number}\tand the rest");
        s.Do("/sum 2");
        await s.Say("sum\t0\t2\tnil\tnil");
        s.Do("/shop");
        await s.Say("] /shop ");
        await a.Opens("ask", "Your age");
        a.Pick("Your age", w => w.Int(30));
        await s.Say("age\t30");
        await a.Closed();
        a.Type("keep hello");
        await s.Say("kept\ttrue\thello\ttrue\tAna Belen");
        a.Type("near");
        await s.Say("near\tAnton\t5");
        a.Type("cash");
        await a.Client.Until(() => a.Events("scarlett:money").Any(), "the money is not shown");
        Assert.Empty(s.Complaints);
    }

    /// <summary>While an action goes on its menu has no number: an answer without one is not an answer.</summary>
    [Fact]
    public async Task AnActionRunsOnce_AlsoWhileItWaits_AndMayCloseItsMenu()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        await a.Opens("slow", "Slow");
        int token = a.Token;
        a.Pick("Wait");
        for (int i = 0; i < 5; i++)
        {
            a.Client.Emit("scarlett:menu:pick", new MpWriter().Array(2).Text(null).Int(1));
            a.Client.Emit("scarlett:menu:pick", new MpWriter().Array(2).Int(token).Int(1));
            await s.Quiet(40);
        }
        await a.Sees("Slow");
        await s.Quiet(500);
        Assert.Single(s.Log, l => l.Contains("waited"));
        a.Pick("Leave");
        await a.Closed();
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoIsHeld_DoesNothingWithTheirHands_UntilItsResourceStops()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana", 10, admin: true);
        string Held() => $"{a.Events("scarlett:hold").LastOrDefault()?[0]}".ToLowerInvariant();
        await a.Told("Here there is now", "place kiosk");
        await a.Opens("shop", "Shop");
        await a.Told("Bought", () => a.Picks("Water", "Shop"));
        a.Type("hands");
        Assert.True(await s.Until(() => Held() == "true"), "not held");
        await a.Told("You cannot do that now", "useitem water");
        await a.Opens("bag", "Your bag");
        await a.Picks("Water", "Water");
        await a.Told("You cannot do that now", () => a.Picks("Throw one away", "Water"));
        await a.Told("You cannot do that now", () => { a.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1)); return Task.CompletedTask; });
        Assert.DoesNotContain(s.Log, l => l.Contains("drinks") || l.Contains("at\t"));
        s.Do("/resource stop shop");
        Assert.True(await s.Until(() => Held() == "false"), "still held");
        Assert.Empty(s.Complaints);
    }

    /// <summary>Two resources with the same order: the last one has it, and when it stops the other one has it again.</summary>
    [Fact]
    public async Task AnOrderOfTwoResources_GoesBackToTheFirst()
    {
        static (string, string)[] One(string name) => [($"{name}/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"), ($"{name}/s.lua", $"RegisterCommand('who', function() print('it is {name}') end)")];
        await using CoreBench s = new("scarlett", null, [.. One("aaa"), .. One("bbb")]);
        await s.Say("[script:bbb] started");
        s.Do("/resource restart bbb");
        await s.Quiet(200);
        s.Do("/who");
        await s.Say("it is bbb");
        Assert.DoesNotContain(s.Log, l => l.Contains("it is aaa"));
        s.Do("/resource stop bbb");
        await s.Quiet(200);
        s.Do("/who");
        await s.Say("it is aaa");
        s.Do("/resource stop aaa");
        await s.Quiet(200);
        s.Do("/who");
        await s.Say("Unknown command '/who'");
    }

    /// <summary>An order about a player says to the script whether it was given.</summary>
    [Fact]
    public async Task AScriptKnowsWhetherItsOrderWasGiven()
    {
        await using CoreBench s = new("scarlett", null, ("server.cfg", "add_ace resource.giver command.give allow\n"), ("giver/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"),
            ("giver/s.lua", "RegisterCommand('try', function(_, a) print('given', RunServerCommand('give ' .. a[1] .. ' pistol'), RunServerCommand('heal ' .. a[1])) end)"));
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        s.Do("/try a");
        await s.Say("given\ttrue\tfalse");  // it may not heal
        Assert.Equal("pistol", s.Server.Host.Commands.PollForPlayer("a").Single().Payload["itemId"]);
        s.Do("/try nobody");
        await s.Say("given\tfalse\tfalse");
    }

    [Fact]
    public async Task WhenOneOfTheTwoStops_TheMenuGoesWithIt()
    {
        await using CoreBench s = Open(Shop);
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        await a.Opens("shop", "Shop");
        s.Do("/resource stop shop");
        await a.Closed();
        s.Do("/resource start shop");
        await s.Say("[script:shop] started");
        await a.Opens("shop", "Shop");
        s.Do("/resource restart scarlett");
        await s.Quiet(800);
        await a.Opens("shop", "Shop");
        await a.Told("Bought", () => a.Picks("Water", "Shop"));
        Assert.Empty(s.Complaints);
    }

    [Theory]
    [InlineData("esx")]
    [InlineData("qbcore")]
    public async Task WithAFramework_ItIsItsMoney(string place)
    {
        await using CoreBench s = Open("""
            RegisterCommand('pay', function(_, a) print('paid', Scarlett.money.take(tonumber(a[1]), tonumber(a[2]), 'x'), Scarlett.money.get(tonumber(a[1]))) end)
            RegisterCommand('wages', function(_, a) print('given', Scarlett.money.give(tonumber(a[1]), tonumber(a[2]), 'x', a[3]), Scarlett.money.get(tonumber(a[1]))) end)
            RegisterCommand('keep', function(_, a) print('kept', Scarlett.data.set(tonumber(a[1]), 'x', a[2]), Scarlett.data.get(tonumber(a[1]), 'x')) end)
            """, ($"{PretendFrameworks.IdOf(place)}/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'"), ($"{PretendFrameworks.IdOf(place)}/s.lua", PretendFrameworks.Script(place)));
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        s.Do($"/pay {a.Number} 6000");  // more than what is in cash
        await s.Say("paid\ttrue\t0\t14000");
        s.Do($"/pay {a.Number} 14001");
        await s.Say("paid\tfalse\t0\t14000");
        s.Do($"/wages {a.Number} 500 bank");
        await s.Say("given\ttrue\t0\t14500");
        s.Do($"/wages {a.Number} 70");
        await s.Say("given\ttrue\t70\t14500");
        Assert.Equal((5000L, 15_000L), s.Money("a"));
        s.Do($"/keep {a.Number} one");
        await s.Say("kept\ttrue\tone");
        s.Do($"/character {a.Number} 0");
        s.Do($"/keep {a.Number} nobody");
        await s.Say("kept\tfalse\tnil");
        s.Do($"/broken {a.Number}");
        s.Do($"/character {a.Number} 1");
        s.Do($"/wages {a.Number} 33");
        await s.Say("given\tfalse\t70\t14500");
        Assert.Equal((5000L, 15_000L), s.Money("a"));
    }

    [Fact]
    public void TheCopies_AreTheSame()
    {
        string at(params string[] path) => File.ReadAllText(Path.Combine([OfficialScript.Repo, .. path]));
        Assert.Equal(at("bazaar", "scarlett-phone", "framework.lua"), at("src", "ScarlettServer.Core", "BaseResources", "scarlett", "framework.lua"));
        Assert.Equal(at("src", "ScarlettServer.Core", "BaseResources", "scarlett", "lib.lua"), at("src", "ScarlettServer.Core", "BaseResources", "admin", "lib.lua"));
        Assert.Equal(at("src", "ScarlettServer.Core", "BaseResources", "scarlett", "lib.lua"), at("bazaar", "scarlett-races", "lib.lua"));
    }
}
