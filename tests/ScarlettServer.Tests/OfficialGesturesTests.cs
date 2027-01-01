using System.Globalization;
using System.IO;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-gestures in the server: one asks, the other one says yes, and both begin at the same time.</summary>
public sealed class OfficialGesturesTests
{
    private static string Folder => Path.Combine(OfficialScript.Repo, "bazaar", "scarlett-gestures");
    private static CoreBench Open(Func<string, string>? config = null) => new("scarlett", null,
        [.. Directory.GetFiles(Folder).Select(f => ("scarlett-gestures/" + Path.GetFileName(f), Path.GetFileName(f) == "config.lua" && config is not null ? config(File.ReadAllText(f)) : File.ReadAllText(f)))]);

    private static void Asks(CoreBench.Person who, string what) => who.Client.Emit("scarlett-gestures:two", new MpWriter().Array(1).Text(what));
    private static void Says(CoreBench.Person who, bool yes) => who.Client.Emit("scarlett-gestures:answer", new MpWriter().Array(1).Bool(yes));
    private static void Ready(CoreBench.Person who, bool can = true) => who.Client.Emit("scarlett-gestures:ready", new MpWriter().Array(1).Bool(can));
    private static int Times(CoreBench.Person who, string what) => who.Events("scarlett-gestures:" + what).Count();
    private static double Number(object? node) => double.Parse($"{node}", CultureInfo.InvariantCulture);

    [Fact]
    public async Task OneAsks_TheOtherSaysYes_AndBothBeginAtOnce()
    {
        await using CoreBench s = Open();
        CoreBench.Person a = await s.EnterAsync("a", "Ana", 100), b = await s.EnterAsync("b", "Bea", 102), far = await s.EnterAsync("c", "Carl", 140);
        await far.Told("nobody near you", () => { Asks(far, "hug"); return Task.CompletedTask; });
        await a.Told("You have asked Bea: Hug", () => { Asks(a, "hug"); return Task.CompletedTask; });
        await b.Told("Ana asks you: Hug");
        Assert.Equal(1, Times(b, "asked"));
        await a.Told("Wait a little", () => { Asks(a, "highfive"); return Task.CompletedTask; });
        Says(b, true);
        Assert.True(await s.Until(() => Times(a, "prepare") == 1 && Times(b, "prepare") == 1), "nobody was told to get ready");

        var one = a.Events("scarlett-gestures:prepare").Single();
        var two = b.Events("scarlett-gestures:prepare").Single();
        Assert.Equal(("hug", "a", "hug", "b"), ($"{one[0]}", $"{one[1]}", $"{two[0]}", $"{two[1]}"));
        // The one who asked stays, and looks at the other one: to the east.
        Assert.Equal(100, Number(one[2]![0]), 1);
        Assert.Equal(one[2]!.ToJsonString(), two[2]!.ToJsonString());
        Assert.Equal(270, Number(one[3]), 1);

        Ready(a);
        await s.Quiet();
        Assert.Equal(0, Times(a, "begin"));
        Ready(b);
        Assert.True(await s.Until(() => Times(a, "begin") == 1 && Times(b, "begin") == 1), "they do not begin");
        // Who is doing one is not asked for another.
        await s.Quiet(4200);
        await far.Told("nobody near you", () => { Asks(far, "hug"); return Task.CompletedTask; });
        b.Client.Emit("scarlett-gestures:end", new MpWriter().Array(0));
        Assert.True(await s.Until(() => Times(a, "over") == 1 && Times(b, "over") == 1), "it does not end for both");
        b.Client.Emit("scarlett-gestures:end", new MpWriter().Array(0));
        await s.Quiet();
        Assert.Equal(1, Times(a, "over"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task NobodyIsMadeToDoIt()
    {
        await using CoreBench s = Open();
        CoreBench.Person a = await s.EnterAsync("a", "Ana", 100), b = await s.EnterAsync("b", "Bea", 102);
        // Nobody asked: an answer, a "ready" and an end of somebody who sends them anyway do nothing.
        Says(b, true); Ready(b); b.Client.Emit("scarlett-gestures:end", new MpWriter().Array(0));
        a.Client.Emit("scarlett-gestures:two", new MpWriter().Array(1).Text("sit"));
        a.Client.Emit("scarlett-gestures:two", new MpWriter().Array(1).Int(4));
        await s.Quiet();
        Assert.Equal(0, Times(a, "prepare") + Times(b, "prepare") + Times(b, "asked"));

        Asks(a, "shove");
        await b.Told("Ana asks you: Push them to the ground");
        await a.Told("Bea does not want to", () => { Says(b, false); return Task.CompletedTask; });
        Says(b, true);
        await s.Quiet(4200);
        Assert.Equal(0, Times(a, "prepare"));

        // One of them cannot: neither does it.
        Asks(a, "shove");
        Assert.True(await s.Until(() => Times(b, "asked") == 2));
        Says(b, true);
        Assert.True(await s.Until(() => Times(b, "prepare") == 1));
        Ready(b, false);
        Assert.True(await s.Until(() => Times(a, "over") == 1 && Times(b, "over") == 1));
        Assert.Equal("cannot", $"{a.Events("scarlett-gestures:over").Single()[0]}");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ItCanBeOff_AndAnOldConfigurationIsGood()
    {
        await using (CoreBench s = Open(c => c.Replace("together = true", "together = false")))
        {
            CoreBench.Person a = await s.EnterAsync("a", "Ana", 100), b = await s.EnterAsync("b", "Bea", 102);
            Asks(a, "hug");
            await s.Quiet();
            Assert.Equal(0, Times(b, "asked"));
        }
        // The file of whoever had it before does not know these options.
        await using CoreBench old = Open(c => string.Join('\n', c.Split('\n').Where(l => !l.Contains("together"))));
        CoreBench.Person x = await old.EnterAsync("a", "Ana", 100), y = await old.EnterAsync("b", "Bea", 102);
        Asks(x, "hug");
        Assert.True(await old.Until(() => Times(y, "asked") == 1));
        Assert.Empty(old.Complaints);
    }

    /// <summary>Each one has its two files, and they are in the list of what each game downloads.</summary>
    [Fact]
    public void EachGestureForTwo_HasItsTwoMovements()
    {
        string list = File.ReadAllText(Path.Combine(Folder, "list.lua"));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(list, @"'two:(\w+)'").Select(m => m.Groups[1].Value).Order()];
        string[] files = [.. Directory.GetFiles(Path.Combine(Folder, "motions"), "*.bvh").Select(f => Path.GetFileNameWithoutExtension(f)).Order()];
        Assert.NotEmpty(named);
        Assert.Equal(named.SelectMany(n => new[] { n + "_a", n + "_b" }), files);
        Assert.Contains("'motions/*.bvh'", File.ReadAllText(Path.Combine(Folder, "fxmanifest.lua")));
    }
}
