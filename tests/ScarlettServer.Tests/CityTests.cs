using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-city: what is sold is paid once, and what cannot be given is not paid.</summary>
public sealed class CityTests
{
    private static async Task<(CoreBench.Person Boss, CoreBench.Person Ana)> OpenAsync(CoreBench s, params string[] kinds)
    {
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), ana = await s.EnterAsync("ana", "Ana", 11);
        foreach (string kind in kinds) await boss.Told("Here there is now", "place " + kind);
        return (boss, ana);
    }

    [Fact]
    public async Task TheCashMachine_OpensThePageOfTheBank_WhenItIsThere()
    {
        await using var s = new CoreBench("scarlett scarlett-city scarlett-phone scarlett-bank");
        (_, CoreBench.Person ana) = await OpenAsync(s, "atm");
        ana.Client.Emit("scarlett:place:use", new ScarlettServer.Services.Scripting.MpWriter().Array(1).Int(1));
        Assert.True(await s.Until(() => ana.Events("scarlett-bank:machine").Any()), "the page does not open");
        Assert.False(ana.IsOpen);
        Assert.Empty(s.Complaints);
    }

    private static async Task Enters(CoreBench.Person who, int id, string title)
    {
        who.Client.Emit("scarlett:place:use", new ScarlettServer.Services.Scripting.MpWriter().Array(1).Int(id));
        await who.Sees(title);
    }

    [Fact]
    public async Task AShop_SellsWhatFits_AndTheBagIsUsed()
    {
        await using CoreBench s = new("scarlett scarlett-city", null, ("listener/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"),
            ("listener/s.lua", "AddEventHandler('scarlett:consumed', function(player, what) print(('consumed %s %s %d %d %s'):format(player, what.id, what.food, what.drink, what.stops)) end)\nRegisterCommand('broke', function(player) print('took', TakePlayerMoney(player, 19500, 'test')) end)"));
        (_, CoreBench.Person ana) = await OpenAsync(s, "food", "pharmacy");
        await Enters(ana, 1, "Food shop");
        Assert.Equal(["Water", "Soft drink", "Coffee", "Crisps", "Sandwich", "Burger"], ana.Labels);
        for (int i = 0; i < 4; i++) await ana.Told("Coffee, in your bag", () => ana.Picks("Coffee", "Food shop"));
        await ana.Told("No more of these fit", () => ana.Picks("Coffee", "Food shop"));
        Assert.Equal((4968L, 15_000L), s.Money("ana"));
        Assert.Equal("You have $4,968, and $15,000 in the bank", $"{ana.Menu["note"]}");

        ana.Type("useitem coffee");
        await s.Say($"consumed {ana.Number} coffee 5 20 false");
        Assert.True(await s.Until(() => ana.Events("scarlett-city:health").Any()), "no health");
        await ana.Opens("bag", "Your bag");
        Assert.Equal("3 / 4", $"{ana.Option("Coffee")["value"]}");

        // The first aid kit is the heal of the server.
        await Enters(ana, 2, "Pharmacy");
        await ana.Told("in your bag", () => ana.Picks("First aid kit", "Pharmacy"));
        ana.Type("useitem firstaid");
        await s.Say($"consumed {ana.Number} firstaid 0 0 true");
        Assert.True(await s.Until(() => s.Server.Host.Commands.PollForPlayer("ana").Any(c => c.Type == "heal")), "not healed");

        // Without money nothing goes to the bag, and nothing is taken.
        ana.Type("broke");
        await s.Say("took\ttrue");
        (long cash, long bank) = s.Money("ana");
        await Enters(ana, 2, "Pharmacy");
        await ana.Told("It costs $350, and you do not have it", () => ana.Picks("First aid kit", "Pharmacy"));
        Assert.Equal((cash, bank), s.Money("ana"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheGunShop_AndTheCashMachine()
    {
        await using CoreBench s = new("scarlett scarlett-city");
        (_, CoreBench.Person ana) = await OpenAsync(s, "weapons", "atm");
        await Enters(ana, 1, "Gun shop");
        await ana.Told("Bought: Pistol", () => ana.Picks("Pistol", "Gun shop"));
        Assert.Equal((3800L, 15_000L), s.Money("ana"));
        var got = s.Server.Host.Commands.PollForPlayer("ana").ToArray();
        Assert.Equal(("pistol", "60"), (got.Single(c => c.Type == "give_item").Payload["itemId"], got.Single(c => c.Type == "give_item").Payload["quantity"]));
        // What is in the pocket is not enough: the rest comes from the bank.
        await ana.Told("Bought: Rifle", () => ana.Picks("Rifle", "Gun shop"));
        Assert.Equal((0L, 9_300L), s.Money("ana"));
        await ana.Told("It costs $9,500", () => ana.Picks("Rifle", "Gun shop"));

        await Enters(ana, 2, "Cash machine");
        await ana.Told("You take out $300", () => ana.Picks("Take out", "Cash machine", w => w.Int(300)));
        await ana.Told("You put in $100", () => ana.Picks("Put in", "Cash machine", w => w.Int(100)));
        Assert.Equal((200L, 9_100L), s.Money("ana"));
        ana.Pick("Put in", w => w.Int(201));
        await s.Quiet();
        Assert.Equal((200L, 9_100L), s.Money("ana"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Clothes_AreTheirsWhenTheGamePutsThemOn()
    {
        await using CoreBench s = new("scarlett scarlett-city");
        (_, CoreBench.Person ana) = await OpenAsync(s, "clothes");
        long Asked() => ana.Events("scarlett-city:wear").LastOrDefault() is { } e ? (long)double.Parse($"{e[0]}", System.Globalization.CultureInfo.InvariantCulture) : 0;
        void Worn(long piece, bool fine) => ana.Client.Emit("scarlett-city:worn", new ScarlettServer.Services.Scripting.MpWriter().Array(2).Int(piece).Bool(fine));

        await Enters(ana, 1, "Clothes shop");
        await ana.Picks("For her", "For her");
        await ana.Picks("Tops & Tees", "Tops & Tees");
        string piece = ana.Labels[0];
        Assert.Equal("$60", $"{ana.Option(piece)["value"]}");
        await ana.Picks(piece, "Tops & Tees");
        Assert.True(await s.Until(() => Asked() != 0), "nothing is put on");
        long number = Asked();
        // One at a time, and an answer about another piece is nothing.
        await ana.Picks(ana.Labels[1], "Tops & Tees");
        Worn(number + 1, true);
        await s.Quiet();
        Assert.Equal((4940L, 15_000L), s.Money("ana"));
        await ana.Told("You have your money back", () => { Worn(number, false); return Task.CompletedTask; });
        Assert.Equal((5000L, 15_000L), s.Money("ana"));
        Worn(number, false);

        await ana.Picks(piece, "Tops & Tees");
        await ana.Told("yours for ever", () => { Worn(number, true); return Task.CompletedTask; });
        await ana.Picks(piece, "Tops & Tees");
        Assert.Equal("Yours", $"{ana.Option(piece)["value"]}");
        Assert.Equal((4940L, 15_000L), s.Money("ana"));

        await ana.Opens("clothes", "Your clothes");
        await ana.Picks(piece, piece);
        await ana.Picks("Throw it away", "Your clothes");
        Assert.Empty(ana.Labels);

        // Somebody who leaves before their game answers has what they paid.
        await Enters(ana, 1, "Clothes shop");
        await ana.Picks("For her", "For her");
        await ana.Picks("Tops & Tees", "Tops & Tees");
        await ana.Picks(piece, "Tops & Tees");
        Assert.Equal((4880L, 15_000L), s.Money("ana"));
        s.Forget(ana);
        s.Do("/kick ana");
        ana = await s.EnterAsync("ana", "Ana", 11);
        await ana.Opens("clothes", "Your clothes");
        Assert.Equal([piece], ana.Labels);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheDealer_IsTheGarage()
    {
        await using CoreBench s = new("scarlett scarlett-city scarlett-garage");
        (_, CoreBench.Person ana) = await OpenAsync(s, "dealer", "garage");
        ana.Client.Emit("scarlett:place:use", new ScarlettServer.Services.Scripting.MpWriter().Array(1).Int(1));
        Assert.True(await s.Until(() => ana.Events("scarlett-garage:open").Any(e => $"{e[0]}" == "shop")), "the shop did not open");
        ana.Client.Emit("scarlett:place:use", new ScarlettServer.Services.Scripting.MpWriter().Array(1).Int(2));
        Assert.True(await s.Until(() => ana.Events("scarlett-garage:open").Any(e => $"{e[0]}" == "cars")), "the garage did not open");
        s.Do("/resource stop scarlett-garage");
        await ana.Told("It is closed", () => { ana.Client.Emit("scarlett:place:use", new ScarlettServer.Services.Scripting.MpWriter().Array(1).Int(1)); return Task.CompletedTask; });
        Assert.Empty(s.Complaints);
    }
}
