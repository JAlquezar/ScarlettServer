using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.RaceBench;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-races: the points are of who gets there on their own, in the vehicle with which they started.</summary>
public sealed class RaceRulesTests
{
    [Fact]
    public async Task APoint_IsNotOfWhoAppearsThere()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        var car = new OfficialScript.Driver(s, a, "a");
        await Square(s, a, car, "one");
        await s.Ask(a, "race start one", "open");
        await s.Hear(a, "go");

        await Go(s, a, car, 100, 0);
        Pass(a, 1);
        await s.Hear(a, "jumped");
        await a.Quiet(1500);
        await DoesNotCount(a, 1);          // and waiting there does not help
        Assert.StartsWith("[[0,0,0,", await Back(a));
        await DoesNotCount(a, 1);          // nor saying that they go back, without going
        await Go(s, a, car, 0, 0);
        await Drive(a, car, 100, 0);
        await Counts(a, 1);
        await Drive(a, car, 100, 100);
        await Counts(a, 2);
        Assert.Single(a.Got.Where(m => m.Name == "scarlett-races:tell" && OfficialScript.Words(m.Data) == "jumped"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task APoint_IsNotOfWhoGoesOnFoot_OrInAnotherVehicle()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        var car = new OfficialScript.Driver(s, a, "a");
        await Square(s, a, car, "one");
        await s.Ask(a, "race start one", "open");
        await s.Hear(a, "go");
        uint mine = car.Car;
        car.Car = 0;
        await Drive(a, car, 100, 0);
        await a.Quiet(800);
        await DoesNotCount(a, 1);
        await s.Hear(a, "own_car");
        car.Car = mine;
        await s.Seated((a, "a", car));
        await Counts(a, 1);
        Assert.Empty(s.Complaints);
    }

    /// <summary>Whoever does not wait for the "go" in their place goes back to it.</summary>
    [Fact]
    public async Task WhoeverLeavesBefore_StartsFromTheirPlace()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        var car = new OfficialScript.Driver(s, a, "a");
        await Square(s, a, car, "one");
        await s.Ask(a, "race start one", "open");
        await a.Until(() => Times(a, "count") == 1, "the count did not begin", 6000);
        await Drive(a, car, 90, 0);
        await s.Hear(a, "go");
        await a.Until(() => Times(a, "back") == 1, "they were not put back");
        Assert.StartsWith("[[0,0,0,", Told(a, "back"));
        await DoesNotCount(a, 1);
        await Go(s, a, car, 0, 0);
        await Drive(a, car, 100, 0);
        await Counts(a, 1);
        Assert.Empty(s.Complaints);
    }
}
