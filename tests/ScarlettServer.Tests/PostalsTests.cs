using System.Text.Json.Nodes;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-postals in the server: the codes of the places with streets, the ones of a file, /postal, and what the other resources ask for.</summary>
public sealed class PostalsTests
{
    private const int Across = 45, Down = 50;

    /// <summary>What a game says: streets from 1024 metres to the west of the middle to 1024 to the east, and nowhere else. And one square more, if it is said.</summary>
    private static string Streets(int also = -1)
    {
        var map = new char[Across * Down];
        for (int i = 0; i < map.Length; i++) map[i] = i == also || i % Across is >= 21 and < 25 && i / Across is >= 18 and < 22 ? '1' : '0';
        return new string(map);
    }

    private static void Says(CoreBench.Person who, string? streets) =>
        who.Client.Emit("scarlett-postals:here", streets is null ? new MpWriter().Array(1).Bool(false) : new MpWriter().Array(1).Text(streets));

    private static JsonArray Way(CoreBench.Person who) => who.Events("scarlett-postals:way").Last();

    private static readonly (string, string)[] Asker =
    [
        ("asker/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n"),
        ("asker/s.lua", """
            RegisterCommand('ask', function(_, args)
                local at = vector3(tonumber(args[1]) + 0.0, tonumber(args[2]) + 0.0, 5.0)
                local mine, theirs = exports['scarlett-postals']:NearestPostal(at), exports['nearest-postal']:getPostalServer({ at.x, at.y })
                print('near', mine and mine.code, mine and math.floor(mine.metres), theirs and theirs.code, theirs and math.floor(theirs.dist))
            end, true)
            RegisterCommand('where', function(_, args) local one = exports['scarlett-postals']:FindPostal(args[1]) print('where', args[1], one and one.x, one and one.y) end, true)
            """),
    ];

    [Fact]
    public async Task EachPlaceWithStreets_HasItsCode_AndThereIsAWayToIt()
    {
        await using CoreBench s = new("scarlett scarlett-postals", null, Asker);
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 100);
        await s.Quiet();
        await ana.Told("The postal codes are not known yet", "postal");
        Says(ana, "0101");  // it is not a map
        Says(ana, new string('0', Across * Down));
        await s.Quiet();
        await ana.Told("The postal codes are not known yet", "postal");
        Says(ana, Streets());
        Assert.True(await s.Until(() => ana.Events("scarlett-postals:codes").Any(e => $"{e[1]}" == Streets())), "nobody told the codes");

        // The next one to the east is 100 more, and to the north 1 more.
        await ana.Told("You are at 5640", "postal");
        s.Do("/ask 100 100"); await s.Say("near\t5640\t39\t5640\t39");
        s.Do("/ask 356 100"); await s.Say("near\t5740");
        s.Do("/ask 100 356"); await s.Say("near\t5641");
        s.Do("/ask 5000 100"); await s.Say("near\t5940\t4104");  // from far away, the last one
        s.Do("/where 5641"); await s.Say("where\t5641\t128.0\t384.0");
        s.Do("/where 1000"); await s.Say("where\t1000\tnil");

        await ana.Told("The way to 5941 is on your map: 8", "postal 5941");
        Assert.Equal(("5941", "896", "384"), ($"{Way(ana)[0]}", $"{Way(ana)[1]}", $"{Way(ana)[2]}"));
        await ana.Told("There is no postal code 1000", "postal 1000");
        ana.Type("postal off");
        Assert.True(await s.Until(() => Way(ana).Count == 0), "the way stayed");
        ana.Type("postal hide");
        Assert.True(await s.Until(() => ana.Events("scarlett-postals:screen").Any(e => $"{e[0]}" is "False" or "false")), "it is still on the screen");

        // It is kept: also for a player whose game cannot say it.
        s.Do("/resource restart scarlett-postals");
        CoreBench.Person bea = await s.EnterAsync("bea", "Bea", 300);
        await bea.Told("You are at 5740", "postal");
        Says(bea, null);
        Assert.True(await s.Until(() => bea.Events("scarlett-postals:codes").Any(e => $"{e[1]}" == Streets())), "who cannot know it was not told");

        s.Do("setr scarlett_postals off");
        await bea.Told("The postal codes are off in this server", "postal");
        s.Do("/ask 100 100"); await s.Say("near\tnil\tnil\tnil\tnil");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task OneWhoSaysSomethingElse_ChangesNothing()
    {
        await using CoreBench s = new("scarlett scarlett-postals", null, Asker);
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 100), bea = await s.EnterAsync("bea", "Bea", 100), liar = await s.EnterAsync("liar", "Liar", 100);
        string other = Streets(also: 0);
        for (int i = 0; i < 3; i++) Says(liar, other);  // alone, it is what there is
        Assert.True(await s.Until(() => liar.Events("scarlett-postals:codes").Any(e => $"{e[1]}" == other)), "the first one is not heard");
        s.Do("/where 1000"); await s.Say("where\t1000\t-11648.0");
        Says(ana, Streets());
        Says(bea, Streets());
        Assert.True(await s.Until(() => bea.Events("scarlett-postals:codes").Any(e => $"{e[1]}" == Streets())), "two do not win over one");
        for (int i = 0; i < 3; i++) Says(liar, other);
        await s.Quiet();
        s.Do("/where 1000"); await s.Say("where\t1000\tnil");
    }

    [Fact]
    public async Task TheFileOfTheOwner_TakesTheirPlace_AsInNearestPostal()
    {
        (string, string)[] own =
        [
            ("mycodes/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nfile 'new-postals.json'\npostal_file 'new-postals.json'\n"),
            ("mycodes/new-postals.json", """[ { "x": 90, "y": 10.5, "code": "512" }, { "x": 400, "y": 10, "code": 513 }, { "x": 0, "y": 0, "code": "far too long" }, { "code": "7" }, { "x": 900, "y": 10, "code": "b-2" } ]"""),
        ];
        await using CoreBench s = new("scarlett scarlett-postals", null, [.. Asker, .. own]);
        await s.Say("3 postal codes of mycodes/new-postals.json");
        await s.Say("2 entries are not a code");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 100);
        Says(ana, Streets());
        Assert.True(await s.Until(() => ana.Events("scarlett-postals:codes").Any()), "nobody told the codes");
        Assert.Equal("513", $"{ana.Events("scarlett-postals:codes").Last()[0]![1]![2]}");
        await ana.Told("You are at 512", "postal");
        await ana.Told("The way to B-2 is on your map", "postal b-2");
        s.Do("/ask 380 0"); await s.Say("near\t513\t22\t513\t22");

        // Without it, the ones of Scarlett; and again when it comes back.
        s.Do("/resource stop mycodes");
        await ana.Told("You are at 5640", "postal");
        Assert.True(await s.Until(() => ana.Events("scarlett-postals:codes").Last()[0] is JsonValue), "the map has the ones of before");
        s.Do("/resource start mycodes");
        Assert.True(await s.Until(() => ana.Events("scarlett-postals:codes").Last()[0] is JsonArray { Count: 3 }), "they did not come back");
    }

    [Fact]
    public async Task ThePolice_IsToldTheCode()
    {
        await using CoreBench s = new("scarlett scarlett-postals scarlett-roleplay");
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10), cop = await s.EnterAsync("cop", "Cop", 300);
        Says(ana, Streets());
        await s.Quiet();
        s.Do($"/setjob {cop.Number} police 1");
        await cop.Told("You are working", "duty");
        await cop.Told("Ana, postal 5640, at 290 m: they rob me. It is in /job", () => { ana.Type("call police they rob me"); return Task.CompletedTask; });
        await cop.Opens("job", "Police");
        await cop.Picks("Calls", "Calls");
        Assert.Equal("5640, 0 min ago", $"{cop.Option("Ana")["value"]}");
        cop.Pick("Ana");
        Assert.True(await s.Until(() => cop.Events("scarlett-roleplay:mark").Any(e => $"{e[4]}" == "5640")), "the mark does not say it");
        Assert.Empty(s.Complaints);
    }
}
