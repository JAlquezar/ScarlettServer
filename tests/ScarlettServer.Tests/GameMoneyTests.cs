using System.Text.Json.Nodes;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>BaseResources/scarlett/money.lua: what is spent in the places of the game is charged to the money of the server, whatever keeps it.</summary>
public sealed class GameMoneyTests
{
    private static JsonArray? Last(CoreBench.Person p) => p.Events("scarlett:money").LastOrDefault();
    private static (long Cash, long Bank) Seen(CoreBench.Person p) => Last(p) is { } e ? (long.Parse($"{e[0]}"), long.Parse($"{e[1]}")) : (-1, -1);
    private static void Says(CoreBench.Person p, string what, Action<MpWriter> first, bool? driving = null)
    {
        MpWriter w = new MpWriter().Array(driving is null ? 1 : 2);
        first(w);
        if (driving is { } on) w.Bool(on);
        p.Client.Emit("scarlett:game:" + what, w);
    }

    [Fact]
    public async Task WhatTheGameCharges_ComesOutOfTheMoneyOfTheServer()
    {
        await using CoreBench s = new("scarlett", null, ("spy/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"),
            ("spy/s.lua", "AddEventHandler('scarlett:money', function(player, cash, bank, why) print(('moved %d %d %s'):format(cash, bank, why)) end)"));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        ana.Client.Emit("scarlett:here", new MpWriter().Array(0));
        Assert.True(await s.Until(() => Seen(ana) == (5000, 15_000)), "it does not know what there is when it comes in");

        Says(ana, "spent", w => w.Int(1200), driving: true);
        Assert.True(await s.Until(() => s.Money("ana") == (3800, 15_000)), $"not charged: {s.Money("ana")}");
        await s.Say("moved -1200 0 Workshop");
        Assert.True(await s.Until(() => Seen(ana) == (3800, 15_000)), "its game is not told what is left");
        Assert.Contains(ana.Events("scarlett:money"), e => $"{e[2]}" == "-1200");
        Says(ana, "spent", w => w.Int(300), driving: false);
        await s.Say("moved -300 0 Shop");

        // More than there is: all that there is, and never less than nothing.
        Says(ana, "moved", w => w.Int(500));
        Assert.True(await s.Until(() => s.Money("ana") == (3000, 15_500)), "not put in");
        await s.Say("moved -500 500 Cash machine");
        Says(ana, "moved", w => w.Int(-1500));
        Assert.True(await s.Until(() => s.Money("ana") == (4500, 14_000)), "not taken out");
        int answers = ana.Events("scarlett:money").Count();
        Says(ana, "moved", w => w.Int(-90_000));
        Assert.True(await s.Until(() => ana.Events("scarlett:money").Count() > answers), "what cannot be done has to be answered, too");
        Assert.Equal((4500L, 14_000L), s.Money("ana"));
        Says(ana, "spent", w => w.Int(99_000), driving: false);
        Assert.True(await s.Until(() => s.Money("ana") == (0, 0)), $"{s.Money("ana")}");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhatTheGameGives_DoesNotCount_UnlessTheOwnerSaysSo()
    {
        await using CoreBench s = new("scarlett");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        int Answers() => ana.Events("scarlett:money").Count();
        async Task Answered(string what, Action<MpWriter> value)
        {
            int before = Answers();
            Says(ana, what, value);
            Assert.True(await s.Until(() => Answers() > before), "no answer: their game would stay with the money that it gave");
        }
        await Answered("earned", w => w.Int(700));
        Assert.Equal((5000L, 15_000L), s.Money("ana"));
        s.Do("/set scarlett_loot 500");
        await Answered("earned", w => w.Int(300));
        await Answered("earned", w => w.Int(300));
        Assert.Equal((5500L, 15_000L), s.Money("ana"));

        // Nothing of what a game may write breaks it.
        foreach (string what in new[] { "spent", "moved", "earned" })
        {
            await Answered(what, w => w.Int(-5));
            if (what == "moved") Assert.Equal((5505L, 14_995L), s.Money("ana"));
            foreach (Action<MpWriter> bad in new Action<MpWriter>[] { w => w.Text("all"), w => w.Raw(MpWriter.Nil), w => w.Number(0.5), w => w.Number(double.NaN), w => w.Int(long.MinValue), w => w.Int(long.MaxValue), w => w.Map(0) }) await Answered(what, bad);
        }
        Assert.Equal((5505L, 14_995L), s.Money("ana"));
        s.Do("/setr scarlett_game_money off");
        await Answered("spent", w => w.Int(1000));
        Assert.Equal((5505L, 14_995L), s.Money("ana"));
        Assert.Empty(s.Complaints);
    }

    [Theory]
    [InlineData("esx")]
    [InlineData("qbcore")]
    public async Task WithAnotherFramework_ItIsItsMoney(string place)
    {
        string id = PretendFrameworks.IdOf(place);
        await using CoreBench s = new("scarlett", files: [($"{id}/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'"), ($"{id}/s.lua", PretendFrameworks.Script(place))]);
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        ana.Client.Emit("scarlett:here", new MpWriter().Array(0));
        Assert.True(await s.Until(() => Last(ana) is not null), "the character has no money");
        (long cash, long bank) = Seen(ana);
        Says(ana, "spent", w => w.Int(40), driving: true);
        Assert.True(await s.Until(() => Seen(ana).Cash + Seen(ana).Bank == cash + bank - 40), $"{cash} {bank} -> {Seen(ana)}");
        Assert.Equal((5000L, 15_000L), s.Money("ana"));
        Assert.Contains("-shop", ana.Client.Of(ScriptMessageKind.Convar).Last(m => m.Name == ScriptWorld.HudConvar).Text);
    }
}
