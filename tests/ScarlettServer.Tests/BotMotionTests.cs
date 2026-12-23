using Xunit;
using ScarlettServer.Services;

namespace ScarlettServer.Tests;

/// <summary>Bots must move like people and cars do: from where they are, and at the speed that they declare.</summary>
public sealed class BotMotionTests
{
    private const double Dt = 0.05;

    private static TrailPoint P(double x, double y, double yaw = 0, double z = 0) => new(x, y, z, yaw, 0, 0);
    private static double Gap(TrailPoint a, TrailPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>A drive: straight, a bend of 90 degrees to the left with a radius of 12 m, and straight again.</summary>
    private static List<TrailPoint> Bend(double straight = 60)
    {
        var points = new List<TrailPoint>();
        for (double y = 0; y < straight; y += 0.5) points.Add(P(0, y));
        for (double a = 0; a < Math.PI / 2; a += 0.04) points.Add(P(-12 + 12 * Math.Cos(a), straight + 12 * Math.Sin(a), a));
        for (double x = -12; x > -12 - straight; x -= 0.5) points.Add(P(x, straight + 12, Math.PI / 2));
        return points;
    }

    private static EntitySyncState Drives(TrailPoint p, uint car = 7, int seat = 0, string id = "me") =>
        new(id, p.X, p.Y, p.Z, p.Yaw, "", 0, DateTimeOffset.UtcNow, seat, car);

    [Fact]
    public void Walker_KeepsItsOwnPlaceAndDeclaresItsRealSpeed()
    {
        var bot = new BotWalker();
        bot.Step(P(0, 0), BotWalker.RunSpeed, Dt);
        TrailPoint before = bot.At;
        double fastest = 0;
        for (int i = 0; i < 200; i++)
        {
            bot.Step(P(0, 20, 1.2), BotWalker.RunSpeed, Dt);
            double moved = Gap(before, bot.At), declared = Math.Sqrt(bot.Vx * bot.Vx + bot.Vy * bot.Vy);
            Assert.True(Math.Abs(moved / Dt - declared) < 0.01, $"step {i}: moved {moved / Dt:0.00} m/s, declared {declared:0.00}");
            fastest = Math.Max(fastest, declared);
            before = bot.At;
        }
        Assert.InRange(fastest, 5, BotWalker.RunSpeed + 0.01);
        Assert.True(Gap(bot.At, P(0, 20)) < 0.6);
        Assert.Equal(0, bot.Speed);
        Assert.InRange(bot.At.Yaw, 1.1, 1.3); // it ends up looking where it was told

        bot.Step(P(0, 20.8), BotWalker.RunSpeed, Dt);
        Assert.Equal(0, bot.Vy); // small steps of the player do not make it dance
        bot.Step(P(500, 0), BotWalker.RunSpeed, Dt);
        Assert.Equal((500, 0, 0), (bot.At.X, bot.At.Y, bot.Vx)); // too far to run: it appears there, once
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void RoadDriver_GoesAndComesWithoutJumpingOrTurningOnTheSpot(int facing)
    {
        var road = new BotTrail(12);
        List<TrailPoint> drive = Bend();
        foreach (TrailPoint p in drive) road.Add(p);
        var car = new RoadDriver();
        car.Begin(road, facing > 0 ? 5 : road.Length - 15, facing);
        TrailPoint before = car.Pose();
        double top = 0, reverse = 0, inBend = 0;
        for (long ms = 0; ms < 90_000; ms += 50)
        {
            car.Step(2, road.Length - 10, 11, hold: false, ms, Dt);
            TrailPoint now = car.Pose();
            (double vx, double vy) = car.Velocity();
            Assert.True(Gap(before, now) <= 11.2 * Dt, $"{ms} ms: it jumped {Gap(before, now):0.00} m");
            Assert.True(Math.Abs(Math.IEEERemainder(now.Yaw - before.Yaw, Math.PI * 2)) < 0.12, $"{ms} ms: it turned on the spot");
            Assert.True(drive.Min(p => Gap(p, now)) < 0.5, "off the road");
            double forward = vx * -Math.Sin(now.Yaw) + vy * Math.Cos(now.Yaw);
            top = Math.Max(top, forward);
            reverse = Math.Min(reverse, forward);
            if (now.X < -2 && now.Y < 70) inBend = Math.Max(inBend, Math.Abs(forward));
            before = now;
        }
        Assert.InRange(top, 9, 11.01);
        Assert.InRange(reverse, -5.01, -4); // the way back, in reverse gear
        Assert.InRange(inBend, 2, 8.5);
    }

    [Fact]
    public void RoadDriver_BrakesAndGoesOnFromTheSamePlace()
    {
        var road = new BotTrail(12);
        foreach (TrailPoint p in Bend(120)) road.Add(p);
        var car = new RoadDriver();
        car.Begin(road, 10, 1);
        for (long ms = 0; ms < 5000; ms += 50) car.Step(2, road.Length - 10, 11, false, ms, Dt);
        double moving = car.Arc;
        for (long ms = 5000; ms < 9000; ms += 50) car.Step(2, road.Length - 10, 11, true, ms, Dt);
        Assert.Equal(0, car.Speed);
        Assert.InRange(car.Arc - moving, 2, 12);
        double stopped = car.Arc;
        car.Step(2, road.Length - 10, 11, false, 9000, Dt);
        Assert.InRange(car.Arc - stopped, 0, 0.1);
    }

    [Fact]
    public void Roads_AreOnlyWhatWasDrivenForwards()
    {
        var roads = new PlayerRoads();
        Assert.Null(roads.Of("me"));
        foreach (TrailPoint p in Bend()) roads.Note(Drives(p, seat: 1));
        Assert.Null(roads.Of("me")); // a passenger does not know whose road it is
        for (double y = 0; y < 60; y += 0.6) roads.Note(Drives(P(0, y)));
        for (double y = 60; y > 40; y -= 0.6) roads.Note(Drives(P(0, y)));       // reverse gear
        for (double y = 40; y < 80; y += 0.6) roads.Note(Drives(P(0.5, y)));     // and forwards again
        BotTrail road = roads.Of("me")!;
        Assert.InRange(road.Length - road.Start, 78, 82);                         // it does not fold over itself
        for (double arc = road.Start + 2; arc < road.Length - 2; arc++) Assert.True(road.Direction(arc, 1.5).Y > 0.8);

        roads.Note(Drives(P(300, 0)));                                            // another place: a new road begins
        Assert.Same(road, roads.Of("me"));                                        // and this one serves until the new one is long enough
        for (double x = 300; x < 345; x += 0.6) roads.Note(Drives(P(x, 0, -Math.PI / 2)));
        BotTrail second = roads.Of("me")!;
        Assert.NotSame(road, second);
        for (double x = 345; x > 290; x -= 0.6) roads.Note(Drives(P(x, 3, Math.PI / 2))); // a U-turn, or another car facing back
        Assert.NotSame(second, roads.Of("me"));
        roads.Note(Drives(P(0, 0), id: "scarlett-bot-1"));
        Assert.Null(roads.Of("scarlett-bot-1"));
    }

    [Fact]
    public void Roads_KnowTheSlope()
    {
        var road = new BotTrail(12);
        for (double y = 0; y < 50; y += 0.5) road.Add(P(0, y, 0, y * 0.1));
        var car = new RoadDriver();
        car.Begin(road, 20, 1);
        Assert.InRange(car.Pose().Pitch, 5, 6.5);
        car.Begin(road, 20, -1);
        Assert.InRange(car.Pose().Pitch, -6.5, -5);
    }
}
