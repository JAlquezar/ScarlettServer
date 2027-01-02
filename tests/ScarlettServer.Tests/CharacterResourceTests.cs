using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>BaseResources/character: who has to make a character, where, and what is kept. The page and the game are in the tests of the launcher.</summary>
public sealed class CharacterResourceTests
{
    private const long Jacket = 0xC1676513, Shoes = 0x32EDDEE1;  // the first one does not fit in an int of 32 bits

    private static int Bucket(CoreBench s, string id) => s.Server.Host.UdpRelay!.FindPlayer(id)?.Bucket ?? -1;
    private static CharacterAppearance Kept(CoreBench s, string id) => s.Server.Host.Players.GetById(id)!.Appearance!;
    private static void Hello(CoreBench.Person who) => who.Client.Emit("character:hello", new MpWriter().Array(0));
    private static void In(CoreBench.Person who) => who.Client.Emit("character:in", new MpWriter().Array(0));
    private static MpWriter Made(string body, string? model, params long[] pieces)
    {
        MpWriter w = new MpWriter().Array(3).Text(body).Text(model).Array(pieces.Length);
        foreach (long p in pieces) w.Int(p);
        return w;
    }

    [Fact]
    public async Task WhoeverIsNew_MakesTheirCharacter_Alone_AndItIsKept()
    {
        await using var s = new CoreBench("character", null, ("own/fxmanifest.lua", "fx_version 'cerulean'\ngame 'common'\nserver_script 's.lua'"),
            ("own/s.lua", "AddEventHandler('scarlett:characterMade', function(player, body, first) print('made', GetPlayerName(player), body, first) end)"));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        In(ana);  // nobody has asked them
        await s.Quiet();
        Assert.Equal(0, Bucket(s, "ana"));

        Hello(ana);
        Assert.True(await s.Until(() => ana.Events("character:make").Any()), "is not asked for a character");
        var places = ana.Events("character:make").Single();
        ServerConfig c = s.Server.Config;
        Assert.Equal(c.CreatorSpawnX, double.Parse($"{places[0]![0]}", System.Globalization.CultureInfo.InvariantCulture), 3);
        Assert.Equal(c.CreatorSpawnHeading * 180 / Math.PI, double.Parse($"{places[0]![3]}", System.Globalization.CultureInfo.InvariantCulture), 3);
        Assert.Equal(c.WorldSpawnY, double.Parse($"{places[1]![1]}", System.Globalization.CultureInfo.InvariantCulture), 3);
        Assert.Equal(0, Bucket(s, "ana"));  // until their page is seen, they go nowhere

        In(ana);
        Assert.True(await s.Until(() => Bucket(s, "ana") == 7000 + ana.Number), "is not alone");
        ana.Client.Emit("character:done", Made("lucia", null, Jacket, unchecked((int)Jacket), Shoes));
        await s.Say("made\tAna\tlucia\ttrue");
        Assert.True(await s.Until(() => Bucket(s, "ana") == 0), "is left alone");
        Assert.True(Kept(s, "ana").Completed);
        Assert.Equal("lucia", Kept(s, "ana").BaseType);
        Assert.Equal(["0xC1676513", "0x32EDDEE1"], Kept(s, "ana").Items);
        Assert.True(await s.Until(() => ana.Events("character:kept").Any(e => $"{e[0]}" is "True" or "true")), "is not told");

        Hello(ana);  // the resource started again
        await s.Quiet();
        Assert.Single(ana.Events("character:make"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoeverDoesNotSeeThePage_IsNotKept_AndIsAskedTheNextTime()
    {
        await using var s = new CoreBench("character");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        Hello(ana);
        Assert.True(await s.Until(() => ana.Events("character:make").Any()), "is not asked for a character");
        In(ana);
        Assert.True(await s.Until(() => Bucket(s, "ana") == 7000 + ana.Number), "is not alone");
        ana.Client.Emit("character:out", new MpWriter().Array(0));
        Assert.True(await s.Until(() => Bucket(s, "ana") == 0), "is left alone");
        Assert.False(Kept(s, "ana").Completed);
        Hello(ana);
        Assert.True(await s.Until(() => ana.Events("character:make").Count() == 2), "is not asked again");

        // The resource stops in the middle: nobody stays alone for ever.
        In(ana);
        Assert.True(await s.Until(() => Bucket(s, "ana") == 7000 + ana.Number), "is not alone");
        s.Do("/base character off");
        Assert.True(await s.Until(() => Bucket(s, "ana") == 0), "stays alone");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhatMakesNoSense_IsNotKept_AndLeavesNobodyInside()
    {
        await using var s = new CoreBench("character");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana"), eve = await s.EnterAsync("eve", "Eve", 5);
        foreach ((CoreBench.Person who, MpWriter what) in new[] { (ana, Made("dragon", null)), (eve, Made("ped", "nothing")) })
        {
            Hello(who);
            Assert.True(await s.Until(() => who.Events("character:make").Any()), "is not asked for a character");
            In(who);
            Assert.True(await s.Until(() => Bucket(s, who.Client.Number == ana.Number ? "ana" : "eve") == 7000 + who.Number), "is not alone");
            who.Client.Emit("character:done", what);
            Assert.True(await s.Until(() => who.Events("character:kept").Any()), "is not told");
        }
        Assert.True(await s.Until(() => Bucket(s, "ana") == 0 && Bucket(s, "eve") == 0), "somebody is left alone");
        Assert.False(Kept(s, "ana").Completed || Kept(s, "eve").Completed);
    }

    [Fact]
    public async Task SomebodyOfTheStreet_IsKeptWithTheirModel_AndCanBeChangedLater_UnlessTheOwnerSaysNo()
    {
        await using var s = new CoreBench("character");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        ana.Client.Emit("character:done", Made("ped", "0x1F2E3D4C5B6A7988", Shoes));
        Assert.True(await s.Until(() => Kept(s, "ana").Completed), "is not kept");
        Assert.Equal(("ped", "0x1F2E3D4C5B6A7988"), (Kept(s, "ana").BaseType, Kept(s, "ana").ModelHash));
        s.Do("/setr scarlett_character_edit off");
        await s.Quiet(1100);
        ana.Client.Emit("character:done", Made("jason", null));
        await s.Quiet();
        Assert.Equal("ped", Kept(s, "ana").BaseType);
        // The order of the owner counts always.
        s.Do("/creator Ana");
        Assert.True(await s.Until(() => ana.Events("character:make").Any()), "/creator does not ask");
        ana.Client.Emit("character:done", Made("jason", null));
        Assert.True(await s.Until(() => Kept(s, "ana") is { Completed: true, BaseType: "jason" }), "what the owner asked for is not kept");
    }

    /// <summary>The older menu of the game only opens when there is no page that does it: with both, one was over the other.</summary>
    [Fact]
    public async Task TheGameIsAskedForItsOwnMenu_OnlyWithoutTheResource()
    {
        await using var s = new CoreBench("character");
        string token = await s.Server.JoinAsync("ana", "Ana");
        async Task<bool> Asks() => JsonDocument.Parse(await s.Server.Http.GetStringAsync($"/api/player/profile?token={Uri.EscapeDataString(token)}")).RootElement.GetProperty("requireCreator").GetBoolean();
        Assert.False(await Asks());
        s.Do("/nui off");
        Assert.True(await Asks());
        s.Do("/nui on");
        Assert.False(await Asks());
        s.Do("/base character off");
        Assert.True(await s.Until(() => !s.Server.Host.Resources.IsRunning("character")), "it does not stop");
        Assert.True(await Asks());
        s.Do("/creator off");
        Assert.False(await Asks());
    }

    [Fact]
    public async Task NobodyIsAsked_WhenTheOwnerDoesNotWantIt()
    {
        await using var s = new CoreBench("character", c => c.RequireInitialCharacterCreator = false);
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana");
        Hello(ana);
        await s.Quiet();
        Assert.Empty(ana.Events("character:make"));
    }
}
