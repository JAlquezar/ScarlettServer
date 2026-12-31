using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-races.</summary>
public sealed class OfficialRacesTests
{
    /// <summary>Everybody records, a race starts a second after it is opened, and the first one wins 500.</summary>
    private static OfficialScript Open(string after = "120") => new("scarlett-races", prepare: host =>
    {
        string config = Path.Combine(host.Resources.DirectoryPath, "scarlett-races", "config.lua");
        string text = File.ReadAllText(config);
        foreach ((string from, string to) in new[] { ("anybody_records = false", "anybody_records = true"), ("wait = 30", "wait = 1"), ("prizes = { 0,", "prizes = { 500,"), ("after = 120", "after = " + after) })
        {
            Assert.Contains(from, text);
            text = text.Replace(from, to);
        }
        File.WriteAllText(config, text);
    });

    private static void Pass(ScriptClient c, long point) => c.Emit("scarlett-races:passed", new MpWriter().Array(1).Int(point));

    private static async Task Go(OfficialScript s, ScriptClient c, OfficialScript.Driver car, double x, double y)
    {
        (car.X, car.Y) = (x, y);
        await c.Quiet(280);  // the server looks at who records five times each second, and nobody goes faster than 110 m/s
    }

    /// <summary>Records a square of 100 meters, that is a circuit.</summary>
    private static async Task Square(OfficialScript s, ScriptClient c, OfficialScript.Driver car, string name)
    {
        await c.Quiet(200);
        await s.Ask(c, "race record " + name, "recording");
        foreach ((double x, double y) in new[] { (100.0, 0.0), (100, 100), (0, 100) }) await Go(s, c, car, x, y);
        await Go(s, c, car, 0, 0);  // 100 meters more: the start again
        Assert.StartsWith($"saved|{name}|4|", await s.Ask(c, "race save", "saved"));
    }

    private static int Passed(ScriptClient c) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-races:state").Select(m => int.Parse(OfficialScript.Words(m.Data).Split('|')[0])).LastOrDefault();

    private static Action<MpWriter> Track(string name, int laps = 1) => w => w.Map(2).Text("track").Text(name).Text("laps").Int(laps);

    /// <summary>All that the orders do, with the buttons of the page: record, save, start, join, leave, the times and delete.</summary>
    [Fact]
    public async Task ThePage_DoesTheSame_WithTheSameRules()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 3);
        Action<MpWriter> all = w => w.Map(1).Text("all").Bool(true);
        string state = await s.State(a, "look", all);
        Assert.Contains("tracks:[]", state);
        Assert.Contains("may:true", state);
        await s.State(a, "record", Track("one"));
        await s.Hear(a, "in_car");
        var car = new OfficialScript.Driver(s, a, "a");
        var other = new OfficialScript.Driver(s, b, "b");
        await a.Quiet(320);
        foreach (string name in new[] { "", "../x", "a b", new string('x', 4000) }) await s.State(a, "record", Track(name), wait: 320);
        Assert.DoesNotContain("recording:", await s.State(a, "look"));
        Assert.Contains("recording:{", await s.State(a, "record", Track("one"), wait: 320));
        foreach ((double x, double y) in new[] { (100.0, 0.0), (100, 100), (0, 100), (0, 0) }) await Go(s, a, car, x, y);
        Assert.Contains("points:5", await s.State(a, "look"));
        state = await s.State(a, "save", wait: 320);
        Assert.Contains("name:one", state);
        Assert.Contains("loop:true", state);
        Assert.Contains("shape:[[0,0],[100,0],[100,100],[0,100]]", state);

        Assert.Contains("open:true", await s.State(a, "start", Track("one", 1), wait: 320));
        await b.Quiet(100);
        state = await s.State(b, "join");
        Assert.Contains("name:Bea", state);
        Assert.Contains("by:Ana", state);
        await s.State(b, "leave", wait: 320);
        await s.Hear(a, "go");
        Assert.Contains("clock:", await s.State(a, "look"));
        foreach ((double x, double y, int point) in new[] { (100.0, 0.0, 1), (100, 100, 2), (0, 100, 3), (0, 0, 4) })
        {
            await Go(s, a, car, x, y);
            for (int i = 0; i < 40 && Passed(a) < point && !a.Got.Any(m => m.Name == "scarlett-races:end"); i++) { Pass(a, point); await a.Quiet(100); }
        }
        await s.Hear(a, "finished");
        state = await s.State(a, "look", Track("one"));
        Assert.Contains("best:{", state);
        Assert.Contains("name:Ana", state);
        Assert.Contains("mine:true", state);
        Assert.DoesNotContain("race:{", state);
        Assert.Matches(@"record:\{[^}]*time:0:", await s.State(a, "look", w => w.Map(1).Text("all").Bool(true)));
        Assert.Contains("tracks:[]", await s.State(a, "delete", Track("one"), wait: 320));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ThePage_DoesNotRecord_ForWhoMayNot()
    {
        await using var s = new OfficialScript("scarlett-races");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        _ = new OfficialScript.Driver(s, a, "a");
        Assert.Contains("may:false", await s.State(a, "look", w => w.Map(1).Text("all").Bool(true)));
        foreach (string order in new[] { "record", "delete" })
        {
            await s.State(a, order, Track("one"), wait: 320);
            await s.Hear(a, "not_allowed");
        }
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ATrack_IsRecordedByDrivingIt_AndDeleted()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "race", "no_tracks");
        await s.Ask(a, "race record one", "in_car");
        var car = new OfficialScript.Driver(s, a, "a");
        await a.Quiet(200);
        await s.Ask(a, "race record ../x", "bad_name");
        await s.Ask(a, "race save", "not_recording");
        await s.Ask(a, "race record one", "recording");
        Assert.Equal("too_short|1|4", await s.Ask(a, "race save", "too_short"));
        await s.Ask(a, "race cancel", "cancelled");
        await Square(s, a, car, "one");
        await s.Ask(a, "race record one", "taken");
        Assert.Equal("track|one|4|0.4", await s.Ask(a, "race list", "track"));
        await s.Ask(a, "race records one", "no_records");
        await s.Ask(a, "race delete one", "deleted");
        await s.Ask(a, "race", "no_tracks");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WithoutPermission_NobodyRecordsOrDeletes()
    {
        await using var s = new OfficialScript("scarlett-races");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "race record one", "not_allowed");
        await s.Ask(a, "race delete one", "not_allowed");
        s.Server.Host.Access.SetRole("a", "admin");
        await s.Ask(a, "race delete one", "no_track");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ARace_CountsOnlyThePointsThatWerePassed_AndKeepsTheTime()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        var car = new OfficialScript.Driver(s, a, "a");
        await Square(s, a, car, "one");
        long before = s.Server.Host.Players.GetById("a")!.Stats.Money;
        await s.Ask(b, "race join", "no_race");
        Assert.Equal("open|Ana|one|2|1", await s.Ask(a, "race start one 2", "open"));
        await s.Ask(a, "race start one", "busy");
        await s.Hear(a, "go", a.Got.Count - 1);

        Pass(a, 1);  // it is still at the start
        Pass(a, 7);
        await Go(s, a, car, 100, 100);
        Pass(a, 2);  // the first one is missing
        await a.Quiet(150);
        Assert.Equal(0, Passed(a));
        (double X, double Y)[] lap = [(100, 0), (100, 100), (0, 100), (0, 0)];
        for (int i = 0; i < 8; i++)
        {
            await Go(s, a, car, lap[i % 4].X, lap[i % 4].Y);
            Pass(a, i + 1);
            if (i < 7) await a.Until(() => Passed(a) == i + 1, $"the point {i + 1} did not count");
        }
        Assert.StartsWith("finished|Ana|1|0:", await s.Hear(a, "finished"));
        Assert.Equal("prize|500", await s.Hear(a, "prize"));
        await s.Hear(b, "best");  // everybody hears of a record
        await s.Hear(a, "over");
        Assert.Equal(before + 500, s.Server.Host.Players.GetById("a")!.Stats.Money);
        Assert.StartsWith("record|1|Ana|0:", await s.Ask(b, "race records one 2", "record"));
        await s.Ask(b, "race records one", "no_records");  // the ones of another number of laps
        await s.Ask(a, "race start one", "open");           // and there may be another race
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoeverLeaves_DoesNotHoldTheRest()
    {
        await using OfficialScript s = Open(after: "1");
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        var car = new OfficialScript.Driver(s, a, "a");
        var other = new OfficialScript.Driver(s, b, "b", 5);
        // From one place to another: it has no laps, though they ask for them.
        await a.Quiet(200);
        await s.Ask(a, "race record line", "recording");
        foreach (double x in new[] { 200.0, 400, 600 }) await Go(s, a, car, x, 0);
        Assert.StartsWith("saved|line|4|0.6", await s.Ask(a, "race save", "saved"));
        await s.Ask(a, "race start line 5", "far");
        Assert.Equal("open|Ana|line|1|1", await s.Hear(b, "open"));
        await Go(s, a, car, 0, 0);
        Assert.Equal("joined|Bea|2", await s.Ask(b, "race join", "joined"));
        await Task.WhenAll(s.Hear(a, "go"), s.Hear(b, "go"));
        // Nobody drives 200 meters in an instant.
        await Go(s, b, other, 200, 0);
        Pass(b, 1);
        await b.Quiet(100);
        Assert.Equal(0, Passed(b));
        await b.Quiet(900);
        Pass(b, 1);
        await b.Until(() => Passed(b) == 1, "the point did not count");
        await s.Ask(b, "race leave", "left");
        await s.Ask(b, "race leave", "not_in");
        s.Server.Host.KickPlayer("a", "bye");
        await Task.Delay(300);
        await s.Ask(b, "race start line", "open");  // the race of who left is over
        Assert.Empty(s.Complaints);
    }
}
