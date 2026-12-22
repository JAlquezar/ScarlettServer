using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services.LoadTest;

public sealed record UdpLoadOptions(int Clients = 32, int Seconds = 20, EntityAuthorityMode Entities = EntityAuthorityMode.Vehicles);

public sealed record UdpLoadReport(
    int Clients, int Connected, double Seconds, string Entities, double ServerCpuPercent, double GeneratorCpuPercent, double ServerMemoryMb,
    double DownKbpsPerClient, double UpKbpsPerClient, long Expected, long Received, double DelayP50Ms, double DelayP95Ms,
    int Vehicles, double CopiesReadyPercent)
{
    public double LossPercent => Expected == 0 ? 100 : 100.0 * (Expected - Received) / Expected;

    /// <summary>Everybody in, almost nothing lost and the movements arriving in time.</summary>
    public bool Ok => Connected == Clients && LossPercent < 2 && DelayP95Ms < 100
        && (Entities == EntityAuthorityOption.Off || CopiesReadyPercent > 98);

    public override string ToString() => FormattableString.Invariant(
        $"UDP_LOAD ok={Ok} clients={Connected}/{Clients} seconds={Seconds:0} entities={Entities} serverCpu={ServerCpuPercent:0}%core generatorCpu={GeneratorCpuPercent:0}%core serverMem={ServerMemoryMb:0}MB down={DownKbpsPerClient:0}kbps up={UpKbpsPerClient:0}kbps received={Received}/{Expected} loss={LossPercent:0.00}% delayP50={DelayP50Ms:0.0}ms delayP95={DelayP95Ms:0.0}ms vehicles={Vehicles} copies={CopiesReadyPercent:0.0}%");
}

/// <summary>
/// Load over real sockets against a server in another process: HTTP join, encrypted UDP and players that drive in circles.
/// It measures this PC and the loopback network, not an Internet connection.
/// </summary>
public static class UdpLoadTest
{
    private const int StepMs = 50;
    private const int ClientsPerAddress = 8;

    private sealed class Player(int index, string id, Snet2UdpClient link)
    {
        public readonly object Gate = new();
        public readonly string Id = id;
        public readonly Snet2UdpClient Link = link;
        public readonly EntityClient Entities = new(id) { CreateDelayMs = 100 };
        public readonly ConcurrentDictionary<uint, long> SentAt = new();
        public readonly Dictionary<string, (uint First, uint Last, long Count)> Heard = new(StringComparer.Ordinal);
        public readonly List<double> DelaysMs = [];
        public readonly double Radius = 20 + index % 8 * 5;
        public readonly double Phase = index * 0.7;
        public uint Sequence;
        public uint Car;
        public bool Asked;
    }

    public static async Task<UdpLoadReport> RunAsync(UdpLoadOptions options, Func<string, Process> startServer, CancellationToken ct = default)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"scarlett-load-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string configPath = Path.Combine(dir, "server-config.json");
        var config = new ServerConfig
        {
            ServerName = "Load test", InfoPort = FreePort(ProtocolType.Tcp), RelayPort = FreePort(ProtocolType.Udp), MaxPlayers = options.Clients + 4,
            EnableMasterDirectory = false, EnableLanDiscovery = false, AutoBackupEnabled = false, AutoCheckUpdates = false, OnboardingTourCompleted = true,
            RateLimitPerMinute = 100_000, EntityAuthority = EntityAuthorityOption.Format(options.Entities),
        };
        ServerConfigStore.Save(config, configPath);
        using Process server = startServer(configPath);
        var players = new List<Player>();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{config.InfoPort}"), Timeout = TimeSpan.FromSeconds(10) };
            await WaitForServerAsync(http, server, ct);
            for (int i = 0; i < options.Clients; i++) players.Add(await EnterAsync(http, config.RelayPort, i, ct));
            return await MeasureAsync(players, server, options, ct);
        }
        finally
        {
            foreach (Player p in players) p.Link.Dispose();
            if (!server.HasExited) server.Kill();
            await server.WaitForExitAsync(CancellationToken.None);
            await RemoveFolderAsync(dir);
        }
    }

    /// <summary>Windows frees the database files a moment after the process ends.</summary>
    private static async Task RemoveFolderAsync(string dir)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { Directory.Delete(dir, recursive: true); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 10) { Console.Error.WriteLine($"Temporary folder not removed: {ex.Message}"); return; }
                await Task.Delay(300);
            }
        }
    }

    private static async Task<UdpLoadReport> MeasureAsync(List<Player> players, Process server, UdpLoadOptions options, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var clock = Stopwatch.StartNew();
        bool measuring = false;
        Task[] loops = players.Select(p => Task.Run(() => PlayAsync(p, players, clock, () => Volatile.Read(ref measuring), options, stop.Token), ct)).ToArray();
        await Task.Delay(4000, ct); // everybody in, cars registered

        server.Refresh();
        using var self = Process.GetCurrentProcess();
        TimeSpan serverCpu = server.TotalProcessorTime, selfCpu = self.TotalProcessorTime;
        long down = players.Sum(p => p.Link.BytesReceived), up = players.Sum(p => p.Link.BytesSent);
        var watch = Stopwatch.StartNew();
        Volatile.Write(ref measuring, true);
        double memory = 0;
        while (watch.Elapsed.TotalSeconds < options.Seconds)
        {
            await Task.Delay(500, ct);
            server.Refresh();
            memory = Math.Max(memory, server.WorkingSet64 / 1048576.0);
        }
        double seconds = watch.Elapsed.TotalSeconds;
        Volatile.Write(ref measuring, false);
        serverCpu = server.TotalProcessorTime - serverCpu;
        self.Refresh();
        selfCpu = self.TotalProcessorTime - selfCpu;
        down = players.Sum(p => p.Link.BytesReceived) - down;
        up = players.Sum(p => p.Link.BytesSent) - up;
        await Task.Delay(300, ct);
        await stop.CancelAsync();
        await Task.WhenAll(loops);

        double[] delays = players.SelectMany(p => p.DelaysMs).Order().ToArray();
        double At(double q) => delays.Length == 0 ? 0 : delays[Math.Min(delays.Length - 1, (int)(delays.Length * q))];
        // Every player should have heard every other one, from the first message to the last.
        long received = players.Sum(p => p.Heard.Values.Sum(h => h.Count));
        long expected = players.Sum(p => p.Heard.Values.Sum(h => (long)h.Last - h.First + 1));
        int silentPairs = players.Count * (players.Count - 1) - players.Sum(p => p.Heard.Count);
        expected += silentPairs * (long)(seconds * 1000 / StepMs);
        uint[] cars = players.Where(p => p.Car != 0).Select(p => p.Car).ToArray();
        double wanted = cars.Length * (double)players.Count;
        double ready = players.Sum(p => cars.Count(car => p.Entities.Copies.TryGetValue(car, out EntityClient.Copy? c) && c.Ready));
        return new UdpLoadReport(
            options.Clients, players.Count(p => p.Link.IsConnected), seconds, EntityAuthorityOption.Format(options.Entities),
            100 * serverCpu.TotalSeconds / seconds, 100 * selfCpu.TotalSeconds / seconds, memory,
            down * 8 / 1000.0 / seconds / players.Count, up * 8 / 1000.0 / seconds / players.Count,
            expected, received, At(0.5), At(0.95), cars.Length, wanted == 0 ? 0 : 100 * ready / wanted);
    }

    private static async Task PlayAsync(
        Player p, List<Player> all, Stopwatch clock, Func<bool> measuring, UdpLoadOptions options, CancellationToken ct)
    {
        Dictionary<string, Player> byId = all.ToDictionary(o => o.Id, StringComparer.Ordinal);
        p.Entities.OnPermit = (_, permit) => p.Car = permit.NetId;
        // Reading on its own: waiting for the next step would add the timer of the system to every delay.
        Task reading = Task.Run(async () =>
        {
            await foreach (Snet2Tlv tlv in p.Link.Inbox.ReadAllAsync(ct))
                lock (p.Gate) Receive(p, tlv, byId, clock, measuring());
        }, ct);
        long next = clock.ElapsedMilliseconds;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                next += StepMs;
                List<(Snet2Tlv Tlv, bool Reliable)> output;
                lock (p.Gate) output = BuildStep(p, clock, options);
                await p.Link.SendAsync(output, ct);
                await Task.Delay((int)Math.Max(1, next - clock.ElapsedMilliseconds), ct);
            }
            await reading;
        }
        catch (OperationCanceledException) { /* end of the test */ }
    }

    private static void Receive(Player p, Snet2Tlv tlv, Dictionary<string, Player> byId, Stopwatch clock, bool measuring)
    {
        if (p.Entities.OnMessage(tlv, Environment.TickCount64) || !measuring) return;
        if (tlv.Tag != (byte)Snet2Tag.NodeMovement || !Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv)) return;
        if (!byId.TryGetValue(mv.PlayerId, out Player? sender) || !sender.SentAt.TryGetValue(mv.Sequence, out long sentTicks)) return;
        p.DelaysMs.Add((clock.ElapsedTicks - sentTicks) * 1000.0 / Stopwatch.Frequency);
        bool known = p.Heard.TryGetValue(mv.PlayerId, out var h);
        p.Heard[mv.PlayerId] = known
            ? (Math.Min(h.First, mv.Sequence), Math.Max(h.Last, mv.Sequence), h.Count + 1)
            : (mv.Sequence, mv.Sequence, 1);
    }

    private static List<(Snet2Tlv Tlv, bool Reliable)> BuildStep(Player p, Stopwatch clock, UdpLoadOptions options)
    {
        const double turn = 0.4;
        double angle = p.Phase + clock.Elapsed.TotalSeconds * turn;
        double x = Math.Cos(angle) * p.Radius, y = Math.Sin(angle) * p.Radius;
        double vx = -Math.Sin(angle) * p.Radius * turn, vy = Math.Cos(angle) * p.Radius * turn;
        if (!p.Asked && options.Entities != EntityAuthorityMode.Off && p.Entities.Mode != EntityAuthorityMode.Off)
        {
            p.Asked = true;
            p.Entities.RequestSpawn(0x1234, x, y, 5, 0);
        }
        if (p.Car != 0) p.Entities.SetPose(p.Car, x, y, 5, angle, vx, vy);
        uint sequence = ++p.Sequence;
        p.SentAt[sequence] = clock.ElapsedTicks;
        var node = new Snet2MovementNode(p.Id, sequence, x, y, 5, angle, vx, vy, 0, 1, 0, 0, 0,
            p.Car != 0 ? 0 : -1, p.Car, p.Car != 0 ? 0x1234UL : 0UL, 1, 0, 200, 0, 0, 0f, 0f, 0, 0);
        List<(Snet2Tlv Tlv, bool Reliable)> output = p.Entities.Step(Environment.TickCount64);
        output.Insert(0, (new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(node)), false));
        return output;
    }

    private static async Task<Player> EnterAsync(HttpClient http, int relayPort, int index, CancellationToken ct)
    {
        string id = $"load-{index:D3}";
        (byte[] identitySeed, byte[] identityPub) = Snet2Ed25519.GenerateKeyPair();
        (byte[] sessionSeed, byte[] sessionPub) = Snet2Ed25519.GenerateKeyPair();
        using JsonDocument ch = JsonDocument.Parse(await http.GetStringAsync("/api/join/challenge", ct));
        string challenge = ch.RootElement.GetProperty("challenge").GetString() ?? "";
        string identityHex = Hex(identityPub), sessionHex = Hex(sessionPub);
        using HttpResponseMessage res = await http.PostAsJsonAsync("/api/join", new
        {
            playerId = id, playerName = id, publicKeyHex = identityHex, sessionPublicKeyHex = sessionHex, joinChallenge = challenge,
            identitySignatureHex = Hex(Snet2Ed25519.Sign(identitySeed, JoinProofService.BuildMessage(id, identityHex, sessionHex, challenge))),
        }, ct);
        res.EnsureSuccessStatusCode();
        using JsonDocument joined = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        string token = joined.RootElement.GetProperty("sessionToken").GetString() ?? "";
        // The server limits each address. Real players do not share one, so these do not either.
        var address = new IPAddress([127, 0, 1, (byte)(1 + index / ClientsPerAddress)]);
        var link = new Snet2UdpClient(relayPort, id, token, sessionSeed, address);
        if (!await link.ConnectAsync(TimeSpan.FromSeconds(10), ct)) Console.Error.WriteLine($"{id} could not connect");
        return new Player(index, id, link);
    }

    private static async Task WaitForServerAsync(HttpClient http, Process server, CancellationToken ct)
    {
        for (int i = 0; i < 100; i++)
        {
            if (server.HasExited) throw new InvalidOperationException($"The server closed with code {server.ExitCode}.");
            try
            {
                using HttpResponseMessage r = await http.GetAsync("/api/join/challenge", ct);
                if (r.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { /* still starting */ }
            await Task.Delay(150, ct);
        }
        throw new TimeoutException("The server did not start in time.");
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    private static int FreePort(ProtocolType protocol)
    {
        using var s = new Socket(AddressFamily.InterNetwork, protocol == ProtocolType.Tcp ? SocketType.Stream : SocketType.Dgram, protocol);
        s.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)s.LocalEndPoint!).Port;
    }
}
