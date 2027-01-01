using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The clock of the world: as many minutes of the game for each real one as the scale says.</summary>
public sealed class WorldClockTests
{
    [Fact]
    public void TheClockOfTheScripts_AlsoHasTheSeconds()
    {
        var world = new WorldSyncService();
        DateTimeOffset now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        world.StartClock(now);
        world.SetEnvironment("clear", 23, 59, 2, now);
        Assert.Equal((23, 59, 20), world.ClockAt(now.AddSeconds(10)));
        Assert.Equal((0, 0, 10), world.ClockAt(now.AddSeconds(35)));
        world.AdvanceClockIfDue(now.AddSeconds(35));
        Assert.Equal((0, 0, 10), world.ClockAt(now.AddSeconds(35)));
        world.SetEnvironment("clear", 5, 0, 0, now.AddSeconds(35));
        Assert.Equal((5, 0, 0), world.ClockAt(now.AddHours(3)));
    }

    private static readonly DateTimeOffset Noon = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static (WorldSyncService World, Func<int> Minutes) At(int scale)
    {
        var world = new WorldSyncService();
        world.SetEnvironment("clear", 12, 0, scale, Noon);
        world.StartClock(Noon);
        return (world, () => world.GetSnapshot() is var s ? (s.GameHour - 12) * 60 + s.GameMinute : 0);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(12, 120)]
    [InlineData(30, 300)]
    [InlineData(60, 600)]
    public void TheClock_GoesAtItsScale(int scale, int minutesInTen)
    {
        (WorldSyncService world, Func<int> minutes) = At(scale);
        for (int tick = 1; tick <= 120; tick++) world.AdvanceClockIfDue(Noon.AddSeconds(5 * tick));
        Assert.Equal(minutesInTen, minutes());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(12)]
    [InlineData(30)]
    [InlineData(60)]
    public void TicksThatComeLate_LoseNothing(int scale)
    {
        (WorldSyncService world, Func<int> minutes) = At(scale);
        var when = new Random(11);
        DateTimeOffset now = Noon;
        while (now < Noon.AddMinutes(9)) world.AdvanceClockIfDue(now += TimeSpan.FromMilliseconds(when.Next(200, 13_000)));
        world.AdvanceClockIfDue(Noon.AddMinutes(10));
        Assert.Equal(10 * scale, minutes());
    }

    [Fact]
    public void ChangingTheWeather_KeepsThePartOfTheMinuteThatHasGone()
    {
        (WorldSyncService world, Func<int> minutes) = At(1);
        for (int tick = 1; tick <= 12; tick++)
        {
            DateTimeOffset now = Noon.AddSeconds(5 * tick);
            WorldStateSnapshot running = world.GetSnapshot();
            world.SetEnvironment("rain", running.GameHour, running.GameMinute, 1, now.AddSeconds(-1));
            world.AdvanceClockIfDue(now);
        }
        Assert.Equal(1, minutes());

        // Another hour starts its minute from the beginning.
        world.AdvanceClockIfDue(Noon.AddSeconds(110));
        world.SetEnvironment("rain", 12, 30, 1, Noon.AddSeconds(110));
        world.AdvanceClockIfDue(Noon.AddSeconds(165));
        Assert.Equal(30, minutes());
        world.AdvanceClockIfDue(Noon.AddSeconds(170));
        Assert.Equal(31, minutes());
    }

    [Fact]
    public void AClockThatIsStopped_OrThatGoesBack_DoesNotMove()
    {
        (WorldSyncService world, Func<int> minutes) = At(0);
        world.AdvanceClockIfDue(Noon.AddHours(1));
        Assert.Equal(0, minutes());
        world.SetEnvironment("clear", 12, 0, 60, Noon.AddHours(1));
        world.AdvanceClockIfDue(Noon.AddMinutes(30));  // the clock of the PC was put right
        Assert.Equal(0, minutes());
        world.AdvanceClockIfDue(Noon.AddMinutes(30).AddSeconds(5));
        Assert.Equal(5, minutes());
    }

    [Fact]
    public void TheTimeBeforeTheServerStarts_DoesNotCount()
    {
        (WorldSyncService world, Func<int> minutes) = At(60);
        world.StartClock(Noon.AddHours(3));
        world.AdvanceClockIfDue(Noon.AddHours(3).AddSeconds(5));
        Assert.Equal(5, minutes());
    }

    [Fact]
    public void AfterMidnight_ItIsANewDay()
    {
        var world = new WorldSyncService();
        world.SetEnvironment("clear", 23, 59, 60, Noon);
        world.StartClock(Noon);
        world.AdvanceClockIfDue(Noon.AddSeconds(5));
        WorldStateSnapshot now = world.GetSnapshot();
        Assert.Equal((0, 4), (now.GameHour, now.GameMinute));
    }
}
