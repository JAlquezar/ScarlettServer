using System.IO;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The record mode: what it writes down, what it must not, and that it never touches anybody.</summary>
public sealed class AntiCheatRecorderTests
{
    /// <summary>One player whose movements reach the recorder through a network that delays, groups and loses them.</summary>
    private sealed class Walk(AntiCheatRecorder recorder, string id = "p", int seed = 1)
    {
        private readonly Random _rng = new(seed);
        private long _arrival;
        public List<AntiCheatRecord> Records { get; } = [];
        public double X, Y, Z = 10;
        public int Health = 200, Bucket;
        public bool InVehicle;
        public long NowMs = 1_000_000;
        public double Loss = 0.05;
        public int JitterMs = 120, HoleEveryMs = 7000, HoleMs = 900;

        public void Go(double speed, int ms, double climb = 0, double claimed = -1)
        {
            for (long end = NowMs + ms; NowMs < end; NowMs += 25)
            {
                X += speed * 0.025;
                Z += climb * 0.025;
                if (_rng.NextDouble() < Loss) continue;
                // Now and then nothing arrives for a while and then everything does at once.
                long hole = NowMs % HoleEveryMs < HoleMs ? NowMs - NowMs % HoleEveryMs + HoleMs : 0;
                _arrival = Math.Max(_arrival, Math.Max(hole, NowMs + _rng.Next(JitterMs)));
                Records.AddRange(recorder.OnMovement(id, Bucket, X, Y, Z, InVehicle, claimed < 0 ? speed : claimed, Health, _arrival));
            }
        }
    }

    [Fact]
    public void NormalPlay_WithABadNetwork_WritesNothing()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var recorder = new AntiCheatRecorder();
            var p = new Walk(recorder, seed: seed);
            p.Go(0, 12_000);
            p.Go(7.5, 40_000);                        // running
            p.InVehicle = true;
            p.Go(58, 60_000);                         // faster than the fastest car of the recorded sessions
            p.InVehicle = false;
            p.Go(45, 2500);                           // jumps out of it
            p.Go(6, 20_000);
            p.InVehicle = true;
            p.Go(140, 60_000, climb: 4);              // a plane
            p.InVehicle = false;
            p.Go(55, 20_000, climb: -40);             // and a parachute
            p.Go(5, 20_000);
            Assert.True(p.Records.Count == 0, $"seed {seed}: {string.Join('\n', p.Records)}");
            Assert.True(recorder.Checks > 5000);
        }
    }

    [Fact]
    public void ArrivalsThatTheServerOrTheGameCause_WriteNothing()
    {
        var recorder = new AntiCheatRecorder();
        var p = new Walk(recorder);
        p.Go(3, 15_000);
        p.X += 5000;                                  // the first seconds after joining are free, but this is later
        recorder.ExpectTeleport("p", p.X, 0, 10, p.NowMs - 8000); // an order that the client took 8 s to carry out
        p.Go(3, 15_000);
        recorder.ExpectTeleport("p", 100, 0, 10, p.NowMs);
        recorder.ExpectTeleport("p", 9000, 0, 10, p.NowMs);
        p.X = 9000;                                   // two orders in a row: it may only be seen in the last one
        p.Go(3, 15_000);
        recorder.RememberPlace("p", p.X, 0, 10, reported: true);
        double saved = p.X;
        p.InVehicle = true;
        p.Go(30, 60_000);
        p.InVehicle = false;
        p.X = saved;                                  // "go back to the saved place" of the menu
        p.Go(3, 15_000);
        p.Health = 0;
        p.Go(0, 5000);
        p.X += 3000;                                  // the hospital
        p.Go(0, 1000);
        p.Health = 200;
        p.Go(3, 15_000);
        p.Bucket = 7;
        p.X -= 4000;                                  // the character creator
        p.Go(1, 15_000);
        Assert.True(p.Records.Count == 0, string.Join('\n', p.Records));
    }

    [Fact]
    public void DriverAndPassenger_ApartInTheSameCar_WriteNothing()
    {
        var recorder = new AntiCheatRecorder();
        Walk driver = new(recorder, "driver") { InVehicle = true }, passenger = new(recorder, "passenger", 2) { InVehicle = true, X = -16.4 };
        var onTheRoof = new Walk(recorder, "roof", 3) { Z = 12 };
        for (int i = 0; i < 1200; i++)
        {
            foreach (Walk w in new[] { driver, passenger, onTheRoof }) w.Go(48, 50);
        }
        Assert.Empty(driver.Records.Concat(passenger.Records).Concat(onTheRoof.Records));
    }

    [Fact]
    public void Teleport_IsWritten_AndOnlyOnceEachTenSeconds()
    {
        var recorder = new AntiCheatRecorder();
        var p = new Walk(recorder);
        p.Go(3, 15_000);
        recorder.RememberPlace("p", 8000, 0, 10, reported: true); // it says so, but nobody has seen it there
        p.X = 8000;
        p.Go(3, 1000);
        AntiCheatRecord first = Assert.Single(p.Records);
        Assert.Equal((AntiCheatRule.Teleport, "p", 1), (first.Rule, first.PlayerId, first.Times));
        Assert.InRange(first.Value, 7900, 8000);
        for (int i = 0; i < 5; i++) { p.X += 1000; p.Go(3, 1000); }
        Assert.Single(p.Records);
        p.Go(3, 10_000);
        p.X += 1000;
        p.Go(3, 1000);
        Assert.Equal(2, p.Records.Count);
        Assert.Equal(6, p.Records[1].Times);
        Assert.Contains("teleport=7", recorder.Format());
    }

    [Theory]
    [InlineData(false, 32, 0)]
    [InlineData(false, 60, 0)]
    [InlineData(true, 320, 0)]
    [InlineData(false, 260, -40)] // too fast, even falling
    public void Speed_IsWritten_WhenItLasts(bool inVehicle, double speed, double climb)
    {
        var recorder = new AntiCheatRecorder();
        var p = new Walk(recorder) { InVehicle = inVehicle };
        p.Go(3, 12_000);
        p.Go(speed, 12_000, climb);
        Assert.NotEmpty(p.Records);
        Assert.All(p.Records, r => Assert.Equal(AntiCheatRule.Speed, r.Rule));
        Assert.InRange(p.Records[0].Value, speed * 0.5, speed * 1.5);
    }

    [Fact]
    public void Cadence_OfMovementsAndHits()
    {
        var recorder = new AntiCheatRecorder();
        var found = new List<AntiCheatRecord>();
        for (int i = 0; i < 2000; i++) found.AddRange(recorder.OnMovement("flood", 0, 0, 0, 0, false, 0, 200, 1000 + i * 5));   // 200/s
        for (int i = 0; i < 2000; i++) found.AddRange(recorder.OnMovement("fine", 0, 0, 0, 0, false, 0, 200, 1000 + i * 20));   // 50/s
        for (int i = 0; i < 300; i++) found.AddRange(recorder.OnHit("rapid", "v", 10, 1000 + i * 20));                          // 50/s
        for (int i = 0; i < 300; i++) found.AddRange(recorder.OnHit("rifle", i % 2 == 0 ? "v" : "w", 10, 1000 + i * 33));       // 15/s to each of two
        Assert.Equal(["flood", "rapid"], found.Select(r => r.PlayerId).Distinct());
        Assert.All(found, r => Assert.Equal(AntiCheatRule.Cadence, r.Rule));
    }

    [Fact]
    public void Damage_TooMuch_TooFar_AndAbsorbed()
    {
        var recorder = new AntiCheatRecorder();
        Assert.Empty(recorder.OnHit("a", "v", 150, 1000));
        Assert.Contains("too_much", Assert.Single(recorder.OnHit("a", "v", 200, 1000)).Detail);
        Assert.Contains("too_far", Assert.Single(recorder.OnFarHit("b", "v", 900, 260, 1000)).Detail);

        List<AntiCheatRecord> Shoot(string victim, Func<int, int> health)
        {
            var found = new List<AntiCheatRecord>();
            for (int i = 0; i < 200; i++)
            {
                long now = 100_000 + i * 100;
                if (i % 5 == 0) recorder.OnDeliveredHit(victim, 50, now);
                found.AddRange(recorder.OnMovement(victim, 0, 0, 0, 0, false, 0, health(i), now));
            }
            return found;
        }
        Assert.All(Shoot("god", _ => 200), r => Assert.Contains("absorbed", r.Detail));
        Assert.NotEmpty(recorder.Recent().Where(r => r.PlayerId == "god"));
        Assert.Empty(Shoot("hurt", i => 200 - i / 10));
        Assert.Empty(Shoot("dead", i => i < 20 ? 200 - i * 10 : 0));
        recorder.OnMovement("staff", 0, 0, 0, 0, false, 0, 200, 99_000);
        recorder.SetUntouchable("staff", true);
        Assert.Empty(Shoot("staff", _ => 200));
    }

    [Fact]
    public void Option_OnlyKnowsHowToWriteDown_AlsoWithAnOldFile()
    {
        Assert.Equal("record", AntiCheatOption.Normalize(" Record "));
        foreach (string? other in new[] { null, "", "on", "true", "kick", "enforce" }) Assert.Equal("off", AntiCheatOption.Normalize(other));
        string path = Path.Combine(Path.GetTempPath(), $"ss-ac-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"AntiCheatEnabled\": true, \"ServerName\": \"old\"}");
            ServerConfig old = ServerConfigStore.Load(path);
            Assert.Equal(("old", "record"), (old.ServerName, old.AntiCheat)); // on, like in a new server: it never throws anybody out
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Console_TurnsItOn_ItWritesToTheLog_AndThePlayerGoesOnAsBefore()
    {
        await using var srv = new UdpTestServer(c => c.AntiCheat = "off");
        string path = Path.Combine(Path.GetTempPath(), $"ss-ac-{Guid.NewGuid():N}.json");
        var log = new List<string>();
        srv.Relay.Line += line => { lock (log) if (line.StartsWith("[anticheat]", StringComparison.Ordinal)) log.Add(line); };
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Snet2UdpClient a = await srv.EnterAsync("a", "A"), b = await srv.EnterAsync("b", "B", 5);
            uint sequence = 0;
            async Task Jump(double x)
            {
                await Collect(b, 0);
                await a.SendAsync(Movement("a", ++sequence, x));
                Assert.Contains(await Collect(b), t => IsMovement(t, "a", x)); // far or near, recorded or not: it goes on
            }
            await Jump(100);
            Assert.False(srv.Relay.Recording);
            Assert.True(Run("/anticheat record"));
            Assert.Equal("record", ServerConfigStore.Load(path).AntiCheat);
            Assert.True(srv.Relay.Recording);

            for (int i = 0; i < 8; i++) await a.SendTextAsync($"HIT:a|b|0x1|{180 + i}");
            await WaitUntil(() => { lock (log) return log.Any(l => l.Contains("rule=damage player=a")); });
            await Jump(200);
            Assert.Equal(1, log.Count);                    // the jump is within the first seconds: free
            Assert.True(Run("/anticheat"));
            Assert.Equal("record", srv.Config.AntiCheat);  // asking does not change it
            Assert.True(a.IsConnected);
            Assert.True(srv.Host.IsPlayerOnline("a"));
            Assert.Empty(srv.Host.Commands.PollForPlayer("a"));

            Assert.True(Run("/anticheat off"));
            Assert.Equal("off", ServerConfigStore.Load(path).AntiCheat);
            await a.SendTextAsync("HIT:a|b|0x1|199");
            await Jump(300);
            Assert.Equal(1, log.Count);
            Assert.Equal(0, srv.Relay.Recorder.Total);
        }
        finally { File.Delete(path); }
    }
}
