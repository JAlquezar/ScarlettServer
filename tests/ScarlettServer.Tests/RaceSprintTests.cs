using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.RaceBench;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-races: a race to the mark that somebody has on their map.</summary>
public sealed class RaceSprintTests
{
    private static readonly (string, string)[] Quick = [("wait = 20, racers = 12", "wait = 1, racers = 2"), ("rest = 30", "rest = 1")];

    /// <summary>Writes the order, and their game says where its mark is.</summary>
    private static async Task<string> Sprint(OfficialScript s, ScriptClient c, (double X, double Y)? mark, string answer)
    {
        int asked = Times(c, "where"), before = c.Got.Count;
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "race sprint"));
        await c.Until(() => Times(c, "where") > asked, "the server did not ask for the mark");
        c.Emit("scarlett-races:there", mark is var (x, y) ? new MpWriter().Array(2).Number(x).Number(y) : new MpWriter().Array(0));
        return await s.Hear(c, answer, before);
    }

    [Fact]
    public async Task ASprint_IsInTheCity_AndTheFirstOneThereWins()
    {
        await using OfficialScript s = Open(more: Quick);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 20), c = await s.EnterAsync("c", "Carl", 30), far = await s.EnterAsync("d", "Dan", 500);
        await s.Ask(a, "race sprint", "in_car");
        OfficialScript.Driver car = new(s, a, "a"), other = new(s, b, "b", 20), third = new(s, c, "c", 30);
        await s.Seated((a, "a", car), (b, "b", other), (c, "c", third));
        await Sprint(s, a, null, "no_mark");
        Assert.Equal("mark_near|100|300", await Sprint(s, a, (100, 0), "mark_near"));
        Assert.StartsWith("mark_far|50", await Sprint(s, a, (50_000, 0), "mark_far"));
        a.Emit("scarlett-races:there", new MpWriter().Array(2).Number(400).Number(0));  // nobody asked
        await a.Quiet(200);
        Assert.Equal(0, Times(a, "track"));

        Assert.Equal("sprint_yours|0.4|1", await Sprint(s, a, (400, 0), "sprint_yours"));
        Assert.Equal("sprint_open|Ana|0.4|1", await s.Hear(b, "sprint_open"));
        await s.Ask(b, "race join", "joined");
        await s.Ask(c, "race join", "full");
        await s.Ask(far, "race join", "no_race");
        Assert.DoesNotContain(far.Got, m => m.Name == "scarlett-races:tell" && OfficialScript.Words(m.Data).StartsWith("sprint_open", StringComparison.Ordinal));
        Assert.Contains("sprint:true", Told(b, "track"));
        await Task.WhenAll(s.Hear(a, "go"), s.Hear(b, "go"));
        Assert.Equal(0, s.Server.Relay.Snet2Transport!.TryGetSessionByPlayerId("a", out Snet2ServerSession? one) ? one!.BucketId : -1);
        await s.Ask(a, "race back", "no_back");

        // Bea arrives first. Ana leads at the beginning, and is the second one.
        Task first = Drive(a, car, 200, 0);
        await Drive(b, other, 60, 0);
        await first;
        await a.Until(() => Told(a, "state") == "[0,1,2]", $"Ana is not the first one: {Told(a, "state")}");
        Pass(a, 1);  // what their game says does not matter
        await a.Quiet(200);
        Assert.Equal(0, Times(a, "arrived"));
        await Drive(b, other, 400, 0);
        Assert.StartsWith("sprint_finished|Bea|1|0:", await s.Hear(b, "sprint_finished"));
        Assert.Equal("hurry|60", await s.Hear(a, "hurry"));
        Assert.Equal(1, Times(b, "end"));
        await Drive(a, car, 390, 0);
        Assert.StartsWith("sprint_finished|Ana|2|0:", await s.Hear(a, "sprint_finished"));
        await a.Until(() => Times(a, "end") == 1, "it did not end");
        Assert.Equal(5000, s.Server.Host.Players.GetById("b")!.Stats.Money);  // it has no prize
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoAppearsNearer_OrLeavesBefore_IsOut()
    {
        await using OfficialScript s = Open(more: [("wait = 20, racers = 12", "wait = 1, racers = 12"), ("rest = 30", "rest = 9")]);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 20);
        OfficialScript.Driver car = new(s, a, "a"), other = new(s, b, "b", 20);
        await s.Seated((a, "a", car), (b, "b", other));
        await Sprint(s, a, (1000, 0), "sprint_yours");
        await s.Ask(a, "race sprint", "already");
        await s.Ask(a, "race record x-1", "recording");  // that is not a race
        await s.Ask(a, "race cancel", "cancelled");
        await s.Ask(b, "race join", "joined");
        await b.Until(() => Times(b, "count") == 1, "the count did not begin", 6000);
        await Drive(b, other, 110, 0);
        await s.Hear(b, "sprint_early");
        await s.Hear(a, "go");
        await Go(s, a, car, 990, 0);
        await s.Hear(a, "sprint_jumped");
        Assert.Equal(0, Times(a, "arrived"));
        Assert.Equal((1, 1), (Times(a, "end"), Times(b, "end")));
        await s.Ask(a, "race sprint", "resting");
        await s.Ask(a, "race leave", "not_in");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ASprint_IsInThePage_AndWhoeverLeavesEndsIt()
    {
        await using OfficialScript s = Open(more: [("wait = 20, racers = 12", "wait = 3, racers = 12")]);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 20);
        OfficialScript.Driver car = new(s, a, "a"), other = new(s, b, "b", 20);
        await s.Seated((a, "a", car), (b, "b", other));
        Assert.Contains("sprints:true", await s.State(b, "look"));
        await Sprint(s, a, (1000, 0), "sprint_yours");
        string state = await s.State(b, "look");
        Assert.Contains("sprint:{", state);
        Assert.Contains("by:Ana", state);
        Assert.Contains("open:true", state);
        Assert.DoesNotContain("mine:true", state);
        Assert.Contains("mine:true", await s.State(b, "join", wait: 320));
        await s.Ask(a, "race leave", "left");
        await s.Ask(b, "race leave", "left");
        Assert.DoesNotContain("sprint:{", await s.State(b, "look"));
        Assert.Empty(s.Complaints);
    }
}
