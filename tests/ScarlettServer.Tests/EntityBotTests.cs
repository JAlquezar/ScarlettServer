using Xunit;
using Xunit.Abstractions;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>Bots that let one person test registered vehicles alone.</summary>
public sealed partial class EntityBotTests(ITestOutputHelper output)
{
    /// <summary>A person with a game: reads, moves and answers over real UDP.</summary>
    private sealed class Person(string id, Snet2UdpClient link)
    {
        private uint _seq;
        public EntityClient Entities { get; } = new(id) { CreateDelayMs = 30 };
        public List<Snet2Tlv> Seen { get; } = [];
        public double X, Y, Yaw, Speed;
        public int Seat = -1;
        public int Health = 200;
        public uint Car;

        public async Task Run(Func<bool> until, int timeoutMs, Action<double>? eachStep = null)
        {
            long last = Environment.TickCount64, end = last + timeoutMs;
            while (!until())
            {
                Assert.True(Environment.TickCount64 < end, "Condition not met in time");
                await Task.Delay(25);
                long now = Environment.TickCount64;
                double dt = (now - last) / 1000.0;
                last = now;
                while (link.Inbox.TryRead(out Snet2Tlv tlv)) { Seen.Add(tlv); Entities.OnMessage(tlv, now); }
                X += -Math.Sin(Yaw) * Speed * dt;
                Y += Math.Cos(Yaw) * Speed * dt;
                eachStep?.Invoke(dt);
                double vx = -Math.Sin(Yaw) * Speed, vy = Math.Cos(Yaw) * Speed;
                if (Car != 0 && Entities.Owns(Car)) Entities.SetPose(Car, X, Y, 0, Yaw, vx, vy);
                await link.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode(
                    id, ++_seq, X, Y, 0, Yaw, vx, vy, 0, 1, 0, 0, 0, Seat, Car, Seat >= 0 ? 0xE35F4C932B2E9C3FUL : 0UL, 1, 0, Health, 0, 0, 0f, 0f, 0, 0))));
                await link.SendAsync(Entities.Step(now));
            }
        }

        public Task Say(string text) => link.SendTextAsync(text);

        public Task For(int ms, Action<double>? eachStep = null)
        {
            long end = Environment.TickCount64 + ms;
            return Run(() => Environment.TickCount64 >= end, ms + 3000, eachStep);
        }

        public async Task GetACar()
        {
            await Run(() => Entities.Mode != EntityAuthorityMode.Off, 3000);
            Entities.RequestSpawn(0xE35F4C932B2E9C3F, X, Y, 0, Yaw);
            await Run(() => Entities.Copies.Values.Any(Entities.IsMine), 3000);
            Car = Entities.Copies.Values.First(Entities.IsMine).NetId;
            Seat = 0;
        }
    }

    private static async Task<(UdpTestServer Srv, Person Me)> Enter(string mode)
    {
        var srv = new UdpTestServer(c => c.EntityAuthority = mode);
        return (srv, new Person("me", await srv.EnterAsync("me", "Me")));
    }

    private static EntityClient.Copy? CarOf(Person me, string bot) =>
        me.Entities.Copies.Values.FirstOrDefault(c => c.Owner == bot && c.Ready);

    [Fact]
    public async Task Convoy_FollowsMyOwnRoadWithARegisteredCar()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            Assert.True(ConsoleCommandProcessor.TryExecute("/bot convoy", srv.Host, srv.Config));
            Assert.True(ConsoleCommandProcessor.TryExecute("/bot convoy", srv.Host, srv.Config));
            await me.GetACar();
            me.Speed = 15;
            var road = new List<(double X, double Y)>();
            void Drive(double dt) { me.Yaw += 0.25 * dt; road.Add((me.X, me.Y)); }
            await me.Run(() => CarOf(me, "scarlett-bot-1") is not null && CarOf(me, "scarlett-bot-2") is not null, 12_000, Drive);
            await me.For(4000, Drive);
            Assert.Equal(0xE35F4C932B2E9C3F, CarOf(me, "scarlett-bot-1")!.ModelHash); // the same car as mine: it surely exists
            for (int i = 0; i < 12; i++)
            {
                await me.For(150, Drive);
                EntityClient.Copy a = CarOf(me, "scarlett-bot-1")!, b = CarOf(me, "scarlett-bot-2")!;
                double Behind(EntityClient.Copy c) => Math.Sqrt((c.X - me.X) * (c.X - me.X) + (c.Y - me.Y) * (c.Y - me.Y));
                double OffRoad(EntityClient.Copy c) => road.Min(p => Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y)));
                Assert.InRange(Behind(a), 8, 45);
                Assert.True(Behind(b) > Behind(a) + 4, $"{Behind(a):0.0} {Behind(b):0.0}");
                Assert.True(OffRoad(a) < 1 && OffRoad(b) < 1, $"{OffRoad(a):0.0} {OffRoad(b):0.0}");
                Assert.InRange(Math.Sqrt(a.VelX * a.VelX + a.VelY * a.VelY), 9, 22);
            }
            me.Speed = 0;
            await me.For(4000);
            EntityClient.Copy stopped = CarOf(me, "scarlett-bot-1")!;
            Assert.False(stopped.Moving);
            Assert.InRange(Math.Sqrt((stopped.X - me.X) * (stopped.X - me.X) + (stopped.Y - me.Y) * (stopped.Y - me.Y)), 7, 14);

            ConsoleCommandProcessor.TryExecute("/bot clear", srv.Host, srv.Config);
            await me.Run(() => me.Entities.Copies.Count == 1, 8000);
        }
    }

    [Fact]
    public async Task Convoy_WithTheRegistryOff_UsesThePreviousSystem()
    {
        (UdpTestServer srv, Person me) = await Enter("off");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot convoy", srv.Host, srv.Config);
            me.Seat = 0;
            me.Car = 0x12340001;
            me.Speed = 15;
            await me.Run(() => me.Seen.Any(t => Text(t).StartsWith("SYNC:scarlett-bot-1|") && Text(t).Contains("|0|0xB0700001|")), 8000);
            Assert.Equal(0, srv.Relay.Entities.Count);
        }
    }

    [Fact]
    public async Task Handoff_ParksACarThatICanTake()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot handoff", srv.Host, srv.Config);
            me.Speed = 5;
            await me.For(4000);
            me.Speed = 0;
            await me.Run(() => CarOf(me, "scarlett-bot-1") is not null, 6000);
            uint car = CarOf(me, "scarlett-bot-1")!.NetId;
            await me.Run(() => srv.Relay.Entities.TryGet(car, out EntityView v) && v.Players.Count == 0 && srv.Host.Bot.GetActiveBots()[0].ActiveSeat == -1, 6000);
            (me.X, me.Y, me.Car, me.Seat) = (me.Entities.Copies[car].X + 1, me.Entities.Copies[car].Y, car, 0);
            await me.Run(() => me.Entities.Owns(car), 3000);
            ConsoleCommandProcessor.TryExecute("/bot clear", srv.Host, srv.Config);
            await me.For(1500);
            Assert.True(me.Entities.Owns(car));
        }
    }

    /// <summary>So that somebody alone can try it: the bot gets out, walks, and brings another car later.</summary>
    [Fact]
    public async Task ABotLetsItsCarBeTaken()
    {
        (UdpTestServer srv, Person me) = await Enter("all");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot drive", srv.Host, srv.Config);
            EntityView v = null!;
            await me.Run(() => CarOf(me, "scarlett-bot-1") is { Ready: true } c && srv.Relay.Entities.TryGet(c.NetId, out v) && v.Players.ContainsKey(0), 10_000);
            uint car = v.NetId;
            (me.X, me.Y) = (v.X + 2, v.Y);
            await me.For(2500);
            me.Entities.Claim(car, Snet2OwnerClaimReason.Steal);
            await me.Run(() => me.Entities.Owns(car), 3000);
            (me.Car, me.Seat) = (car, 0);
            await me.Run(() => srv.Relay.Entities.TryGet(car, out v) && v.Players.TryGetValue(0, out string? who) && who != "scarlett-bot-1", 3000);
            await me.For(1500);
            Assert.Equal(-1, srv.Host.Bot.GetActiveBots()[0].ActiveSeat);
            Assert.True(me.Entities.Owns(car));
        }
    }

    [Fact]
    public async Task Mirror_ShowsMeACopyOfMyTraffic()
    {
        (UdpTestServer srv, Person me) = await Enter("all");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot mirror", srv.Host, srv.Config);
            await me.Run(() => me.Entities.ShareAmbient && me.Entities.OwnCells.Count > 0, 6000);
            me.Entities.RequestSpawn(0xC5DFEB180225A12A, 10, 10, 0, 0, Snet2EntityOrigin.Ambient);
            me.Entities.RequestSpawn(0x911, 12, 14, 0, 0, Snet2EntityOrigin.Ambient, Snet2EntityKind.Ped);
            await me.Run(() => me.Entities.Copies.Values.Count(c => c.Owner == "scarlett-bot-1" && c.Ready) == 2, 8000);
            uint source = me.Entities.Copies.Values.First(c => me.Entities.IsMine(c) && c.Kind == Snet2EntityKind.Vehicle).NetId;
            await me.For(3000, _ => me.Entities.SetPose(source, me.Entities.Copies[source].X, me.Entities.Copies[source].Y + 0.2, 0, 0, 0, 8));
            EntityClient.Copy original = me.Entities.Copies[source];
            EntityClient.Copy twin = me.Entities.Copies.Values.Single(c => c.Owner == "scarlett-bot-1" && c.Kind == Snet2EntityKind.Vehicle);
            output.WriteLine(FormattableString.Invariant($"original {original.X:0.0},{original.Y:0.0} copy {twin.X:0.0},{twin.Y:0.0}"));
            Assert.Equal(0xC5DFEB180225A12A, twin.ModelHash);
            Assert.InRange(twin.X - original.X, 4, 5);
            Assert.InRange(original.Y - twin.Y, -0.5, 5);
            uint left = twin.NetId;
            me.Entities.Report(source, Snet2EntityStateKind.Gone);
            await me.Run(() => !me.Entities.Copies.ContainsKey(left), 5000);
            await me.For(1000);
            Assert.False(srv.Relay.Entities.TryGet(left, out _)); // before, it became mine and stayed there for good
        }
    }

    [Theory]
    [InlineData("/bot handoff")]
    [InlineData("/bot mirror")]
    public async Task RegistryBots_SayThatTheRegistryIsOff(string command)
    {
        (UdpTestServer srv, _) = await Enter("off");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute(command, srv.Host, srv.Config);
            Assert.Equal(0, srv.Host.Bot.ActiveCount);
        }
    }

    private static bool HasText(Person me, string text) =>
        me.Seen.Any(t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel && System.Text.Encoding.UTF8.GetString(t.Payload) == text);

    /// <summary>Bots move with text messages. The health is the field number 20. It is -1 until something arrives.</summary>
    private static int HealthOf(Person me, string bot) => me.Seen.Where(t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel)
        .Select(t => System.Text.Encoding.UTF8.GetString(t.Payload).Split('|'))
        .Where(p => p[0] == "SYNC:" + bot && p.Length > 20).Select(p => int.Parse(p[20])).LastOrDefault(-1);

    [Fact]
    public async Task Medic_RevivesMeWhileMyGameStillAnswers_WithTheRegistryOff()
    {
        (UdpTestServer srv, Person me) = await Enter("off");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot medic", srv.Host, srv.Config);
            await me.Run(() => HealthOf(me, "scarlett-bot-1") > 0, 5000);
            Assert.False(HasText(me, "REVIVE:scarlett-bot-1|me"));
            me.Health = 0;
            long died = Environment.TickCount64;
            await me.Run(() => HasText(me, "REVIVE:scarlett-bot-1|me"), 5000);
            Assert.InRange(Environment.TickCount64 - died, BotRescue.AskAfterMs - 100, (long)ScarlettUdpRelay.ReviveWindow.TotalMilliseconds);
        }
    }

    [Fact]
    public async Task Patient_CollapsesAndGetsUpWhenIReviveIt()
    {
        (UdpTestServer srv, Person me) = await Enter("off");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot patient", srv.Host, srv.Config);
            await me.Run(() => HealthOf(me, "scarlett-bot-1") > 0, 5000);
            await me.Run(() => HealthOf(me, "scarlett-bot-1") == 0, BotRescue.FirstCollapseMs + 3000);
            await me.Say("REVIVE:me|scarlett-bot-1");
            await me.Run(() => HealthOf(me, "scarlett-bot-1") > 0, 2000); // on its own it would take 8 s
        }
    }

    [Fact]
    public async Task NetCut_SilencesThePersonButNotTheBots_AndTheCarIsStillMineAfterwards()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            await me.GetACar();
            me.Speed = 15;
            await me.For(8000); // bots only drive where somebody has driven
            me.Speed = 0;
            ConsoleCommandProcessor.TryExecute("/bot drive", srv.Host, srv.Config);
            await me.Run(() => CarOf(me, "scarlett-bot-1") is { Moving: true }, 8000);
            uint car = me.Car, botCar = CarOf(me, "scarlett-bot-1")!.NetId;

            ConsoleCommandProcessor.TryExecute("/netcut 6", srv.Host, srv.Config);
            await me.For(500); // what was already on its way
            int seen = me.Seen.Count;
            Assert.True(srv.Relay.Entities.TryGet(botCar, out EntityView before));
            await me.For(5000);
            Assert.Equal(seen, me.Seen.Count);
            Assert.True(srv.Relay.Entities.TryGet(botCar, out EntityView after));
            Assert.True(after.Sequence > before.Sequence + 40, "the bot stopped too");

            await me.Run(() => me.Seen.Count > seen + 20, 4000);
            await me.For(1500);
            Assert.True(srv.Relay.Entities.TryGet(car, out EntityView mine));
            Assert.Equal("me", mine.Owner);
            Assert.True(me.Entities.Owns(car));
        }
    }

    [Fact]
    public async Task HittingABotCar_ReachesTheBot()
    {
        (UdpTestServer srv, Person me) = await Enter("vehicles");
        await using (srv)
        {
            ConsoleCommandProcessor.TryExecute("/bot drive", srv.Host, srv.Config);
            await me.Run(() => CarOf(me, "scarlett-bot-1") is not null, 8000);
            uint car = CarOf(me, "scarlett-bot-1")!.NetId;
            Assert.Equal(1000, me.Entities.Copies[car].Health);
            me.Entities.SendDamage(car, Snet2EntityDamageKind.Engine, 120, 7);
            await me.Run(() => me.Entities.Copies[car].Health == 880, 3000);
        }
    }
}
