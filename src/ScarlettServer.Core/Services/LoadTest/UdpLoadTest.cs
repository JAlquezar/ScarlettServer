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

/// <param name="Walk">Everybody on foot and with a posture, and one of each two standing still, as in a square. Otherwise all of them drive.</param>
/// <param name="LineKbytes">What the line of each player carries each second. Zero is without limit.</param>
/// <param name="Spread">False puts everybody in the same place, the worst case. True places them over the map.</param>
public sealed record UdpLoadOptions(
    int Clients = 32, int Seconds = 20, EntityAuthorityMode Entities = EntityAuthorityMode.Vehicles,
    bool Spread = false, bool Batching = false, string Cipher = CipherOption.ChaCha, int StepMs = 50, bool FullSync = false, bool Scripts = false,
    bool Walk = false, bool Saving = true, double LossPercent = 0, int JitterMs = 0, int LineKbytes = 0)
{
    /// <summary>Between neighbours when they are spread. With the usual scope, each one has about nine around.</summary>
    public const double SpreadMeters = 200;
}

public sealed record UdpLoadReport(
    UdpLoadOptions Options, int Connected, double Seconds, double ServerCpuPercent, double GeneratorCpuPercent, double ServerMemoryMb,
    double DownKbpsPerClient, double DownKbpsMax, double UpKbpsPerClient, double PacketsPerClientSecond, long PacketsSent, long PacketsReceived,
    double DelayP50Ms, double DelayP95Ms, double NearGapP50Ms, double NearGapP95Ms, int SilentPairs, int Vehicles, double CopiesReadyPercent,
    double ActsPerClientSecond, double PosturesPerClientSecond)
{
    /// <summary>
    /// Packets of the server that never arrived, by the gaps in their numbers. What the server decides not to repeat to
    /// somebody far away is not a loss: that shows in the time between two movements of the near ones.
    /// </summary>
    public double LossPercent => PacketsSent == 0 ? 100 : 100.0 * (PacketsSent - PacketsReceived) / PacketsSent;

    /// <summary>Everybody in, almost nothing lost and the movements arriving in time.</summary>
    public bool Ok => Connected == Options.Clients && LossPercent < 2 && DelayP95Ms < 100 && SilentPairs == 0
        && (Options.Entities == EntityAuthorityMode.Off || CopiesReadyPercent > 98) && (!Options.FullSync || ActsPerClientSecond > 0);

    /// <summary>The budget of the load report: 60 % of a core, 30 ms, 0.5 % and 1.5 Mbps.</summary>
    public bool WithinBudget => Ok && ServerCpuPercent < 60 && DelayP95Ms < 30 && LossPercent < 0.5 && DownKbpsPerClient <= 1500;

    public override string ToString() => FormattableString.Invariant(
        $"UDP_LOAD ok={Ok} budget={WithinBudget} clients={Connected}/{Options.Clients} layout={(Options.Spread ? "spread" : "together")} entities={EntityAuthorityOption.Format(Options.Entities)} batch={(Options.Batching ? "on" : "off")} save={(Options.Saving ? "on" : "off")} on={(Options.Walk ? "foot" : "wheels")} line={Options.LossPercent:0.#}%/{Options.JitterMs}ms/{Options.LineKbytes}KBps cipher={Options.Cipher} fullsync={(Options.FullSync ? "on" : "off")} scripts={(Options.Scripts ? "on" : "off")} step={Options.StepMs}ms seconds={Seconds:0} serverCpu={ServerCpuPercent:0.0}%core generatorCpu={GeneratorCpuPercent:0}%core serverMem={ServerMemoryMb:0}MB down={DownKbpsPerClient:0}kbps downMax={DownKbpsMax:0}kbps up={UpKbpsPerClient:0}kbps packets={PacketsPerClientSecond:0}/s loss={LossPercent:0.000}% delayP50={DelayP50Ms:0.0}ms delayP95={DelayP95Ms:0.0}ms nearGapP50={NearGapP50Ms:0}ms nearGapP95={NearGapP95Ms:0}ms silentPairs={SilentPairs} vehicles={Vehicles} copies={CopiesReadyPercent:0.0}% acts={ActsPerClientSecond:0}/s postures={PosturesPerClientSecond:0}/s");
}

/// <summary>
/// Load over real sockets against a server in another process: HTTP join, encrypted UDP and players that drive in circles.
/// It measures this PC and the loopback network, not an Internet connection.
/// </summary>
public static class UdpLoadTest
{
    private const int ClientsPerAddress = 8;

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
            NetBatching = options.Batching, NetSaving = options.Saving, Cipher = options.Cipher, FullSync = options.FullSync, ClientScripts = options.Scripts,
            AntiCheat = options.FullSync ? AntiCheatOption.Record : AntiCheatOption.Off,
        };
        ServerConfigStore.Save(config, configPath);
        using Process server = startServer(configPath);
        var players = new List<UdpLoadPlayer>();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{config.InfoPort}"), Timeout = TimeSpan.FromSeconds(10) };
            await WaitForServerAsync(http, server, ct);
            for (int i = 0; i < options.Clients; i++) players.Add(await EnterAsync(http, config.RelayPort, i, options, ct));
            return await MeasureAsync(players, server, options, ct);
        }
        finally
        {
            foreach (UdpLoadPlayer p in players) p.Link.Dispose();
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

    private static async Task<UdpLoadReport> MeasureAsync(List<UdpLoadPlayer> players, Process server, UdpLoadOptions options, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var clock = Stopwatch.StartNew();
        bool measuring = false;
        Dictionary<string, UdpLoadPlayer> byId = players.ToDictionary(p => p.Id, StringComparer.Ordinal);
        Task[] loops = players.Select(p => Task.Run(() => p.PlayAsync(byId, clock, () => Volatile.Read(ref measuring), options, stop.Token), ct)).ToArray();
        await Task.Delay(4000, ct); // everybody in, cars registered

        server.Refresh();
        using var self = Process.GetCurrentProcess();
        TimeSpan serverCpu = server.TotalProcessorTime, selfCpu = self.TotalProcessorTime;
        long[] down = players.Select(p => p.Link.BytesReceived).ToArray();
        long up = players.Sum(p => p.Link.BytesSent);
        (long Arrived, long Sent)[] packets = players.Select(p => p.Link.PacketCounters).ToArray();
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
        double[] kbps = players.Select((p, i) => (p.Link.BytesReceived - down[i]) * 8 / 1000.0 / seconds).ToArray();
        up = players.Sum(p => p.Link.BytesSent) - up;
        long arrived = 0, sent = 0;
        for (int i = 0; i < players.Count; i++)
        {
            (long Arrived, long Sent) now = players[i].Link.PacketCounters;
            arrived += now.Arrived - packets[i].Arrived;
            sent += now.Sent - packets[i].Sent;
        }
        await Task.Delay(300, ct);
        await stop.CancelAsync();
        await Task.WhenAll(loops);

        double[] delays = players.SelectMany(p => p.DelaysMs).Order().ToArray();
        double[] gaps = players.SelectMany(p => p.NearGapsMs).Order().ToArray();
        static double At(double[] sorted, double q) => sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * q))];
        const double sureScope = 300; // inside of the scope of the server at any point of both circles
        int silent = players.Sum(p => players.Count(o => o != p && p.Sees(o, sureScope) && !p.Heard.Contains(o.Id)));
        UdpLoadPlayer[] drivers = players.Where(p => p.Car != 0).ToArray();
        var pairs = players.SelectMany(p => drivers.Where(d => p.Sees(d, sureScope)).Select(d => (Player: p, d.Car))).ToList();
        double ready = pairs.Count(x => x.Player.Entities.Copies.TryGetValue(x.Car, out EntityClient.Copy? c) && c.Ready);
        return new UdpLoadReport(
            options, players.Count(p => p.Link.IsConnected), seconds,
            100 * serverCpu.TotalSeconds / seconds, 100 * selfCpu.TotalSeconds / seconds, memory,
            kbps.Average(), kbps.Max(), up * 8 / 1000.0 / seconds / players.Count, sent / seconds / players.Count, sent, arrived,
            At(delays, 0.5), At(delays, 0.95), At(gaps, 0.5), At(gaps, 0.95), silent, drivers.Length, pairs.Count == 0 ? 0 : 100 * ready / pairs.Count,
            players.Sum(p => p.ActsHeard) / seconds / players.Count, players.Sum(p => p.PosturesHeard) / seconds / players.Count);
    }

    private static async Task<UdpLoadPlayer> EnterAsync(HttpClient http, int relayPort, int index, UdpLoadOptions options, CancellationToken ct)
    {
        string id = $"load-{index:D3}";
        (byte[] identitySeed, byte[] identityPub) = Snet2Ed25519.GenerateKeyPair();
        (byte[] sessionSeed, byte[] sessionPub) = Snet2Ed25519.GenerateKeyPair();
        using JsonDocument ch = JsonDocument.Parse(await http.GetStringAsync("/api/join/challenge", ct));
        string challenge = ch.RootElement.GetProperty("challenge").GetString() ?? "";
        string? server = ch.RootElement.TryGetProperty("serverKeyHex", out JsonElement key) ? key.GetString() : null;
        string identityHex = Hex(identityPub), sessionHex = Hex(sessionPub);
        using HttpResponseMessage res = await http.PostAsJsonAsync("/api/join", new
        {
            playerId = id, playerName = id, publicKeyHex = identityHex, sessionPublicKeyHex = sessionHex, joinChallenge = challenge,
            identitySignatureHex = Hex(Snet2Ed25519.Sign(identitySeed, JoinProofService.BuildMessage(id, identityHex, sessionHex, challenge, server))), serverKeyHex = server,
        }, ct);
        res.EnsureSuccessStatusCode();
        using JsonDocument joined = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        string token = joined.RootElement.GetProperty("sessionToken").GetString() ?? "";
        // The server limits each address. Real players do not share one, so these do not either.
        var address = new IPAddress([127, 0, 1, (byte)(1 + index / ClientsPerAddress)]);
        var link = new Snet2UdpClient(relayPort, id, token, sessionSeed, address);
        if (options.LossPercent > 0 || options.JitterMs > 0 || options.LineKbytes > 0) link.Line = new BadLine(options.LossPercent, 10, options.JitterMs, options.LineKbytes * 1000, index);
        if (!await link.ConnectAsync(TimeSpan.FromSeconds(10), ct)) Console.Error.WriteLine($"{id} could not connect");
        return new UdpLoadPlayer(index, id, link, options);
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
