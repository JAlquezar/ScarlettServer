using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Http;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>Real HTTP API and UDP relay on loopback, as a hosted server runs them.</summary>
internal sealed class UdpTestServer : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ss-f1-{Guid.NewGuid():N}");
    private readonly List<Snet2UdpClient> _clients = [];

    public UdpTestServer(Action<ServerConfig>? configure = null, Action<ServerApiHost>? prepare = null)
    {
        Directory.CreateDirectory(_dir);
        // A free port is only free until somebody takes it, and interop.ps1 starts twelve servers at the same time.
        using var turn = new Mutex(false, "scarlett-test-ports");
        try { turn.WaitOne(TimeSpan.FromSeconds(60)); } catch (AbandonedMutexException) { /* the one before broke, and the turn is ours */ }
        try { Start(configure, prepare); }
        finally { turn.ReleaseMutex(); }
        Http = new HttpClient { BaseAddress = new Uri($"http://localhost:{Config.InfoPort}") };
    }

    /// <summary>The server closes and opens again with the same folder, as when its owner restarts it. Everybody is out.</summary>
    public async Task RestartAsync(Action<ServerApiHost>? prepare = null)
    {
        foreach (Snet2UdpClient c in _clients) c.Dispose();
        _clients.Clear();
        Http.Dispose();
        Relay.Dispose();
        Host.Dispose();
        await Task.Delay(50);
        Relay = new ScarlettUdpRelay();
        ServerConfig before = Config;
        Start(c => { foreach (var p in typeof(ServerConfig).GetProperties().Where(p => p.CanWrite && p.Name is not (nameof(c.InfoPort) or nameof(c.RelayPort)))) p.SetValue(c, p.GetValue(before)); }, prepare);
        Http = new HttpClient { BaseAddress = new Uri($"http://localhost:{Config.InfoPort}") };
    }

    [MemberNotNull(nameof(Config), nameof(Host))]
    private void Start(Action<ServerConfig>? configure, Action<ServerApiHost>? prepare)
    {
        Config = new ServerConfig
        {
            ServerName = "F1", InfoPort = FreePort(tcp: true), RelayPort = FreePort(tcp: false),
            EnableMasterDirectory = false, EnableLanDiscovery = false, AutoBackupEnabled = false, RateLimitPerMinute = 1000,
            BaseResources = "off",  // each test puts the resources that it needs
        };
        configure?.Invoke(Config);
        string path = Path.Combine(_dir, "server-config.json");
        ServerConfigStore.Save(Config, path);
        Host = new ServerApiHost(path);
        prepare?.Invoke(Host);
        Host.AttachUdpRelay(Relay);
        Host.Start(Config);
        Relay.Start(Config.RelayPort, Host.WorldSync, _dir);
    }

    public ServerConfig Config { get; private set; }
    public ServerApiHost Host { get; private set; }
    public ScarlettUdpRelay Relay { get; private set; } = new();
    public HttpClient Http { get; private set; }
    public IPEndPoint RelayEndPoint => new(IPAddress.Loopback, Config.RelayPort);

    public async Task<string> JoinAsync(string playerId, string name, byte[]? identitySeed = null, byte[]? sessionSeed = null)
    {
        using HttpResponseMessage res = await Http.JoinAsync(new { playerId, playerName = name }, identitySeed, sessionSeed);
        res.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("sessionToken").GetString()!;
    }

    public Snet2UdpClient Client(string playerId, string token, byte[]? sessionSeed = null, Snet2Caps? caps = null)
    {
        var c = new Snet2UdpClient(Config.RelayPort, playerId, token, sessionSeed ?? JoinHelper.SessionSeedOf(playerId), caps: caps);
        _clients.Add(c);
        return c;
    }

    /// <summary>Joins, connects and places a player.</summary>
    public async Task<Snet2UdpClient> EnterAsync(string playerId, string name, double x = 0, byte[]? sessionSeed = null, Snet2Caps? caps = null)
    {
        Snet2UdpClient c = Client(playerId, await JoinAsync(playerId, name, sessionSeed: sessionSeed), sessionSeed, caps);
        Assert.True(await c.ConnectAsync(TimeSpan.FromSeconds(3)), $"{playerId} could not connect");
        await c.SendTextAsync(Sync(playerId, x));
        await WaitUntil(() => Host.WorldSync.GetSnapshot().Entities.Any(e => e.PlayerId == playerId));
        return c;
    }

    public static string Sync(string playerId, double x, int health = 200, string name = "forged") =>
        FormattableString.Invariant($"SYNC:{playerId}|{x}|0|0|0|0|0|{name}|0|0|0|0|0|1|0|0|0|-1|0x0|0x0|{health}");

    /// <summary>A movement as the native client sends it.</summary>
    public static Snet2Tlv Movement(string playerId, uint sequence, double x, double y = 0, double velX = 0, uint car = 0, int health = 200, byte stars = 0, int seat = 0, double z = 0) =>
        new((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode(
            playerId, sequence, x, y, z, 0, velX, 0, 0, 1, 0, 0, 0, car != 0 ? seat : -1, car, car != 0 ? 1UL : 0UL, 1, 0, health, 0, 0, 0f, 0f, 0, 0) { WantedLevel = stars }));

    public static bool IsMovement(Snet2Tlv t, string playerId, double x) =>
        t.Tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(t.Payload, out Snet2MovementNode mv)
        && mv.PlayerId == playerId && Math.Abs(mv.X - x) < 0.01;

    public static async Task WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < end, "Condition not met in time");
            await Task.Delay(15);
        }
    }

    /// <summary>Everything received so far plus what arrives in the window. Environment broadcasts are left out.</summary>
    public static async Task<List<Snet2Tlv>> Collect(Snet2UdpClient c, int windowMs = 250)
    {
        await Task.Delay(windowMs);
        var all = new List<Snet2Tlv>();
        while (c.Inbox.TryRead(out Snet2Tlv tlv))
            if (!Text(tlv).StartsWith("WORLD:", StringComparison.Ordinal) && !Text(tlv).StartsWith("AREAHOST:", StringComparison.Ordinal))
                all.Add(tlv);
        return all;
    }

    public static async Task<List<string>> CollectText(Snet2UdpClient c, int windowMs = 250) =>
        (await Collect(c, windowMs)).Select(Text).Where(t => t.Length > 0).ToList();

    public static string Text(Snet2Tlv t) => t.Tag == (byte)Snet2Tag.LegacyTextTunnel ? Encoding.UTF8.GetString(t.Payload) : "";

    private static int _lastPort = 20_000 + Environment.ProcessId % 10_000;

    /// <summary>Below the range that Windows gives to clients, and never the same one twice in a run.</summary>
    internal static int FreePort(bool tcp)
    {
        while (true)
        {
            int port = Interlocked.Increment(ref _lastPort);
            Assert.True(port < 49_000, "No free port");
            try
            {
                // Windows lets a program have the port on every address while another one has it on 127.0.0.1, so both are tried.
                foreach (IPAddress address in new[] { IPAddress.Any, IPAddress.Loopback })
                {
                    using var s = new Socket(AddressFamily.InterNetwork, tcp ? SocketType.Stream : SocketType.Dgram, tcp ? ProtocolType.Tcp : ProtocolType.Udp);
                    s.Bind(new IPEndPoint(address, port));
                }
                return port;
            }
            catch (SocketException) { /* in use by another program: the next one */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (Snet2UdpClient c in _clients) c.Dispose();
        Http.Dispose();
        Relay.Dispose();
        Host.Dispose();
        await Task.Delay(50);
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* a log file may still be closing */ }
    }
}
