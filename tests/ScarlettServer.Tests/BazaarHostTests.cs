using System.IO;
using System.Net.Http;
using ScarlettServer.Services;
using ScarlettServer.Services.Bazaar;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The bazaar with a whole server around: what is installed runs, reaches the players and obeys its owner.</summary>
public sealed class BazaarHostTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nserver_script 'server.lua'\nclient_script 'client.lua'";
    private readonly FakeHub _hub = new();
    private readonly List<string> _log = [];

    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private async Task Say(string text)
    {
        for (int i = 0; i < 400 && !Said(text); i++) await Task.Delay(15);
        lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join("\n", _log)}");
    }

    private UdpTestServer Open(Action<ServerConfig>? configure = null, Action<ServerApiHost>? prepare = null) => new(c => { c.MasterServerUrl = FakeHub.Url; configure?.Invoke(c); }, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        host.UseBazaar(_hub.Http());
        prepare?.Invoke(host);
    });

    private BazaarItem Put(string id, string version = "1.0.0", string says = "hello", string[]? needs = null, bool starts = true) =>
        _hub.Put(id, version, [("fxmanifest.lua", Manifest), ("server.lua", $"print('{says} from {id}')"), ("client.lua", "-- game")], needs, starts);

    private static Task<BazaarOutcome> Do(UdpTestServer srv, BazaarAction what, string id) => srv.Host.ChangeBazaarAsync(what, id, null, default);

    [Fact]
    public async Task Install_StartsIt_AndPlayersAreOfferedItsFiles()
    {
        Put("notes");
        await using UdpTestServer srv = Open();
        BazaarOutcome done = await Do(srv, BazaarAction.Install, "notes");
        Assert.True(done.Ok, done.Message);
        await Say("hello from notes");
        string offered = await srv.Http.GetStringAsync("/api/resources/manifest");
        Assert.Contains("client.lua", offered);
        Assert.DoesNotContain("server.lua", offered);
        BazaarView view = await srv.Host.ListBazaarAsync(default);
        Assert.Equal("1.0.0", Assert.Single(view.Rows).Installed);
        await Task.Delay(500);  // longer than the watcher waits: its own files do not start it again
        lock (_log) Assert.Single(_log, l => l.Contains("hello from notes"));
    }

    [Fact]
    public async Task Stopped_ByTheOwner_StaysStopped_AfterAReloadAndARestart()
    {
        Put("notes");
        await using UdpTestServer srv = Open();
        await Do(srv, BazaarAction.Install, "notes");
        Assert.True(ConsoleCommandProcessor.TryExecute("/resource stop notes", srv.Host, srv.Config, srv.Host.ConfigFilePath));
        Assert.False(srv.Host.Resources.IsRunning("notes"));
        srv.Host.Resources.ScanAndReload();
        Assert.False(srv.Host.Resources.IsRunning("notes"));

        ServerConfig saved = ServerConfigStore.Load(srv.Host.ConfigFilePath);
        Assert.Equal("notes", saved.StoppedResources);
        using (var later = new ServerApiHost(srv.Host.ConfigFilePath))
        {
            later.UpdateConfig(saved);
            later.Resources.ScanAndReload();
            Assert.False(later.Resources.IsRunning("notes"));
        }
        Assert.True(ConsoleCommandProcessor.TryExecute("/resource start notes", srv.Host, srv.Config, srv.Host.ConfigFilePath));
        Assert.True(srv.Host.Resources.IsRunning("notes"));
        Assert.Equal("", ServerConfigStore.Load(srv.Host.ConfigFilePath).StoppedResources);
    }

    [Fact]
    public async Task Stopped_ByAScript_IsNotRemembered_AndAReloadDoesNotWakeItUp()
    {
        Put("notes");
        await using UdpTestServer srv = Open();
        await Do(srv, BazaarAction.Install, "notes");
        Assert.True(srv.Host.SetResourceRunning("notes", false));
        srv.Host.Resources.ScanAndReload();
        Assert.False(srv.Host.Resources.IsRunning("notes"));
        Assert.Equal("", srv.Config.StoppedResources);
    }

    [Fact]
    public async Task ServerCfg_DoesNotStartWhatTheOwnerStopped()
    {
        await using UdpTestServer srv = Open(c => c.StoppedResources = "quiet", host =>
        {
            foreach (string id in new[] { "quiet", "loud" })
            {
                string dir = Directory.CreateDirectory(Path.Combine(host.Resources.DirectoryPath, id)).FullName;
                File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), Manifest);
                File.WriteAllText(Path.Combine(dir, "server.lua"), $"print('hello from {id}')");
            }
            File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"), "ensure quiet\nensure loud");
        });
        await Say("hello from loud");
        Assert.False(srv.Host.Resources.IsRunning("quiet"));
        Assert.True(Said("'quiet'"));
    }

    [Fact]
    public async Task Update_ChangesIt_AndOneThatWasStopped_StaysStopped()
    {
        Put("notes"); Put("quiet");
        await using UdpTestServer srv = Open();
        await Do(srv, BazaarAction.Install, "notes");
        await Do(srv, BazaarAction.Install, "quiet");
        srv.Host.SetResourceWanted("quiet", false);
        Put("notes", "1.1.0", "news"); Put("quiet", "1.1.0", "news");
        Assert.All((await srv.Host.ListBazaarAsync(default)).Rows, r => Assert.True(r.CanUpdate));

        Assert.True((await Do(srv, BazaarAction.Update, "notes")).Ok);
        Assert.True((await Do(srv, BazaarAction.Update, "quiet")).Ok);

        await Say("news from notes");
        Assert.False(srv.Host.Resources.IsRunning("quiet"));
        Assert.False(Said("news from quiet"));
        Assert.All((await srv.Host.ListBazaarAsync(default)).Rows, r => Assert.False(r.CanUpdate));
    }

    [Fact]
    public async Task OneThatWouldCloseTheDoor_IsInstalledStopped()
    {
        Put("door", starts: false);
        await using UdpTestServer srv = Open();
        BazaarOutcome done = await Do(srv, BazaarAction.Install, "door");
        Assert.True(done.Ok, done.Message);
        Assert.False(srv.Host.Resources.IsRunning("door"));
        Assert.Equal("door", srv.Config.StoppedResources);
        await Task.Delay(200);
        Assert.False(Said("hello from door"));
    }

    [Fact]
    public async Task Needs_AreInstalledFirst_AndTheOnesOfTheServerCount()
    {
        Put("base"); Put("phone", needs: ["base", "oxmysql"]); Put("lost", needs: ["nobody"]);
        await using UdpTestServer srv = Open(c => c.BaseResources = "");
        BazaarOutcome done = await Do(srv, BazaarAction.Install, "phone");
        Assert.True(done.Ok, done.Message);
        Assert.True(srv.Host.Resources.IsRunning("base") && srv.Host.Resources.IsRunning("phone"));
        BazaarOutcome lost = await Do(srv, BazaarAction.Install, "lost");
        Assert.False(lost.Ok);
        Assert.Contains("nobody", lost.Message);
    }

    [Fact]
    public async Task Remove_StopsItAndTakesItAway()
    {
        Put("notes");
        await using UdpTestServer srv = Open();
        await Do(srv, BazaarAction.Install, "notes");
        srv.Host.SetResourceWanted("notes", false);
        Assert.True((await Do(srv, BazaarAction.Remove, "notes")).Ok);
        Assert.Null(srv.Host.Resources.Find("notes"));
        Assert.Equal("", srv.Config.StoppedResources);
        Assert.Null(Assert.Single((await srv.Host.ListBazaarAsync(default)).Rows).Installed);
    }

    [Fact]
    public void WithTheServerClosed_StoppingOneKeepsTheRestOfTheConfig()
    {
        string root = Path.Combine(Path.GetTempPath(), "scarlett-closed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string cfgPath = Path.Combine(root, "server-config.json");
            ServerConfigStore.Save(new ServerConfig { ServerName = "Mine", MasterServerUrl = FakeHub.Url }, cfgPath);
            using var host = new ServerApiHost(cfgPath);  // as the panel opens it: nobody has pressed Start
            host.Resources.CreateSampleResource();
            string id = host.Resources.GetAll()[^1].Id;
            Assert.True(host.SetResourceWanted(id, false));
            ServerConfig saved = ServerConfigStore.Load(cfgPath);
            Assert.Equal(("Mine", FakeHub.Url, id), (saved.ServerName, saved.MasterServerUrl, saved.StoppedResources));
        }
        finally { TestFolder.Delete(root); }
    }

    [Fact]
    public async Task HubDown_SaysWhy_AndWhatIsInstalledGoesOn()
    {
        Put("notes");
        await using UdpTestServer srv = Open();
        await Do(srv, BazaarAction.Install, "notes");
        _hub.Offline = true;
        BazaarView view = await srv.Host.ListBazaarAsync(default);
        Assert.Equal(BazaarState.Unreachable, view.State);
        BazaarOutcome other = await Do(srv, BazaarAction.Install, "other");
        Assert.False(other.Ok);
        Assert.Contains(view.Reason, other.Message);
        Assert.True(srv.Host.Resources.IsRunning("notes"));
        Assert.True((await Do(srv, BazaarAction.Remove, "notes")).Ok);  // it does not need the hub
    }

    [Fact]
    public async Task Console_InstallsAndSaysWhatChanged()
    {
        Put("notes"); Put("words");
        await using UdpTestServer srv = Open();
        void Type(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, srv.Host.ConfigFilePath));
        Type("/bazaar");
        await Say("words 1.0.0");
        Type("/bazaar install notes");
        await Say("hello from notes");
        File.WriteAllText(Path.Combine(srv.Host.Resources.Find("notes")!.Value.Directory, "server.lua"), "print('mine')");
        Put("notes", "2.0.0", "news");
        Type("/bazaar update all");
        await Say("server.lua.new");
        Type("/bazaar info notes");
        await Say("MIT");
        Type("/bazaar remove notes");
        for (int i = 0; i < 300 && srv.Host.Resources.Find("notes") is not null; i++) await Task.Delay(15);
        Assert.Null(srv.Host.Resources.Find("notes"));
        Type("/bazaar install nothing");
        await Say("'nothing'");
    }
}
