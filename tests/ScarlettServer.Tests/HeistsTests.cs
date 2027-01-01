using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-heists: the robbery of a shop, the bag with what is stolen, and the search of who is dead. A minute lasts 300 ms.</summary>
public sealed class HeistsTests
{
    private const uint Pistol = 0x1D073A89;
    private const string Bench = "Scarlett.item('gem', { label = 'Gem', most = 5 }) " +
        "RegisterCommand('tgive', function(_, a) exports.scarlett:GiveMoney(tonumber(a[1]), tonumber(a[2]), 'test') Scarlett.bag.give(tonumber(a[1]), 'gem', 1) end) " +
        "RegisterCommand('tloot', function(_, a) print('loot', a[1], exports['scarlett-heists']:GetLoot(a[1]), Scarlett.bag.count(tonumber(a[1]), 'gem')) end) " +
        "AddEventHandler('scarlett-heists:robbed', function(player, place, amount) print('robbed', player, place, amount) end)";

    private static CoreBench Open(string on) => new(on, null,
        ("server.cfg", "setr scarlett_language en\nset scarlett_needs off\nset scarlett_roleplay_minute 60000\nset scarlett_heists_minute 300\n"),
        ("bench/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\ndependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script 's.lua'"), ("bench/s.lua", Bench));

    /// <summary>What the game of somebody says of them, all the time.</summary>
    private sealed class Body
    {
        private uint _sequence = 1000;
        public double X;
        public uint Weapon;
        public int Health = 200;

        public Body(CoreBench.Person who, string id, double x)
        {
            X = x;
            who.Client.Extra = () =>
            {
                Assert.True(Snet2NodeCodecs.TryDecodeMovement(UdpTestServer.Movement(id, ++_sequence, X, health: Health).Payload, out Snet2MovementNode mv));
                return [(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(mv with { WeaponHash = Weapon })), false)];
            };
        }
    }

    private static void Chooses(CoreBench.Person who, string key, long thing = 0) => who.Client.Emit("target:use", new MpWriter().Array(4).Text("scarlett-heists/" + key).Int(1).Int(thing).Vector(0, 0, 0));
    private static string Stars(CoreBench.Person who) => string.Join(",", who.Client.Got.Where(m => m.Name == "scarlett:order" || m.Name.Contains("order", StringComparison.OrdinalIgnoreCase)).Select(m => CoreBench.Read(m.Data)!.ToJsonString()));
    private static bool Wears(CoreBench.Person seen, CoreBench.Person who) => seen.Client.State(ScriptWorld.PlayerBag + who.Number, ScriptWorld.WornKey) is { } s && s != "c0";

    [Fact]
    public async Task AShop_IsRobbed_WithAWeapon_AndNear_AndTheMoneyIsInABag()
    {
        await using CoreBench s = Open("scarlett target scarlett-heists");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10, admin: true), bea = await s.EnterAsync("bea", "Bea", 12);
        Body a = new(ana, "ana", 10), b = new(bea, "bea", 12);
        ana.Type("place register");
        Assert.True(await s.Until(() => bea.Client.Got.Any(m => m.Kind == ScriptMessageKind.BagSet && m.Key.StartsWith(ScriptWorld.PlacedKey, StringComparison.Ordinal))), "nobody is behind the counter");
        Assert.True(await s.Until(() => bea.Events("target:some").Any(e => e.ToJsonString().Contains("scarlett-heists/shop1"))), "it is not chosen by looking");

        await bea.Told("With nothing in your hand", () => { Chooses(bea, "shop1"); return Task.CompletedTask; });
        b.Weapon = Pistol;
        await s.Quiet();
        (long Cash, long Bank) before = s.Money("bea");
        await bea.Told("Stay near", () => { Chooses(bea, "shop1"); return Task.CompletedTask; });
        Assert.True(await s.Until(() => Stars(bea).Contains("SetPlayerWantedLevel")), "no stars");
        Assert.True(await s.Until(() => Wears(ana, bea)), "the others do not see the bag");

        // Somebody who goes away gets no more.
        b.X = 60;
        await bea.Told("You have gone too far away");
        await s.Say("robbed\t" + bea.Number);
        s.Do("/tloot " + bea.Number);
        await s.Say($"loot\t{bea.Number}\t");
        long loot = long.Parse(s.Log.Last(l => l.Contains($"loot\t{bea.Number}\t")).Split('\t')[2]);
        Assert.InRange(loot, 1, 1199);
        Assert.Equal(before, s.Money("bea"));

        // The same shop has nothing for now, and the same player waits too.
        b.X = 12;
        a.Weapon = Pistol;
        await s.Quiet();
        await ana.Told("The till is empty", () => { Chooses(ana, "shop1"); return Task.CompletedTask; });
        Assert.Equal(before, s.Money("bea"));

        // Far enough, and after the time, it is theirs.
        b.X = 400;
        await bea.Told("Nobody follows the money");
        Assert.Equal(before.Cash + loot, s.Money("bea").Cash);
        Assert.True(await s.Until(() => !Wears(ana, bea)), "the bag is still on their back");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheBag_Falls_WithItsCarrier_AndThePoliceTakesItBack()
    {
        await using CoreBench s = Open("scarlett target scarlett-heists scarlett-roleplay");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10, admin: true), bea = await s.EnterAsync("bea", "Bea", 12), cop = await s.EnterAsync("cop", "Cop", 14);
        Body a = new(ana, "ana", 10), b = new(bea, "bea", 12) { Weapon = Pistol }, c = new(cop, "cop", 14);
        s.Do("/setjob cop police 1");
        await cop.Told("You are working: Police", "duty");
        ana.Type("place register");
        Assert.True(await s.Until(() => bea.Events("target:some").Any(e => e.ToJsonString().Contains("scarlett-heists/shop1"))), "no shop");
        await cop.Told("A shop is being robbed", () => { Chooses(bea, "shop1"); return Task.CompletedTask; });
        Assert.True(await s.Until(() => Wears(ana, bea)), "no bag");

        b.Health = 0;
        await bea.Told("You have dropped the bag");
        Assert.True(await s.Until(() => !Wears(ana, bea)), "the dead one still has it");
        string Bag() => ana.Events("target:some").SelectMany(e => e[0]!.AsArray()).Where(t => t!["target"] is not null).Select(t => $"{t!["key"]}").LastOrDefault(k => k.StartsWith("scarlett-heists/bag", StringComparison.Ordinal)) ?? "";
        Assert.True(await s.Until(() => Bag().Length > 0), "nobody can pick it up");
        string first = Bag()["scarlett-heists/".Length..];
        await ana.Told("You pick up a bag", () => { Chooses(ana, first); return Task.CompletedTask; });
        Assert.True(await s.Until(() => Wears(bea, ana)), "who picks it up does not carry it");

        a.Health = 0;
        await ana.Told("You have dropped the bag");
        Assert.True(await s.Until(() => Bag() != "scarlett-heists/" + first), "it did not fall again");
        (long Cash, long Bank) before = s.Money("cop");
        await cop.Told("You take back", () => { Chooses(cop, Bag()["scarlett-heists/".Length..]); return Task.CompletedTask; });
        Assert.True(s.Money("cop").Bank >= before.Bank && s.Money("cop").Cash == before.Cash);
        Assert.False(Wears(ana, cop));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoIsDead_IsSearched_OnceAndOnlyInRoleplay()
    {
        await using CoreBench s = Open("scarlett target scarlett-heists scarlett-roleplay");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10), bea = await s.EnterAsync("bea", "Bea", 11);
        Body a = new(ana, "ana", 10), b = new(bea, "bea", 11);
        long had = s.Money("bea").Cash;
        s.Do($"/tgive {bea.Number} 5000");
        Assert.True(await s.Until(() => s.Money("bea").Cash == had + 5000), "the money of the test");
        ana.Client.Emit("target:here", new MpWriter().Array(0));
        Assert.True(await s.Until(() => ana.Events("target:some").Any(e => e.ToJsonString().Contains("scarlett-heists/body"))), "not offered");
        (long Cash, long Bank) hers = s.Money("bea"), mine = s.Money("ana");

        Chooses(ana, "body", bea.Number);  // she is alive
        await s.Quiet();
        Assert.DoesNotContain(ana.Notices, n => n.Contains("You are searching"));

        b.Health = 0;
        await s.Quiet();
        await ana.Told("You find $1,000", () => { Chooses(ana, "body", bea.Number); return Task.CompletedTask; });
        await ana.Told("And this: Gem");
        Assert.Equal((hers.Cash - 1000, hers.Bank), s.Money("bea"));
        Assert.Equal((mine.Cash + 1000, mine.Bank), s.Money("ana"));
        await ana.Told("already searched", () => { Chooses(ana, "body", bea.Number); return Task.CompletedTask; });

        s.Do("/mode freeroam");
        Assert.True(await s.Until(() => ana.Events("target:some").SelectMany(e => e[0]!.AsArray()).Last(t => $"{t!["key"]}" == "scarlett-heists/body")!["target"] is null), "still offered without roleplay");
        Assert.Empty(s.Complaints);
    }
}
