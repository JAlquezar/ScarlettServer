using System.IO;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>Delivery by turns: who hears about whom, how often and with how many bytes.</summary>
public sealed class DeliveryTests
{
    private const int TurnMs = 10;
    private const double Scope = 350;

    /// <summary>Players that send every 50 ms and one of them, "me", that listens.</summary>
    private sealed class Scene(DeliveryPacerOptions? options = null)
    {
        private readonly Dictionary<string, (int Bucket, double X, int Size)> _players = [];
        private uint _sequence;
        private long _nowMs = 1000;
        private DeliveryPacer? _pacer;

        public DeliveryPacer Pacer => _pacer ??= new DeliveryPacer(options, () => _nowMs);
        public Dictionary<string, List<long>> Heard { get; } = [];
        public long Bytes { get; private set; }

        public void Place(string id, double x, int bucket = 0, int size = 60) => _players[id] = (bucket, x, size);
        public void Silence(string id) => _players.Remove(id);
        public int Count(string id) => Heard.GetValueOrDefault(id)?.Count ?? 0;
        public void Reset() { Heard.Clear(); Bytes = 0; }

        public void Run(int ms, int stepMs = 50)
        {
            for (long end = _nowMs + ms; _nowMs < end;)
            {
                _nowMs += TurnMs / 2; // they arrive between two turns
                if (_nowMs % stepMs == TurnMs / 2)
                {
                    _sequence++;
                    foreach ((string id, var p) in _players) Pacer.OfferMovement(id, p.Bucket, p.X, 0, 0, _sequence, Name(id, p.Size));
                }
                _nowMs += TurnMs / 2;
                Pacer.BeginTurn();
                foreach (Snet2Tlv t in Pacer.TakeTurn("me", 0, Scope))
                {
                    string id = System.Text.Encoding.ASCII.GetString(t.Payload).TrimEnd('\0');
                    if (!Heard.TryGetValue(id, out List<long>? times)) Heard[id] = times = [];
                    times.Add(_nowMs);
                    Bytes += 3 + t.Payload.Length;
                }
            }
        }

        private static byte[] Name(string id, int size)
        {
            byte[] payload = new byte[size];
            System.Text.Encoding.ASCII.GetBytes(id, payload);
            return payload;
        }
    }

    [Fact]
    public void Grid_NeverLeavesAnybodyOut_AndSkipsWhoIsFar()
    {
        var rng = new Random(7);
        var grid = new SpatialGrid<int>();
        (int Bucket, double X, double Y)[] all = Enumerable.Range(0, 600)
            .Select(_ => (rng.Next(2), rng.NextDouble() * 6000 - 3000, rng.NextDouble() * 6000 - 3000)).ToArray();
        for (int i = 0; i < all.Length; i++) grid.Add(all[i].Bucket, all[i].X, all[i].Y, i);
        int visited = 0;
        foreach ((int bucket, double x, double y) in all)
        {
            var found = new List<int>();
            grid.Near(bucket, x, y, Scope, found);
            visited += found.Count;
            Assert.Equal(found.Count, found.Distinct().Count());
            Assert.All(found, i => Assert.Equal(bucket, all[i].Bucket));
            IEnumerable<int> near = Enumerable.Range(0, all.Length).Where(i => all[i].Bucket == bucket && Math.Pow(all[i].X - x, 2) + Math.Pow(all[i].Y - y, 2) <= Scope * Scope);
            Assert.Empty(near.Except(found));
        }
        Assert.True(visited < all.Length * all.Length / 20, $"{visited} visits");
        grid.Clear();
        var none = new List<int>();
        grid.Near(0, 0, 0, 5000, none);
        Assert.Empty(none);
    }

    [Fact]
    public void TheNearerSomebodyIs_TheMoreOftenItIsHeard()
    {
        var s = new Scene();
        s.Place("me", 0);
        s.Place("near", 20);
        s.Place("mid", 100);
        s.Place("far", 300);
        s.Place("away", 2000);
        s.Place("other world", 10, bucket: 1);
        s.Run(10_000);
        Assert.InRange(s.Count("near"), 198, 200);  // everything that it sent
        Assert.InRange(s.Count("mid"), 95, 105);    // 60 ms: every second one
        Assert.InRange(s.Count("far"), 63, 70);     // 120 ms: every third one
        Assert.InRange(s.Count("away"), 4, 6);      // the map and the list of players
        Assert.Equal(0, s.Count("other world"));
        Assert.Equal(0, s.Count("me"));
    }

    [Fact]
    public void WhoeverStops_IsLeftInTheLastPlace()
    {
        var s = new Scene();
        s.Place("me", 0);
        s.Place("far", 300);
        s.Run(1000);                         // the last movement of "far" was not due yet
        long before = s.Heard["far"][^1];
        s.Silence("far");
        s.Run(1000);
        Assert.True(s.Heard["far"][^1] > before);
        int count = s.Count("far");
        s.Run(3000);
        Assert.Equal(count, s.Count("far")); // and then it is not repeated
    }

    [Fact]
    public void Budget_IsRespected_AndNobodyIsForgotten()
    {
        var s = new Scene(new DeliveryPacerOptions { BytesPerSecond = 20_000 });
        s.Place("me", 0);
        for (int i = 0; i < 20; i++) s.Place($"near{i}", 10 + i);
        for (int i = 0; i < 40; i++) s.Place($"far{i}", 200 + i);
        s.Run(1000);
        s.Reset();
        s.Run(20_000);
        Assert.InRange(s.Bytes, 20_000 * 20 * 0.9, 20_000 * 20 * 1.02);
        Assert.True(s.Pacer.Postponed > 0);
        int worstNear = Enumerable.Range(0, 20).Min(i => s.Count($"near{i}")), bestFar = Enumerable.Range(0, 40).Max(i => s.Count($"far{i}"));
        Assert.True(worstNear > bestFar, $"near {worstNear}, far {bestFar}");
        Assert.All(Enumerable.Range(0, 40), i => Assert.True(s.Count($"far{i}") >= 10, $"far{i} was heard {s.Count($"far{i}")} times in 20 s"));
    }

    [Fact]
    public void AnOvertakenMovementIsIgnored_AndARestartedClientIsNot()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(clock: () => now);
        byte[]? Next(uint sequence)
        {
            now += 100;
            pacer.OfferMovement("a", 0, 5, 0, 0, sequence, [(byte)sequence]);
            pacer.BeginTurn();
            return pacer.TakeTurn("me", 0, Scope).SingleOrDefault().Payload;
        }
        Assert.Equal([200], Next(200));
        Assert.Null(Next(199));
        Assert.Null(Next(200));
        Assert.Equal([201], Next(201));
        Assert.NotNull(Next(5000));
        Assert.Equal([1], Next(1)); // far behind: it started to count again
    }

    [Fact]
    public void Details_AreNeverLost_AndAPoseIsReplacedByTheNewerOne()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(new DeliveryPacerOptions { BytesPerSecond = 40 }, () => now);
        for (byte i = 0; i < 10; i++) pacer.OfferDetail("me", new Snet2Tlv((byte)Snet2Tag.EntitySnapshot, [i, 1]));
        pacer.OfferPose("me", 9, 10, [1]);
        pacer.OfferPose("me", 9, 10, [2]);
        pacer.BeginTurn();
        List<Snet2Tlv> first = pacer.TakeTurn("me", 0, Scope);
        Assert.Equal(Enumerable.Range(0, 10).Select(i => (byte)i), first.Where(t => t.Payload.Length == 2).Select(t => t.Payload[0]));
        List<byte[]> poses = first.Where(t => t.Payload.Length == 1).Select(t => t.Payload).ToList();
        for (int i = 0; i < 40; i++)
        {
            now += 100;
            pacer.BeginTurn();
            poses.AddRange(pacer.TakeTurn("me", 0, Scope).Select(t => t.Payload));
        }
        Assert.Equal([2], Assert.Single(poses));
    }

    [Fact]
    public async Task Console_TurnsItOnAndOff_WithPlayersInside()
    {
        await using var srv = new UdpTestServer(c => c.NetBatching = false);
        string path = Path.Combine(Path.GetTempPath(), $"ss-batch-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Assert.False(srv.Config.NetBatching);
            Assert.Contains("batch=off", srv.Relay.FormatSnet2Stats());
            Snet2UdpClient a = await srv.EnterAsync("a", "A"), b = await srv.EnterAsync("b", "B", 5), old = await srv.EnterAsync("old", "Old", 9, caps: Snet2Caps.AllImplemented);
            double x = 0;
            uint sequence = 0;
            async Task Moves()
            {
                await Collect(b, 0);
                await Collect(old, 0);
                x += 1;
                await a.SendAsync(Movement("a", ++sequence, x));
                foreach (Snet2UdpClient c in new[] { b, old })
                    Assert.Contains(await Collect(c), t => IsMovement(t, "a", x));
            }
            await Moves();
            Assert.True(Run("/netbatch on"));
            Assert.True(ServerConfigStore.Load(path).NetBatching);
            await Moves();
            await Moves();
            Assert.Contains("batch=on", srv.Relay.FormatSnet2Stats());
            Assert.True(Run("/netbatch"));       // asking does not change it
            Assert.True(srv.Config.NetBatching);
            Assert.True(Run("/netbatch off"));
            Assert.False(ServerConfigStore.Load(path).NetBatching);
            await Moves();
        }
        finally { File.Delete(path); }
    }
}
