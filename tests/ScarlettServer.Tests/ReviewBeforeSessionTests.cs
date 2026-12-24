using System.Globalization;
using System.IO;
using System.IO.Compression;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Storage;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ReviewBeforeSessionTests
{
    /// <summary>What the window has: everything that awaits on it comes back to its only thread.</summary>
    private sealed class WindowThread : SynchronizationContext
    {
        public int Posts;
        public override void Post(SendOrPostCallback d, object? state) { Interlocked.Increment(ref Posts); ThreadPool.QueueUserWorkItem(_ => d(state)); }
    }

    [Fact]
    public async Task Server_StartedFromAWindow_DoesNotRunOnItsThread()
    {
        var window = new WindowThread();
        SynchronizationContext? before = SynchronizationContext.Current;
        UdpTestServer srv;
        SynchronizationContext.SetSynchronizationContext(window);
        try { srv = new UdpTestServer(); }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
        await using (srv)
        {
            await srv.EnterAsync("a", "A");
            await Task.Delay(700); // the slowest of the loops that matter turns every half a second
            Assert.Equal(0, window.Posts);
        }
    }

    [Fact]
    public async Task Relay_StoppedAndStarted_KeepsNothingOfWhoDoesNotComeBack()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "vehicles");
        await srv.EnterAsync("a", "A", caps: Snet2Caps.AllImplemented | Snet2Caps.EntityAuthority);
        await UdpTestServer.WaitUntil(() => !srv.Relay.Entities.FormatSummary().Contains("players=0"));
        srv.Relay.Stop();
        Assert.Contains("players=0", srv.Relay.Entities.FormatSummary());
        srv.Relay.Start(srv.Config.RelayPort, srv.Host.WorldSync);
        await srv.EnterAsync("b", "B", caps: Snet2Caps.AllImplemented | Snet2Caps.EntityAuthority);
        await UdpTestServer.WaitUntil(() => srv.Relay.Entities.FormatSummary().Contains("players=1"));
    }

    [Fact]
    public async Task Console_OnlyTimeMovesTheClock()
    {
        await using var srv = new UdpTestServer(c => { c.GameHour = 12; c.GameMinute = 0; });
        string path = Path.Combine(Path.GetTempPath(), $"ss-clock-{Guid.NewGuid():N}.json");
        try
        {
            srv.Host.WorldSync.SetEnvironment("clear", 21, 40, 0); // hours later
            srv.Config.TimeScale = 0;
            Assert.True(ConsoleCommandProcessor.TryExecute("/weather rain", srv.Host, srv.Config, path));
            WorldStateSnapshot now = srv.Host.WorldSync.GetSnapshot();
            Assert.Equal(("rain", 21, 40), (now.Weather, now.GameHour, now.GameMinute));
            Assert.True(ConsoleCommandProcessor.TryExecute("/time 6 15", srv.Host, srv.Config, path));
            now = srv.Host.WorldSync.GetSnapshot();
            Assert.Equal((6, 15), (now.GameHour, now.GameMinute));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Config_ThatIsDamaged_IsKeptAside()
    {
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-cfg-{Guid.NewGuid():N}")).FullName;
        try
        {
            string path = Path.Combine(dir, "server-config.json");
            ServerConfigStore.Save(new ServerConfig { ServerName = "Mine" }, path);
            ServerConfigStore.Save(new ServerConfig { ServerName = "Mine 2" }, path);
            Assert.Equal("Mine 2", ServerConfigStore.Load(path).ServerName);
            Assert.Equal([path], Directory.GetFiles(dir));
            File.WriteAllText(path, "{\"serverName\": \"Mi");
            Assert.NotEqual("Mine 2", ServerConfigStore.Load(path).ServerName);
            Assert.StartsWith("{\"serverName\"", File.ReadAllText(path + ".bad"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Backup_IncludesTheDatabaseThatIsOpen()
    {
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-bak-{Guid.NewGuid():N}")).FullName;
        try
        {
            string data = Directory.CreateDirectory(Path.Combine(dir, "data")).FullName;
            string cfg = Path.Combine(dir, "server-config.json");
            ServerConfigStore.Save(new ServerConfig(), cfg);
            using var storage = new StructuredStorageService(data);
            storage.EnsureInitialized();
            storage.UpsertKvp("ns", "key", "value", 1);
            ServerBackupEntry made = ServerBackupService.CreateBackup(dir, cfg);

            string copy = Path.Combine(dir, "copy");
            ZipFile.ExtractToDirectory(made.FilePath, copy);
            using var restored = new StructuredStorageService(Path.Combine(copy, "data"));
            restored.EnsureInitialized();
            Assert.Equal("value", restored.GetKvp("ns", "key"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task Teleport_IsStoredWhereItWasSent_WithACommaForDecimals()
    {
        await using var srv = new UdpTestServer();
        await srv.EnterAsync("a", "A");
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("es-ES");
        try { srv.Host.ExecuteAdminAction("a", "teleport", new Dictionary<string, string> { ["x"] = "1752.5", ["y"] = "-199.9", ["z"] = "52.2" }); }
        finally { CultureInfo.CurrentCulture = before; }
        PlayerRecord saved = srv.Host.Players.GetById("a")!;
        Assert.Equal((1752.5, -199.9), (saved.Stats.PosX, saved.Stats.PosY));
    }
}
