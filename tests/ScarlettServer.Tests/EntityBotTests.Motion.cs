using System.Globalization;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>What the first solo session (S1) showed: bots that flew next to the player's car, and cars that jumped.</summary>
public sealed partial class EntityBotTests
{
    private readonly record struct Step(double Seconds, double X, double Y, double Vx, double Vy, int Seat, uint Car)
    {
        public double Meters(Step o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
        public double Speed => Math.Sqrt(Vx * Vx + Vy * Vy);
    }

    private static List<Step> StepsOf(Person me, string bot)
    {
        double N(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        return me.Seen.Where(t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel)
            .Select(t => System.Text.Encoding.UTF8.GetString(t.Payload).Split('|')).Where(p => p[0] == "SYNC:" + bot && p.Length > 20)
            .Select(p => new Step(N(p[9]) / 1000, N(p[1]), N(p[2]), N(p[10]), N(p[11]), int.Parse(p[17]), Convert.ToUInt32(p[18].Replace("0x", ""), 16)))
            .ToList();
    }

    /// <summary>Every step has to be the one that the declared speed announces.</summary>
    private void NobodyFlies(List<Step> steps, int jumpsAllowed = 0)
    {
        int jumps = 0;
        for (int i = 1; i < steps.Count; i++)
        {
            double dt = steps[i].Seconds - steps[i - 1].Seconds, moved = steps[i].Meters(steps[i - 1]);
            double most = Math.Max(steps[i].Speed, steps[i - 1].Speed) * dt + 0.25;
            if (moved <= most) continue;
            jumps++;
            output.WriteLine(FormattableString.Invariant($"{steps[i].Seconds:0.00} s: {moved:0.0} m in {dt * 1000:0} ms, declared {steps[i].Speed:0.0} m/s, seat {steps[i - 1].Seat}->{steps[i].Seat}"));
        }
        Assert.True(jumps <= jumpsAllowed, $"{jumps} jumps in {steps.Count} steps");
    }

    /// <summary>I drive some meters, park and get out.</summary>
    private static async Task<uint> DriveAndGetOut(Person me, double meters)
    {
        await me.GetACar();
        me.Speed = 15;
        await me.For((int)(meters / 15 * 1000), dt => me.Yaw += 0.1 * dt);
        me.Speed = 0;
        await me.For(400);
        uint mine = me.Car;
        (me.Car, me.Seat) = (0, -1);
        me.X += Math.Cos(me.Yaw) * -2;
        me.Y += Math.Sin(me.Yaw) * -2;
        return mine;
    }

    [Theory]
    [InlineData("foot", 0)]
    [InlineData("medic", 0)]
    [InlineData("passenger", 1)] // one: when it sits down
    public async Task BotsOnFoot_WalkAndDoNotChaseMyCar(string kind, int jumps)
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot " + kind, srv.Host, srv.Config);
            await me.Run(() => StepsOf(me, "scarlett-bot-1").Count > 5, 5000);
            me.Speed = 4;
            await me.For(3000, dt => me.Yaw += 0.5 * dt);
            me.Speed = 0;
            await me.For(1000);
            Step near = StepsOf(me, "scarlett-bot-1")[^1];
            Assert.InRange(Math.Sqrt((near.X - me.X) * (near.X - me.X) + (near.Y - me.Y) * (near.Y - me.Y)), 1, 8);
            NobodyFlies(StepsOf(me, "scarlett-bot-1"));

            int before = StepsOf(me, "scarlett-bot-1").Count;
            await me.GetACar();
            me.Speed = 27;
            await me.For(2500);
            List<Step> driving = StepsOf(me, "scarlett-bot-1").Skip(before).ToList();
            if (kind == "passenger") Assert.Contains(driving, s => s.Seat == 1 && s.Car == me.Car);
            else
            {
                NobodyFlies(driving);
                Assert.All(driving, s => Assert.True(s.Speed < 7, "it runs after the car"));
            }
            before = StepsOf(me, "scarlett-bot-1").Count;
            (me.Speed, me.Car, me.Seat) = (0, 0, -1);
            await me.For(1500);
            NobodyFlies(StepsOf(me, "scarlett-bot-1").Skip(before).ToList(), jumpsAllowed: 1); // it appears next to me once
            Step end = StepsOf(me, "scarlett-bot-1")[^1];
            Assert.True(Math.Sqrt((end.X - me.X) * (end.X - me.X) + (end.Y - me.Y) * (end.Y - me.Y)) < 12);
            Assert.InRange(jumps, 0, 1);
        }
    }

    [Theory]
    [InlineData("vehicles")]
    [InlineData("off")]
    public async Task Pickup_WaitsOnMyRoadAndNeverJumpsWhenIGetOut(string mode)
    {
        (UdpTestServer srv, Person me) = await Enter(mode);
        await using (srv)
        {
            const string bot = "scarlett-bot-1";
            if (mode == "off")
            {
                (me.Seat, me.Car, me.Speed) = (0, 0x12340001, 15);
                await me.For(8000, dt => me.Yaw += 0.1 * dt);
                (me.Seat, me.Car, me.Speed) = (-1, 0, 0);
            }
            else await DriveAndGetOut(me, 120);
            ConsoleCommandProcessor.TryExecute("/bot pickup", srv.Host, srv.Config);
            await me.Run(() => StepsOf(me, bot).Any(s => s.Seat == 0), 8000);
            Step parked = StepsOf(me, bot)[^1];
            // One car from the first moment. A car of the other system would be seen as a duplicate.
            Assert.Equal(mode == "off", parked.Car >> 28 == 0xB);
            Assert.InRange(Math.Sqrt((parked.X - me.X) * (parked.X - me.X) + (parked.Y - me.Y) * (parked.Y - me.Y)), 4, 16);
            int from = StepsOf(me, bot).Count;

            void Ride(double _) { Step c = StepsOf(me, bot)[^1]; (me.X, me.Y) = (c.X, c.Y); }
            (me.Car, me.Seat) = (parked.Car, 1);
            await me.For(4000, Ride);
            Assert.True(StepsOf(me, bot)[^1].Meters(parked) > 15, "it does not drive");
            Assert.True(StepsOf(me, bot).Skip(from).Max(s => s.Speed) > 7);

            (me.Car, me.Seat) = (0, -1); // thrown out, or on my own
            await me.For(3000);
            Step waits = StepsOf(me, bot)[^1];
            Assert.Equal((0, parked.Car), (waits.Seat, waits.Car));
            Assert.Equal(0, waits.Speed);
            Assert.True(Math.Sqrt((waits.X - me.X) * (waits.X - me.X) + (waits.Y - me.Y) * (waits.Y - me.Y)) < 20, "it left");
            (me.Car, me.Seat) = (parked.Car, 1);
            await me.For(2500, Ride);
            Assert.True(StepsOf(me, bot)[^1].Meters(waits) > 5, "it does not go on");
            NobodyFlies(StepsOf(me, bot).Skip(from).ToList());
        }
    }

    [Fact]
    public async Task Drive_StaysOnTheRoadThatIKnow_AndUsesARealModel()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            await DriveAndGetOut(me, 120);
            ConsoleCommandProcessor.TryExecute("/bot drive", srv.Host, srv.Config);
            await me.Run(() => CarOf(me, "scarlett-bot-1") is not null, 8000);
            uint car = CarOf(me, "scarlett-bot-1")!.NetId;
            Assert.Contains(me.Entities.Copies[car].ModelHash, RageHashHelper.KnownVehicleModels);
            Assert.NotEqual(0xE35F4C932B2E9C3FUL, me.Entities.Copies[car].ModelHash); // not mine: two equal cars look like a duplicate
            int from = StepsOf(me, "scarlett-bot-1").Count;
            BotTrail road = srv.Host.Bot.Roads.Of("me")!;
            await me.For(8000);
            List<Step> steps = StepsOf(me, "scarlett-bot-1").Skip(from).ToList();
            NobodyFlies(steps);
            Assert.True(steps.Max(s => s.Speed) > 5);
            Assert.All(steps, s => Assert.True(road.Nearest(s.X, s.Y).Meters < 1, "off the road"));
            Assert.Equal(car, CarOf(me, "scarlett-bot-1")!.NetId); // always the same car
        }
    }

    [Fact]
    public async Task WithoutAKnownRoad_TheCarWaitsParked()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot drive", srv.Host, srv.Config);
            await me.Run(() => CarOf(me, "scarlett-bot-1") is not null, 8000);
            await me.For(2000);
            Assert.False(CarOf(me, "scarlett-bot-1")!.Moving);
            Assert.Contains("knows no road here", srv.Host.Logs.GetFilteredText("ALL"));
            await DriveAndGetOut(me, 80);
            await me.Run(() => CarOf(me, "scarlett-bot-1") is { Moving: true }, 10_000); // now it does
        }
    }

    [Fact]
    public async Task Mirror_DoesNotRepeatMyCar_AndDrivesBehindInItsOwn()
    {
        (UdpTestServer srv, Person me) = await Enter("traffic");
        await using (srv)
        {
            const string bot = "scarlett-bot-1";
            ConsoleCommandProcessor.TryExecute("/bot mirror", srv.Host, srv.Config);
            await me.Run(() => StepsOf(me, bot).Count > 5, 5000);
            await me.GetACar();
            me.Speed = 15;
            await me.Run(() => StepsOf(me, bot).Any(s => s.Seat == 0), 12_000);
            int from = StepsOf(me, bot).Count;
            await me.For(3000, dt => me.Yaw += 0.2 * dt);
            List<Step> steps = StepsOf(me, bot).Skip(from).ToList();
            Assert.All(steps, s => Assert.Equal(0, s.Seat));
            NobodyFlies(steps);
            EntityClient.Copy[] his = me.Entities.Copies.Values.Where(c => c.Owner == bot).ToArray();
            Assert.Single(his); // the one it drives. Mine is not repeated
            Assert.Equal(steps[^1].Car, his[0].NetId);
            Assert.NotEqual(0xE35F4C932B2E9C3FUL, his[0].ModelHash);
        }
    }
}
