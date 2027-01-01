using System.IO;
using System.Text;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-builder: the things that an admin puts in the city.</summary>
public sealed class OfficialBuilderTests
{
    private static OfficialScript Open() => new("scarlett-builder", prepare: host => File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"),
        "setr scarlett_language en\nadd_ace identifier.a command.build allow\n"));

    private static void Put(ScriptClient c, double x, string model = "prop_am_bench_01a", bool solid = true) =>
        c.Emit("scarlett-builder:put", new MpWriter().Array(6).Array(1).Text(model).Number(x).Number(20.126).Number(-3).Number(90).Bool(solid));
    private static string[] Of(ScriptClient c, string name) => [.. c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-builder:" + name).Select(m => OfficialScript.Words(m.Data))];

    [Fact]
    public async Task WhatAnAdminPuts_IsToldToEverybody_AndStays()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        b.Emit("scarlett-builder:ready", new MpWriter().Array(0));
        await b.Until(() => Of(b, "all").SequenceEqual(["0|"]), "the map does not come");

        Put(b, 5);  // she may not
        b.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "build prop_am_bench_01a"));
        await b.Quiet(300);
        Assert.Empty(Of(b, "one"));
        Assert.Empty(Of(b, "hold"));

        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "build prop_am_bench_01a"));
        await a.Until(() => Of(a, "hold").SequenceEqual(["prop_am_bench_01a"]), "the thing is not in the hand");
        Assert.StartsWith("bad_model|../x", await s.Ask(a, "build ../x", "bad_model"));
        Put(a, 10.5);
        await a.Until(() => Of(a, "one").Length == 1, "it is not put");
        await b.Until(() => Of(b, "one").Length == 1, "the others are not told");
        Assert.Equal("1|1|object prop_am_bench_01a 10.50 20.13 -3.00 heading 90.0", Of(b, "one")[0]);
        Put(a, 11, solid: false);
        foreach (string bad in new[] { "", "a b", "a\nobject b", new string('x', 65) }) Put(a, 12, bad);
        Put(a, double.NaN);
        Put(a, 1e9);
        a.Emit("scarlett-builder:put", new MpWriter().Array(6).Array(3).Int(255).Int(0).Int(300).Number(1).Number(2).Number(3).Number(0).Bool(true));
        a.Emit("scarlett-builder:put", new MpWriter().Array(6).Array(3).Int(255).Int(0).Int(10).Number(1).Number(2).Number(3).Number(0).Bool(true));
        await a.Until(() => Of(a, "one").Length == 3, "the light is not put");
        await b.Until(() => Of(b, "one").Length == 3, "the light is not told");
        Assert.Equal(["2|2|object prop_am_bench_01a 11.00 20.13 -3.00 heading 90.0 solid no", "3|3|light 1.00 2.00 3.00 color 255 0 10"], Of(b, "one")[1..]);

        // A line that is another one now is not removed.
        a.Emit("scarlett-builder:remove", new MpWriter().Array(2).Int(1).Text("object other 1 2 3"));
        b.Emit("scarlett-builder:remove", new MpWriter().Array(2).Int(1).Text("object prop_am_bench_01a 10.50 20.13 -3.00 heading 90.0"));
        await a.Quiet(200);
        await b.Quiet(200);
        Assert.Equal(3, Of(b, "one").Length);
        a.Emit("scarlett-builder:remove", new MpWriter().Array(2).Int(1).Text("object prop_am_bench_01a 10.50 20.13 -3.00 heading 90.0"));
        await a.Until(() => Of(a, "one").Length == 4, "it is not removed");
        await b.Until(() => Of(b, "one").Length == 4, "the removed one is not told");

        b.Emit("scarlett-builder:hide", new MpWriter().Array(5).Text("0x3505FBFE0F42198F").Number(1).Number(2).Number(3).Number(0.5));
        foreach (string bad in new[] { "bench", "0x35", "0x3505FBFE0F42198F\nshow a" }) a.Emit("scarlett-builder:hide", new MpWriter().Array(5).Text(bad).Number(1).Number(2).Number(3).Number(0.5));
        a.Emit("scarlett-builder:hide", new MpWriter().Array(5).Text("0x3505FBFE0F42198F").Number(1).Number(2).Number(3).Number(0.5));
        await a.Until(() => Of(a, "one").LastOrDefault() == "5|3|hide 0x3505FBFE0F42198F 1.00 2.00 3.00 radius 0.5", "the piece is not hidden");
        await s.Ask(a, "build show a.b", "bad_part");
        await s.Ask(a, "build show int_ufo_1", "put");
        Assert.Equal("6|4|show int_ufo_1", Of(a, "one")[^1]);

        // The file is a map for any resource.
        await s.Ask(a, "build save ../x", "bad_name");
        string saved = await s.Ask(a, "build save square", "saved");
        Assert.EndsWith("|maps/square.map", saved);
        MapFile.Found found = MapFile.Check(File.ReadAllBytes(Path.Combine(s.Folder, "maps", "square.map")));
        Assert.Equal((true, 1, 1, 0), (found.IsMap, found.Objects, found.Lights, found.Wrong.Count));

        // And what there is stays when the resource starts again.
        s.Do("/resource restart scarlett-builder");
        await b.Until(() => { b.Emit("scarlett-builder:ready", new MpWriter().Array(0)); return Of(b, "all").LastOrDefault() is { } all && all.Contains("light 1.00") && all.StartsWith("0|object"); }, "it was lost");
        await s.Ask(a, "build clear", "clear");
        await s.Ask(a, "build clear yes", "cleared");
        await s.Ask(a, "build undo", "nothing");
        Assert.Contains("Bea is not allowed to use /build", Assert.Single(s.Complaints));
    }
}
