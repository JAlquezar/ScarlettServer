using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>F5.0: a server has everything on from the start, also one that existed before, and what its owner turns off stays off.</summary>
public sealed class DefaultsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ss-defaults-").FullName;
    private readonly List<string> _log = [];
    private string Settings => Path.Combine(_dir, "server-config.json");

    public void Dispose() => TestFolder.Delete(_dir);

    private const string AllOff = """
        { "ServerName": "Mine", "EntityAuthority": "off", "LiveMenus": false, "Cipher": "aes", "NetBatching": false, "ClientScripts": false,
          "FullSync": false, "FullSyncWithout": "dents", "AntiCheat": "off", "MaxPlayers": 12 }
        """;

    private static void AssertEverything(ServerConfig c, bool on)
    {
        Assert.Equal(on ? "all" : "off", c.EntityAuthority);
        Assert.Equal(on ? "record" : "off", c.AntiCheat);
        foreach ((string name, bool value) in new[] { ("FullSync", c.FullSync), ("ClientScripts", c.ClientScripts), ("NetBatching", c.NetBatching), ("LiveMenus", c.LiveMenus) })
            Assert.True(value == on, $"{name} is {value}");
    }

    [Fact]
    public void NewServer_HasEverythingOn()
    {
        AssertEverything(new ServerConfig(), on: true);
        AssertEverything(ServerConfigStore.Load(Settings), on: true);
        Assert.Null(ServerDefaults.TakeNotice(Settings));  // nothing changed in it, so there is nothing to say
        Assert.Equal("chacha", new ServerConfig().Cipher);
    }

    [Theory]
    [InlineData("{ \"ServerName\": \"Mine\" }")]
    [InlineData(AllOff)]
    public void AServerFromBefore_IsTurnedOnOnce_AndKeepsTheRest(string file)
    {
        File.WriteAllText(Settings, file);
        ServerConfig c = ServerConfigStore.Load(Settings);
        AssertEverything(c, on: true);
        Assert.Equal("Mine", c.ServerName);
        if (file == AllOff)
        {
            Assert.Equal(("aes", "dents", 12), (c.Cipher, c.FullSyncWithout, c.MaxPlayers));
            string said = ServerDefaults.TakeNotice(Settings)!;
            foreach (string order in new[] { "/entities all", "/fullsync on", "/clientscripts on", "/netbatch on", "/livemenus on", "/anticheat record" }) Assert.Contains(order, said);
        }
        Assert.Null(ServerDefaults.TakeNotice(Settings));
        Assert.Contains("\"DefaultsVersion\": 4", File.ReadAllText(Settings));  // written at once, not at the next change

        // From here on, it is what the owner says.
        (c.EntityAuthority, c.AntiCheat, c.FullSync, c.ClientScripts, c.NetBatching, c.LiveMenus) = ("off", "off", false, false, false, false);
        ServerConfigStore.Save(c, Settings);
        for (int start = 0; start < 2; start++) AssertEverything(ServerConfigStore.Load(Settings), on: false);
        Assert.Null(ServerDefaults.TakeNotice(Settings));
    }

    /// <summary>Free or roleplay is asked to a new server, and never to one that people already play on.</summary>
    [Fact]
    public void TheMode_IsAskedOnlyToANewServer_AndOneOfBeforeStaysAsItWas()
    {
        Assert.False(ServerConfigStore.Load(Settings).ModeChosen);
        // The last version before the question: the owner had turned something off, and it stays off.
        File.WriteAllText(Settings, "{ \"DefaultsVersion\": 1, \"FullSync\": false, \"BaseResources\": \"-chat\", \"GameMode\": \"race\" }");
        ServerConfig c = ServerConfigStore.Load(Settings);
        Assert.Equal((true, "race", false, "-chat"), (c.ModeChosen, c.GameMode, c.FullSync, c.BaseResources));
        Assert.Null(ServerDefaults.TakeNotice(Settings));
        Assert.True(ServerConfigStore.Load(Settings).ModeChosen);
    }

    /// <summary>The fine weather of before was nobody's wish either. Any other one is, and so is what is written from here on.</summary>
    [Theory]
    [InlineData("{ \"DefaultsVersion\": 3, \"Weather\": \"clear\" }", "cycle")]
    [InlineData("{ \"DefaultsVersion\": 3, \"Weather\": \"rain\" }", "rain")]
    [InlineData("{ \"DefaultsVersion\": 4, \"Weather\": \"clear\" }", "clear")]
    [InlineData("{ }", "cycle")]
    public void TheWeather_ChangesByItself_UnlessTheOwnerChoseOne(string file, string weather)
    {
        File.WriteAllText(Settings, file);
        Assert.Equal(weather, ServerConfigStore.Load(Settings).Weather);
        Assert.Equal(weather, ServerConfigStore.Load(Settings).Weather);
    }

    /// <summary>The 1 of before was nobody's wish, and the clock went as it goes with 12. From here on, 1 is a day of 24 hours.</summary>
    [Theory]
    [InlineData("{ \"DefaultsVersion\": 2, \"TimeScale\": 1 }", 12)]
    [InlineData("{ \"DefaultsVersion\": 2, \"TimeScale\": 30 }", 30)]
    [InlineData("{ \"DefaultsVersion\": 2, \"TimeScale\": 0 }", 0)]
    [InlineData("{ \"TimeScale\": 1 }", 12)]
    [InlineData("{ \"DefaultsVersion\": 3, \"TimeScale\": 1 }", 1)]
    [InlineData("{ }", 12)]
    public void TheDay_TakesAsLongAsItDid_AndWhatTheOwnerWritesLaterStays(string file, int scale)
    {
        Assert.Equal(12, new ServerConfig().TimeScale);
        File.WriteAllText(Settings, file);
        ServerConfig c = ServerConfigStore.Load(Settings);
        Assert.Equal(scale, c.TimeScale);
        c.TimeScale = 1;
        ServerConfigStore.Save(c, Settings);
        for (int start = 0; start < 2; start++) Assert.Equal(1, ServerConfigStore.Load(Settings).TimeScale);
    }

    [Theory]
    [InlineData("--mode roleplay", "roleplay", false)]
    [InlineData("--mode ROLEPLAY", "roleplay", false)]
    [InlineData("--mode nothing", "freeroam", true)]
    [InlineData("", "freeroam", true)]
    public void WithoutAWindow_TheModeIsAnOption_AndIfNobodySaysItTheLogDoes(string args, string mode, bool told)
    {
        int http = FreePort(tcp: true), udp = FreePort(tcp: false);
        var log = new List<string>();
        for (int start = 0; start < 2; start++)
        {
            using var host = new HeadlessServerHost(HeadlessServerHost.ParseArgs([.. (start == 0 ? args : "").Split(' ', StringSplitOptions.RemoveEmptyEntries), "--config", Settings, "--http-port", $"{http}", "--udp-port", $"{udp}"]));
            (host.Config.EnableMasterDirectory, host.Config.EnableLanDiscovery) = (false, false);
            lock (log) log.Clear();
            host.ApiHost.Log += line => { lock (log) log.Add(line); };
            host.Start(withBot: false);
            Assert.Equal(mode, host.Config.GameMode);
            Assert.Equal(mode == "roleplay", host.ApiHost.Resources.IsBase("scarlett-roleplay"));
            lock (log) Assert.Equal(told && start == 0, log.Any(l => l.Contains("/mode roleplay")));
        }
    }

    /// <summary>In a container the preset comes each time that it starts: it does not turn into roleplay a server that was already there, and the mode that is written wins.</summary>
    [Theory]
    [InlineData(null, "--preset rp-starter", "roleplay")]
    [InlineData(null, "--preset rp-starter --mode freeroam", "freeroam")]
    [InlineData(null, "--preset sandbox --mode roleplay", "roleplay")]
    [InlineData("freeroam", "--preset rp-starter", "freeroam")]
    [InlineData("roleplay", "--preset freeroam", "roleplay")]
    [InlineData("freeroam", "--preset rp-starter --mode roleplay", "roleplay")]
    public void APreset_DoesNotDecideTheMode_OfAServerThatWasThere(string? before, string args, string mode)
    {
        if (before is not null) File.WriteAllText(Settings, $"{{ \"DefaultsVersion\": 1, \"GameMode\": \"{before}\" }}");
        using var host = new HeadlessServerHost(HeadlessServerHost.ParseArgs([.. args.Split(' '), "--config", Settings]));
        Assert.Equal(mode, host.Config.GameMode);
        Assert.Equal(mode, host.ApiHost.WorldSync.GameMode);
        Assert.Equal(mode, ServerConfigStore.Load(Settings).GameMode);
        Assert.Equal(!args.Contains("rp-starter"), host.Config.FriendlyFire);  // the rest of the preset is there
    }

    [Fact]
    public void WhatAProgramWritesOff_IsRespected()
    {
        ServerConfigStore.Save(new ServerConfig { FullSync = false, EntityAuthority = "vehicles" }, Settings);
        ServerConfig c = ServerConfigStore.Load(Settings);
        Assert.Equal((false, "vehicles", true), (c.FullSync, c.EntityAuthority, c.ClientScripts));
    }

    [Fact]
    public async Task TheConsoleSaysItOnce_AndWhatTheOwnerTurnsOffStaysOff_AfterStartingAgain()
    {
        File.WriteAllText(Settings, AllOff);
        List<string> first = await StartAsync(host =>
        {
            Assert.True(host.UdpRelay!.Entities.Mode == EntityAuthorityMode.All && host.UdpRelay.Batching && host.UdpRelay.Recording);
            Assert.NotNull(host.ScriptWorld);
            foreach (string order in new[] { "/entities off", "/fullsync off", "/clientscripts off", "/netbatch off", "/livemenus off", "/anticheat off" })
                Assert.True(ConsoleCommandProcessor.TryExecute(order, host, _config!, Settings), order);
        });
        Assert.Single(first, l => l.Contains("This version starts with everything on") && l.Contains("/fullsync on"));
        List<string> second = await StartAsync(host =>
        {
            Assert.True(host.UdpRelay!.Entities.Mode == EntityAuthorityMode.Off && !host.UdpRelay.Batching && !host.UdpRelay.Recording);
            Assert.Null(host.ScriptWorld);
            AssertEverything(_config!, on: false);
        });
        Assert.DoesNotContain(second, l => l.Contains("everything on"));
    }

    private ServerConfig? _config;

    private async Task<List<string>> StartAsync(Action<ServerApiHost> check)
    {
        ServerConfig c = _config = ServerConfigStore.Load(Settings);
        (c.InfoPort, c.RelayPort) = (FreePort(tcp: true), FreePort(tcp: false));
        (c.EnableMasterDirectory, c.EnableLanDiscovery, c.AutoBackupEnabled) = (false, false, false);
        var log = new List<string>();
        using var host = new ServerApiHost(Settings);
        using var relay = new ScarlettUdpRelay();
        host.Log += line => { lock (log) log.Add(line); };
        host.AttachUdpRelay(relay);
        host.Start(c);
        relay.Start(c.RelayPort, host.WorldSync, _dir);
        check(host);
        await Task.Delay(100);
        lock (log) return [.. log];
    }

    [Fact]
    public async Task WhoeverEntersANewServer_GetsAllOfIt_WithoutWritingAnything()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "client_script 'c.lua'\nserver_script 's.lua'"), ("a/c.lua", "print('hi')"), ("a/s.lua", "print('up')"));
        var seen = new List<Snet2Tlv>();
        var c = new ScriptClient(srv, await srv.EnterAsync("p", "P")) { Other = seen.Add };
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "a"), "the resource did not arrive");
        await srv.EnterAsync("q", "Q", 5);
        await c.Until(() => seen.Any(t => t.Tag == (byte)Snet2Tag.EntityRules) && seen.Any(t => Text(t).Contains("\"liveMenus\":true")), "the registry or the menus did not arrive", timeoutMs: 8000);  // the state of the world goes out every 5 seconds
        await Say("up");
        Assert.Contains("batch=on", srv.Relay.FormatSnet2Stats());
        Assert.True(srv.Relay.Recording);
        Assert.True(srv.Host.WorldSync.GetSnapshot().TrafficDensity > 0);
    }

    // ---------------------------------------------------------------- server scripts in JavaScript, which worked before this

    private UdpTestServer Open(params (string Path, string Content)[] files) => new(prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });

    private string All() { lock (_log) return string.Join("\n", _log); }
    private async Task Say(string text)
    {
        for (int i = 0; i < 300 && !All().Contains(text); i++) await Task.Delay(15);
        Assert.True(All().Contains(text), $"'{text}' was not said:\n{All()}");
    }

    [Fact]
    public async Task JavaScriptOfTheServer_SharesEventsExportsAndFunctions_WithLua()
    {
        await using UdpTestServer srv = Open(
            ("lua/fxmanifest.lua", "server_script 's.lua'"), ("lua/s.lua", """
                exports("double", function(n) return n * 2 end)
                AddEventHandler("js:said", function(a, b) print("lua heard", a, b.deep[2]) end)
                RegisterCommand("ask", function()
                    print("js gives", exports.js:sum(20, 22), exports.js:nothing())
                    print("missing", pcall(function() return exports.js:missing() end))
                    TriggerEvent("lua:said", "hello", { 1, 2 })
                end)
                """),
            ("js/fxmanifest.lua", "server_script 's.js'\ndependency 'lua'"), ("js/s.js", """
                exports('sum', (a, b) => a + b);
                exports('nothing', () => {});
                on('lua:said', (a, list) => console.log('js heard ' + a + ' ' + list.length + ' source=' + source));
                onNet('order', (what) => { emitNet('answer', source, what + '!', GetPlayerName(source)); });
                on('closed', () => console.log('must not happen'));
                on('playerJoining', () => console.log('joining ' + GetPlayerName(source)));
                console.log('double ' + exports.lua.double(21));
                emit('js:said', 'one', { deep: [1, 'two'] });
                setTimeout(() => console.log('later ' + GetCurrentResourceName() + ' ' + GetNumPlayerIndices()), 100);
                """));
        await Say("[script:js] started");
        await Say("double 42");
        await Say("lua heard\tone\ttwo");
        await Say("later js 0");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "Ana");
        await Say("joining Ana");
        c.Emit("closed", new MpWriter().Array(0));
        c.Emit("order", new MpWriter().Array(1).Text("go"));
        await c.Until(() => c.Of(ScriptMessageKind.Event).Any(m => m.Name == "answer"), "JavaScript did not answer");
        Assert.Equal(ScriptClient.Show(new MpWriter().Array(2).Text("go!").Text("Ana").ToArray()), ScriptClient.Show(c.Of(ScriptMessageKind.Event).Single(m => m.Name == "answer").Data));
        Assert.True(ConsoleCommandProcessor.TryExecute("/ask", srv.Host, srv.Config));
        await Say("js gives\t42\tnil");
        await Say("missing\tfalse");
        await Say("js heard hello 2 source=");
        Assert.DoesNotContain("must not happen", All());

        // The page of the game sends its events by HTTP too: the same rules.
        string token = await srv.JoinAsync("p", "Ana");
        using HttpResponseMessage res = await srv.Http.PostAsJsonAsync("/api/events/trigger", new { sessionToken = token, eventName = "order", args = new object[] { "web" } });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        Assert.True(srv.Host.SetResourceRunning("js", false));
        Assert.True(ConsoleCommandProcessor.TryExecute("/ask", srv.Host, srv.Config));
        await Say("there is no export 'sum'");
    }

    [Fact]
    public async Task JavaScriptAndLua_InOneResource_InTheOrderOfTheManifest_AndToTheClientsToo()
    {
        await using UdpTestServer srv = Open(
            ("mix/fxmanifest.lua", "server_scripts { '1.js', '2.lua', '3.js' }\nclient_scripts { 'c.js', 'c.lua', 'c.ts' }\nserver_exports { 'InJs', 'InLua', 'Nowhere' }"),
            ("mix/1.js", "console.log('one'); function InJs(n) { return 'js ' + n; }"),
            ("mix/2.lua", "print('two') function InLua(n) return 'lua ' .. n end"),
            ("mix/3.js", "console.log('three'); RegisterCommand('jscmd', (from, args, raw) => console.log('command', from, args.join('+'), raw)); setTimeout(() => console.log(exports.mix.InLua(1), exports.mix.InJs(2)), 1);"),
            ("mix/c.js", "console.log('client')"), ("mix/c.lua", "print('client')"), ("mix/c.ts", "let a: number;"));
        await Say("lua 1 js 2");
        string all = All();
        Assert.True(all.IndexOf("] one", StringComparison.Ordinal) < all.IndexOf("] two", StringComparison.Ordinal) && all.IndexOf("] two", StringComparison.Ordinal) < all.IndexOf("] three", StringComparison.Ordinal), all);
        Assert.True(ConsoleCommandProcessor.TryExecute("/jscmd a b", srv.Host, srv.Config));
        await Say("command 0 a+b jscmd a b");
        Assert.Contains("c.ts: only Lua and JavaScript run on the client", All());
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "Ana");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "mix"), "the client was not told");
    }

    [Fact]
    public async Task JavaScript_ThatNeverEnds_OrFails_DoesNotStopTheOthers()
    {
        await using UdpTestServer srv = Open(
            ("bad/fxmanifest.lua", "server_script 's.js'"), ("bad/s.js", "setTimeout(() => { while (true) {} }, 50); on('x', () => { throw new Error('oops'); });"),
            ("good/fxmanifest.lua", "server_script 's.lua'"), ("good/s.lua", "RegisterCommand('ping', function() TriggerEvent('x') print('pong') end)"));
        await Task.Delay(400);
        Assert.True(ConsoleCommandProcessor.TryExecute("/ping", srv.Host, srv.Config));
        await Say("pong");
        await Say("oops");
    }
}
