using System.Globalization;
using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.RaceBench;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-races: on the water and in the air.</summary>
public sealed class RaceWaysTests
{
    private static double Seconds(string clock) => double.Parse(clock.Split(':')[0], CultureInfo.InvariantCulture) * 60 + double.Parse(clock.Split(':')[1], CultureInfo.InvariantCulture);

    /// <summary>A square of 350 metres in the sky, with its corners at other heights. It closes by itself: nobody stops there to write.</summary>
    private static async Task Sky(OfficialScript s, ScriptClient c, OfficialScript.Driver plane, string name)
    {
        await Go(s, c, plane, 0, 0, 200);
        await s.Ask(c, "race record " + name, "recording_away");
        await Go(s, c, plane, 350, 0, 300);
        await Go(s, c, plane, 350, 350, 300);
        await Go(s, c, plane, 0, 350, 200);
        await Go(s, c, plane, 20, 0, 210);
        Assert.Equal("closed|4", await s.Hear(c, "closed"));
        await Go(s, c, plane, 900, 900, 0);  // and it is saved after landing, far from there
        Assert.StartsWith($"saved|{name}|4|1.", await s.Ask(c, "race save", "saved"));
    }

    [Fact]
    public async Task InTheAir_TheStartIsPassedFlying_AndThePointsHaveTheirHeight()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        OfficialScript.Driver plane = new(s, a, "a"), car = new(s, b, "b");
        await s.Seated((a, "a", plane), (b, "b", car));
        await Rides(a, "air");
        await Sky(s, a, plane, "sky");
        Assert.StartsWith("track_air|sky|4|", await s.Ask(b, "race list", "track_air"));

        await Go(s, a, plane, -400, 0, 200);
        await s.Ask(a, "race start sky", "open");
        Assert.Contains("kind:air", Told(a, "track"));
        Assert.Contains("gate:true", Told(a, "track"));
        await s.Hear(b, "by_air");
        await s.Ask(b, "race join", "needs_air");
        await s.Hear(a, "go");
        Assert.DoesNotContain("-400", Told(a, "grid"));  // nobody is put anywhere, and nobody is put back
        Assert.Equal(0, Times(a, "back"));

        await DoesNotCount(a, 1);
        await a.Quiet(1500);                             // it does not cost time: theirs begins at the start
        await Drive(a, plane, 0, 0, 200, speed: 200);
        await Counts(a, 1);
        await Drive(a, plane, 350, 0, 150, speed: 200);  // below it, 150 metres
        await DoesNotCount(a, 2);
        await Drive(a, plane, 350, 0, 280, speed: 200);
        await Counts(a, 2);
        Assert.StartsWith("[[350,0,300,0],", await Back(a));
        await Drive(a, plane, 350, 350, 300, speed: 200);
        await Counts(a, 3);
        await Drive(a, plane, 0, 350, 200, speed: 200);
        await Counts(a, 4);
        await Drive(a, plane, 0, 0, 200, speed: 200);
        Pass(a, 5);
        string[] finished = (await s.Hear(a, "finished")).Split('|');
        Assert.Equal("1", finished[2]);
        Assert.InRange(Seconds(finished[3]), 6, 30);
        Assert.Empty(s.Complaints);
    }

    /// <summary>Who has not passed anything yet goes back to where they waited.</summary>
    [Fact]
    public async Task InTheAir_WhoGoesBackBeforeTheStart_IsWhereTheyWaited()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        OfficialScript.Driver plane = new(s, a, "a");
        await s.Seated((a, "a", plane));
        await Rides(a, "air");
        await Sky(s, a, plane, "sky");
        await Go(s, a, plane, -400, 30, 250);
        await s.Ask(a, "race start sky", "open");
        await s.Hear(a, "go");
        Assert.StartsWith("[[-400,30,250,", await Back(a));
        Assert.Empty(s.Complaints);
    }

    /// <summary>A track from the road is not for a plane, also when whoever joins changes before the start.</summary>
    [Fact]
    public async Task ByRoad_NobodyFlies()
    {
        await using OfficialScript s = Open(wait: "2");
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        OfficialScript.Driver car = new(s, a, "a"), other = new(s, b, "b");
        await Square(s, a, car, "one");
        await s.Seated((b, "b", other));
        await s.Ask(a, "race start one", "open");
        await s.Ask(b, "race join", "joined");
        await Rides(b, "air");
        await Rides(b, "submarine");  // that is not one of them
        await s.Hear(a, "go");
        await s.Hear(b, "needs_road");
        Assert.Equal(1, Times(b, "end"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task OnTheWater_TheBoatsHaveMoreRoom()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        OfficialScript.Driver boat = new(s, a, "a"), other = new(s, b, "b");
        await s.Seated((a, "a", boat), (b, "b", other));
        await Rides(a, "water");
        await Rides(b, "water");
        await s.Ask(a, "race record bay", "recording_away");
        foreach (double x in new[] { 15.0, 30, 45, 60, 75, 90, 125 }) await Go(s, a, boat, x, 0);
        foreach ((double x, double y) in new[] { (125.0, 125.0), (0, 125), (0, 0) }) await Go(s, a, boat, x, y);
        await s.Hear(a, "closed");
        Assert.StartsWith("saved|bay|4|0.5", await s.Ask(a, "race save", "saved"));
        await s.Ask(a, "race start bay", "open");
        await s.Hear(b, "by_water");
        await s.Ask(b, "race join", "joined");
        await Task.WhenAll(s.Hear(a, "go"), s.Hear(b, "go"));
        Assert.Equal("[[7,0,0,270],[1,2]]", Told(a, "grid"));
        Assert.Equal("[[0,7,0,270],[1,2]]", Told(b, "grid"));
        await Drive(a, boat, 125, 0);
        await Counts(a, 1);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhatTheOwnerTurnsOff_IsNotThere()
    {
        await using OfficialScript s = Open(more: [("air = { gap = 300.0, reach = 50.0 }", "air = false"), ("sprint = {", "nothing = {")]);
        string config = Path.Combine(s.Folder, "config.lua");
        File.WriteAllText(config, File.ReadAllText(config) + "\nConfig.sprint = false\nConfig.hosts = false\n");
        s.Do("/resource restart scarlett-races");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        OfficialScript.Driver plane = new(s, a, "a");
        await s.Seated((a, "a", plane));
        await Rides(a, "air");
        await s.Ask(a, "race record sky", "kind_off");
        await s.Ask(a, "race sprint", "sprint_off");
        await s.Ask(a, "race host sky", "hosts_off");
        Assert.Empty(s.Complaints);
    }

    /// <summary>The owner keeps their config.lua: one from before has nothing of this, and everything is on.</summary>
    [Fact]
    public async Task AConfigFromBefore_HasEverythingOn()
    {
        await using OfficialScript s = Open(more: [("water = { gap", "before = { gap"), ("air = { gap", "earlier = { gap"), ("sprint = {", "nothing = {"), ("hosts = {", "nobody = {")]);
        ScriptClient a = await s.EnterAsync("a", "Ana");
        OfficialScript.Driver plane = new(s, a, "a");
        await s.Seated((a, "a", plane));
        await Rides(a, "air");
        await Sky(s, a, plane, "sky");
        s.Server.Host.Access.SetRole("a", "admin");
        await s.Ask(a, "race host sky", "on_foot");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "race sprint"));
        await a.Until(() => Times(a, "where") == 1, "the server did not ask for the mark");
        Assert.Empty(s.Complaints);
    }
}
