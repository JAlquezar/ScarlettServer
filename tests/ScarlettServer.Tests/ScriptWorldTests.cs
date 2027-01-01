using System.IO;
using System.Net;
using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>Resources in the new engine, with the real server and players over the network.</summary>
public sealed class ScriptWorldTests
{
    private readonly List<string> _log = [];

    private UdpTestServer Open(params (string Path, string Content)[] files) => Open(null, files);

    private UdpTestServer Open(Action<ServerConfig>? configure, params (string Path, string Content)[] files)
    {
        // Written before it starts, or the hot reload would start them again in the middle of a test.
        return new UdpTestServer(configure, prepare: host =>
        {
            host.Log += line => { lock (_log) _log.Add(line); };
            foreach ((string path, string content) in files) Put(host, path, content);
        });
    }

    private static void Put(ServerApiHost host, string path, string content)
    {
        string full = Path.Combine(host.Resources.DirectoryPath, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private static bool Run(UdpTestServer srv, string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private string All() { lock (_log) return string.Join("\n", _log); }
    private async Task Say(string text) { for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15); Assert.True(Said(text), $"'{text}' was not said:\n{All()}"); }

    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nversion '1.2.0'\nauthor 'us'\nshared_script 'shared.lua'\nclient_script 'client.lua'\nserver_scripts { 'server.lua' }\nfiles { 'data/*.json', 'server.lua' }\n";

    [Fact]
    public async Task Off_NothingReachesTheClients_AndTheOldEngineRuns()
    {
        await using UdpTestServer srv = Open(c => c.ClientScripts = false,
            ("a/fxmanifest.lua", Manifest), ("a/shared.lua", ""), ("a/client.lua", ""), ("a/server.lua", "print('old engine', GetStateBagValue ~= nil)"));
        var c = new ScriptClient(srv, await srv.EnterAsync("p", "P"));
        await c.Quiet();
        Assert.Empty(c.Hellos);
        Assert.Null(srv.Host.ScriptWorld);
        Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync("/api/resources/blob/" + new string('a', 64))).StatusCode);
    }

    [Fact]
    public async Task Page_TravelsWithItsResource_AndNuiTurnsItOffWithPlayersInside()
    {
        await using UdpTestServer srv = Open(
            ("ui/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta5'\nui_page './html/index.html?theme=dark'\nfiles { 'html/app.js' }\nclient_script 'c.lua'\n"),
            ("ui/c.lua", ""), ("ui/html/index.html", "<p>page</p>"), ("ui/html/app.js", "1"), ("ui/html/secret.txt", "not declared"),
            ("only/fxmanifest.lua", "ui_page 'index.html'\n"), ("only/index.html", "<p>alone</p>"),
            ("far/fxmanifest.lua", "ui_page 'https://example.com/ui'\nclient_script 'c.lua'\n"), ("far/c.lua", ""));
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Count(m => m.Name is "ui" or "only" or "far") == 3, "the resources were not announced");
        byte[] Digest(string id) => c.Of(ScriptMessageKind.ResourceStart).First(m => m.Name == id).Data;

        Dictionary<string, string> ui = await c.DownloadAsync(Digest("ui"));
        Assert.Equal(["*", "c.lua", "html/app.js", "html/index.html"], ui.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("meta ui_page ./html/index.html?theme=dark", ui["*"].Split('\n'));
        Assert.Equal("<p>alone</p>", (await c.DownloadAsync(Digest("only")))["index.html"]);
        Assert.Contains("meta ui_page https://example.com/ui", (await c.DownloadAsync(Digest("far")))["*"].Split('\n'));

        string? Pages() => c.Of(ScriptMessageKind.Convar).LastOrDefault(m => m.Name == NuiOption.Convar)?.Text;
        await c.Until(() => Pages() == "on", "the pages are on from the start");
        foreach (string mode in new[] { "off", "window", "on" })
        {
            Assert.True(Run(srv, "/nui " + mode));
            await c.Until(() => Pages() == mode, "the change did not arrive: " + mode);
        }
        Run(srv, "/nui off");
        ScriptClient late = await ScriptClient.EnterAsync(srv, "q", "Q");
        await late.Until(() => late.Of(ScriptMessageKind.Convar).Any(m => m.Name == NuiOption.Convar && m.Text == "off"), "who enters later has to know it too");
    }

    [Fact]
    public async Task OtherResources_LendTheirFiles_AnswerByTheNamesTheyProvide_AndStayInTheirGroup()
    {
        await using UdpTestServer srv = Open(
            ("[lib]/lib/fxmanifest.lua", "provide 'old-lib'\nfiles { 'init.lua' }\nserver_scripts { 'server.lua' }\n"),
            ("[lib]/lib/init.lua", "lent = GetCurrentResourceName()"), ("[lib]/lib/server.lua", "exports('answer', function() return 42 end)"),
            ("use/fxmanifest.lua", "shared_script '@lib/init.lua'\nserver_script 'server.lua'\nclient_scripts { '@old-lib/init.lua', '@lib/server.lua', '@none/x.lua', 'client.lua' }\ndependencies { 'lib', 'absent' }\nserver_export 'hidden'\n"),
            ("use/server.lua", "print('lent to ' .. lent, exports['old-lib']:answer(), GetResourceState('old-lib'), GetNumResourceMetadata('use', 'client_script'), GetResourceMetadata('use', 'dependency', 1))"),
            ("use/client.lua", ""));
        await Say("lent to use\t42\tstarted\t4\tabsent");
        Assert.True(Said("it needs 'absent'"));
        Assert.True(Said("'lib' does not have it in its files"));  // a script of the server never goes out through another resource
        Assert.True(Said("there is no resource 'none'"));
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "use"), "it was not announced");
        Dictionary<string, string> files = await c.DownloadAsync(c.Of(ScriptMessageKind.ResourceStart).First(m => m.Name == "use").Data);
        Assert.Equal(["*", "@lib/init.lua", "@old-lib/init.lua", "client.lua"], files.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("hidden", files["*"]);
        Assert.Contains("meta scarlett_dialect fivem", files["*"].Split('\n'));
    }

    /// <summary>The same resource with the units of each dialect. selfcheck_scripts.cpp of ScarlettNet has the same numbers for the client.</summary>
    [Fact]
    public async Task Dialect_TheSameResourceGetsDegreesOrRadians_AndChangesWithoutStoppingTheServer()
    {
        const string script = """
            local ped = CreatePed(4, 0xE35F4C932B2E9C3F, 100.0, 200.0, 30.0, TURN)
            local car = CreateVehicle(0xE35F4C932B2E9C3F, 110.0, 200.0, 30.0, 270.0)
            print(('%s ped %.3f car %.3f'):format(NAME, GetEntityHeading(ped), GetEntityHeading(car)))
            """;
        await using UdpTestServer srv = Open(
            ("deg/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"), ("deg/s.lua", "NAME, TURN = 'deg', 90.0\n" + script),
            ("rad/fxmanifest.lua", "game 'gta6'\nserver_script 's.lua'\n"), ("rad/s.lua", "NAME, TURN = 'rad', math.pi / 2\n" + script));
        await Say("deg ped 90.000 car 270.000");
        await Say("rad ped 1.571 car 4.712");
        await Say("dialect fivem (game 'gta5')");  // it is said once the script has run, after what the script prints
        await Say("dialect gta6 (game 'gta6')");
        Assert.True(Run(srv, "/dialect deg gta6"));
        await Say("deg ped 2.035 car 4.712");  // its 90 are radians now, that come back inside one turn
    }

    [Fact]
    public async Task LoadScreen_IsAnnouncedAtOnce_AndItsFilesCanBeAskedForBeforeTheScriptsRun()
    {
        await using UdpTestServer srv = Open(c => c.ServerName = "Costa \"Ñandú\"",
            ("aaa/fxmanifest.lua", "server_script 's.lua'\n"), ("aaa/s.lua", ""),
            ("load/fxmanifest.lua", "loadscreen 'web/load.html'\nloadscreen_manual_shutdown 'yes'\nfiles { 'web/load.css' }\n"),
            ("load/web/load.html", "<p>loading</p>"), ("load/web/load.css", "p{}"),
            ("other/fxmanifest.lua", "loadscreen 'x.html'\nloadscreen_cursor 'yes'\n"), ("other/x.html", "x"));
        await Say("its loading screen is the one of the server");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "Ana", answers: false);
        await c.Until(() => c.Screens.Count == 1, "it was not announced");
        Snet2LoadScreen s = c.Screens[0];
        Assert.Equal(("load", true, false), (s.Resource, s.Manual, s.Cursor));
        System.Text.Json.JsonElement facts = System.Text.Json.JsonDocument.Parse(s.Facts).RootElement;
        Assert.Equal("Costa \"Ñandú\"", facts.GetProperty("server").GetProperty("hostname").GetString());
        Assert.Equal("Ana", facts.GetProperty("handover").GetProperty("name").GetString());
        Assert.True(facts.GetProperty("start").GetBoolean());
        Dictionary<string, string> files = await c.DownloadAsync(s.Digest);
        Assert.Equal(["*", "web/load.css", "web/load.html"], files.Keys.Order(StringComparer.Ordinal));

        // Without it, the next one that has a loading screen; and none at all with the pages off.
        Run(srv, "/resource stop load");
        await Say("[script:other] its loading screen");
        ScriptClient next = await ScriptClient.EnterAsync(srv, "q", "Q", answers: false);
        await next.Until(() => next.Screens.Any(x => x is { Resource: "other", Manual: false, Cursor: true }), "the other one takes its place");
        Run(srv, "/nui off");
        ScriptClient none = await ScriptClient.EnterAsync(srv, "r", "R", answers: false);
        await none.Quiet();
        Assert.Empty(none.Screens);
    }

    /// <summary>
    /// ESX writes its texts and settings in both lists. A pattern in files is not saying it, and a script of the client is. ox_lib lends files
    /// that are called shared.lua, and it also runs some of them in the server.
    /// </summary>
    [Fact]
    public void AFileOfBothSides_GoesToTheClient_OnlyWhenItIsAmongItsScripts()
    {
        ParsedResourceManifest m = ManifestParser.ParseFxManifestStatic("server_scripts { 'config.lua', 'server.lua' }\nclient_scripts { 'config.lua', 'client.lua' }\nfiles { 'server.lua', 'x.json' }", "a");
        Assert.Equal([true, false, true, true, false], new[] { "config.lua", "server.lua", "client.lua", "x.json", "y.json" }.Select(f => ManifestParser.IsForClient(m, f)));
        ParsedResourceManifest lib = new() { Id = "lib", ServerScripts = ["imports/hook/shared.lua", "imports/hook/server.lua", "shared.lua"], Files = ["imports/hook/shared.lua", "imports/hook/server.lua"] };
        Assert.Equal([true, false, false], new[] { "imports/hook/shared.lua", "imports/hook/server.lua", "shared.lua" }.Select(f => ManifestParser.IsForClient(lib, f)));
    }

    [Fact]
    public async Task Package_HasWhatTheClientNeeds_AndNeverAServerFile()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", Manifest), ("a/shared.lua", "Config = {}"), ("a/client.lua", "print('hi')"),
            ("a/server.lua", "SECRET = 1"), ("a/data/x.json", "{}"), ("a/notes.txt", "private"));
        foreach (string route in new[] { "/api/resources/file/a/", "/api/resources/download/a/" })
        {
            Assert.Equal(HttpStatusCode.OK, (await srv.Http.GetAsync(route + "client.lua")).StatusCode);
            foreach (string hidden in new[] { "server.lua", "notes.txt", "fxmanifest.lua", "data/../server.lua", ".\\server.lua", "SERVER.LUA" })
                Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync(route + Uri.EscapeDataString(hidden))).StatusCode);
        }

        Assert.True(Run(srv, "/clientscripts on"));
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "a"), "the resource was not announced");
        Dictionary<string, string> files = await c.DownloadAsync(c.Of(ScriptMessageKind.ResourceStart).First(m => m.Name == "a").Data);
        Assert.Equal(["*", "client.lua", "data/x.json", "shared.lua"], files.Keys.Order(StringComparer.Ordinal));
        string[] lines = files["*"].Split('\n');
        Assert.Equal(["scarlett-package 1", "id a", "version 1.2.0"], lines[..3]);
        Assert.StartsWith("script ", lines[3]);
        Assert.EndsWith(" shared.lua", lines[3]);
        Assert.EndsWith(" client.lua", lines[4]);
        Assert.Contains("meta author us", lines);
        Assert.DoesNotContain("SECRET", string.Concat(files.Values));
        Assert.True(Said("server.lua: it is a server file"), All());

        // A file that changed is not what was announced any more: better nothing than something else.
        string sha = lines.First(l => l.EndsWith("data/x.json")).Split(' ')[1];
        Put(srv.Host, "a/data/x.json", "{\"evil\":1}");
        Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync("/api/resources/blob/" + sha)).StatusCode);
    }

    [Fact]
    public async Task Events_GoBothWays_AndTheServerSaysWhoSentThem()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 'server.lua'"), ("a/server.lua", """
            RegisterNetEvent("ask", function(what) TriggerClientEvent("answer", source, GetPlayerName(source), what.n * 2, GetPlayerIdentifierByType(source, "license")) end)
            AddEventHandler("closed", function() print("must not happen") end)
            RegisterNetEvent("all", function() TriggerClientEvent("everybody", -1, ("x"):rep(5000)) end)
            AddEventHandler("playerJoining", function() print("joining " .. GetPlayerName(source)) end)
            AddEventHandler("playerDropped", function(why) print("dropped " .. source .. " " .. why) end)
            """));
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "Ana"), b = await ScriptClient.EnterAsync(srv, "pb", "Bea", x: 5);
        Assert.NotEqual(a.Number, b.Number);
        await Say("joining Bea");
        a.Emit("closed", new MpWriter().Array(0));
        a.Emit("ask", new MpWriter().Array(1).Map(1).Text("n").Int(21));
        await a.Until(() => a.Of(ScriptMessageKind.Event).Any(), "no answer");
        Assert.Equal(ScriptClient.Show(new MpWriter().Array(3).Text("Ana").Int(42).Text("license:pa").ToArray()), ScriptClient.Show(a.Of(ScriptMessageKind.Event).Single().Data));
        b.Emit("all", new MpWriter().Array(0));
        await b.Pump();
        await a.Until(() => a.Of(ScriptMessageKind.Event).Any(m => m.Name == "everybody" && m.Data.Length > 5000), "the long event did not arrive");
        await b.Until(() => b.Of(ScriptMessageKind.Event).Count() == 1, "it did not reach everybody");
        Assert.False(Said("must not happen"));

        // Rubbish and floods change nothing for the others.
        a.Send(new ScriptMessage(ScriptMessageKind.ClientEvent, "ask") { Data = [0xDD, 0xFF, 0xFF] });
        for (int i = 0; i < 300; i++) a.Emit("ask", new MpWriter().Array(1).Map(1).Text("n").Int(i));
        await a.Quiet();
        Assert.InRange(a.Of(ScriptMessageKind.Event).Count(), 2, 80);
        Assert.True(Said("Ana sends too much: 'ask'"), All());
        Assert.Single(_log.ToArray(), l => l.Contains("sends too much"));  // once, not three hundred times
        b.Emit("ask", new MpWriter().Array(1).Map(1).Text("n").Int(1));
        await b.Until(() => b.Of(ScriptMessageKind.Event).Count() == 2, "the server stopped answering");
        srv.Relay.DisconnectPlayer("pa", "test");
        await Say("dropped " + a.Number);
        await b.Until(() => b.Of(ScriptMessageKind.PlayerOut).Any(m => m.Number == a.Number), "the others were not told");
    }

    [Fact]
    public async Task WhereAPlayerIs_AndHow_IsKnownUntilTheLastMoment()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 's.lua'"), ("a/s.lua", """
            local function tell(what, who)
                local ped = GetPlayerPed(who)
                local at = GetEntityCoords(ped)
                print(("%s %s %.1f %.1f %.1f %.1f %d %d %d %d"):format(what, DoesEntityExist(ped), at.x, at.y, at.z, GetEntityHeading(ped), GetEntityHealth(ped), GetPedArmour(ped), GetSelectedPedWeapon(ped), GetPlayerRoutingBucket(who)))
            end
            RegisterCommand("tell", function(_, a) tell("now", tonumber(a[1])) end)
            AddEventHandler("playerDropped", function() tell("dropped", source) end)
            """));
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "Ana"), b = await ScriptClient.EnterAsync(srv, "pb", "Bea", x: 5);
        await a.Udp.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode(
            "pa", 1, 12.5, 34, 5, Math.PI / 2, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 1, 0xF0000001, 150, 40, 0, 0f, 0f, 0))));
        const string How = "12.5 34.0 5.0 90.0 150 40 -268435455 0";
        await UdpTestServer.WaitUntil(() => { Run(srv, $"/tell {a.Number}"); return Said("now true " + How); });
        // It is when a framework writes it in its database, and who comes back appears there.
        srv.Relay.DisconnectPlayer("pa", "test");
        await Say("dropped true " + How);
        Run(srv, $"/tell {a.Number}");
        await Say("now false 0.0 0.0 0.0 0.0 0 0 0 0");
        Assert.True(srv.Relay.FindPlayer("pb") is { X: 5 });
    }

    /// <summary>The resources that travel with the server.</summary>
    internal static (string, string)[] Shipped()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "resources", "scarlett-core"))) root = Path.GetDirectoryName(root)!;
        return Directory.GetFiles(Path.Combine(root, "resources"), "*", SearchOption.AllDirectories)
            .Select(f => (Path.GetRelativePath(Path.Combine(root, "resources"), f), File.ReadAllText(f))).ToArray();
    }

    [Fact]
    public async Task TheDemonstration_IsOffUntilAsked_AndDoesWhatItSays()
    {
        await using UdpTestServer srv = Open(Shipped());
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "Ana"), b = await ScriptClient.EnterAsync(srv, "pb", "Bea", x: 5);
        await a.Quiet(200);
        Assert.DoesNotContain(a.Of(ScriptMessageKind.ResourceStart), m => m.Name == "scarlett-demo");
        Run(srv, "/resource start scarlett-demo");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "scarlett-demo"), "it was not announced");
        async Task Order(ScriptClient c, string name) { c.Emit("demo:order", new MpWriter().Array(1).Text(name)); await c.Pump(); }
        bool Chat(ScriptClient c, string text) => c.Of(ScriptMessageKind.Event).Any(m => m.Name == "chat:addMessage" && Encoding.UTF8.GetString(m.Data).Contains(text));

        a.Emit("demo:ready", new MpWriter().Array(0));
        await a.Pump();
        await b.Until(() => Chat(b, "1 de 2 jugadores listos"), "nobody was told who is ready");
        await Order(a, "suma");
        await Order(b, "suma");
        await b.Until(() => b.State("global", "demo") == "02", "the shared number");
        await Order(a, "saludo");
        await b.Until(() => b.Of(ScriptMessageKind.Event).Any(m => m.Name == "demo:hello"), "the greeting");
        await Order(a, "nada");
        await a.Until(() => Chat(a, "Escribe /demo"), "an unknown order has no answer");
        await Order(a, "coche");
        await a.Until(() => Chat(a, "Sube antes a un coche"), "without a car it should say so");
        await Order(a, "datos");
        await a.Until(() => Chat(a, "La base de datos esta apagada"), "without the database it should say so");

        var mine = new EntityClient("pa") { CreateDelayMs = 30 };
        a.Other = t => mine.OnMessage(t, Environment.TickCount64);
        uint sequence = 0;
        uint Driven() => mine.Copies.Values.FirstOrDefault(c => c.Origin == Snet2EntityOrigin.Player)?.NetId ?? 0;
        a.Extra = () => [.. mine.Step(Environment.TickCount64), (Movement("pa", ++sequence, 0, car: Driven()), false)];
        Run(srv, "/entities vehicles");
        await a.Until(() => mine.Mode == EntityAuthorityMode.Vehicles, "the registry was not offered");
        mine.RequestSpawn(0x1234567890ABCDEF, 0, 0, 0, 0);
        await a.Until(() => mine.Owns(Driven()), "the player has no car");
        await a.Quiet(400);
        await Order(a, "coche");
        await b.Until(() => b.Of(ScriptMessageKind.Event).Any(m => m.Name == "demo:car"), "no car for everybody");
        Assert.Equal(2, srv.Relay.Entities.Count);
        uint made = srv.Relay.Entities.GetAll().Single(e => e.NetId != Driven()).NetId;
        await b.Until(() => b.State("entity:" + made, "owner") == "a3416e61", "the car does not say whose it is");
        ScriptClient late = await ScriptClient.EnterAsync(srv, "pc", "Eva");
        await late.Until(() => late.Screens.Any(x => x.Resource == "scarlett-demo" && x.Facts.Contains("Eva")), "who enters later sees no loading screen");
        Run(srv, "/resource stop scarlett-demo");
        await a.Until(() => srv.Relay.Entities.Count == 1, "the car stays without its resource");
        lock (_log) Assert.DoesNotContain(_log, l => l.Contains("[ERROR]") || l.Contains("with errors"));
    }

    [Fact]
    public async Task TheResourcesOfTheServer_AlsoStartInTheNewEngine()
    {
        await using UdpTestServer srv = Open(Shipped());
        Run(srv, "/clientscripts on");
        Assert.True(srv.Host.SetResourceRunning("scarlett-compat", true));
        await Say("[script:scarlett-core] [scarlett-core] CfxLua runtime active, spawn=vector3(1124.5, -1480.2, 4.2)");
        await Say("[script:scarlett-compat] started");
        lock (_log) Assert.DoesNotContain(_log, l => l.Contains("[ERROR]") || l.Contains("with errors"));
    }

    [Fact]
    public async Task Events_OfAClient_HaveASize_InEachOneAndInTotal()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 'server.lua'"), ("a/server.lua", """
            local seen = 0
            for _, name in ipairs({ 'a1', 'a2', 'a3', 'a4', 'a5', 'a6', 'a7', 'a8', 'a9' }) do
                RegisterNetEvent(name, function(text) seen = seen + 1 print('got', name, #text, seen) end)
            end
            """));
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "Ana");
        a.Emit("a1", new MpWriter().Array(1).Text(new string('x', 59_000)));
        await a.Until(() => Said("got\ta1\t59000\t1"), "an event under the limit was lost");
        a.Emit("a2", new MpWriter().Array(1).Text(new string('x', 62_000)));
        await a.Until(() => Said("'a2'"), "the event over the limit was not reported");
        // Each one is allowed, but not all of them at once.
        for (int i = 3; i <= 9; i++) a.Emit("a" + i, new MpWriter().Array(1).Text(new string('x', 59_000)));
        await a.Quiet(1500);
        Assert.False(Said("got\ta2"));
        Assert.False(Said("\t8"), All());
    }

    [Fact]
    public async Task State_IsShared_AndAClientOnlyWritesItsOwn()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 'server.lua'"), ("a/server.lua", """
            GlobalState.round = 3
            GlobalState:set("secret", 1, false)
            AddStateBagChangeHandler("job", "", function(bag, key, value) print("job", bag, value, Player(1).state.job) end)
            """));
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "A"), b = await ScriptClient.EnterAsync(srv, "pb", "B", x: 5);
        await a.Until(() => a.State("global", "round") == "03", "the state did not arrive");
        Assert.Null(a.State("global", "secret"));
        string mine = "player:" + a.Number;
        a.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, "job") { Data = [0xA3, (byte)'c', (byte)'o', (byte)'p'] });
        await a.Pump();
        await b.Until(() => b.State(mine, "job") == "a3636f70", "the others did not get it");
        await Say("job\t" + mine + "\tcop\tnil");
        foreach (string other in new[] { "global", "player:" + b.Number, "entity:3758096385", "x" })
            a.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, other, "round") { Data = [0x09] });
        for (int i = 0; i < 39; i++) a.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, "big" + i) { Data = [0xC5, 0x23, 0x28, .. new byte[9000]] });
        await a.Quiet();
        await b.Quiet(50);
        Assert.Equal("03", b.State("global", "round"));
        Assert.DoesNotContain(b.Of(ScriptMessageKind.BagSet), m => m.Name != "global" && m.Key != "job");
        srv.Relay.DisconnectPlayer("pa", "test");
        await b.Until(() => b.Of(ScriptMessageKind.BagDrop).Any(m => m.Name == mine), "the state of somebody who left stays");
    }

    [Fact]
    public async Task Commands_FromTheConsoleAndThePlayers_WithPermission()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 'server.lua'"), ("a/server.lua", """
            RegisterCommand("roll", function(source, args, raw) print("roll", source, args[1], #args, raw) end)
            RegisterCommand("nuke", function(source) print("nuke", source) end, true)
            """));
        Run(srv, "/clientscripts on");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "A");
        await Say("script:a] started");
        Assert.True(Run(srv, "/roll 6 'two words'"));
        await Say("roll\t0\t6\t2\troll 6 'two words'");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "roll 9"));
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "nuke"));
        await a.Quiet();
        await Say($"roll\t{a.Number}\t9");
        Assert.False(Said("nuke\t"));
        srv.Host.Ace.AddAce("identifier.pa", "command.nuke", true, persist: false);
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "/nuke"));
        await a.Quiet(100);
        await Say("nuke\t" + a.Number);
        Run(srv, "/nothing");
        await Say("Unknown command '/nothing'");
    }

    [Fact]
    public async Task Resources_StartAndStop_WithEverybodyInside()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", Manifest), ("a/shared.lua", ""), ("a/client.lua", "x = 1"), ("a/server.lua", "exports('n', function() return 5 end) RegisterCommand('gone', function() end)"),
            ("b/fxmanifest.lua", "dependency 'a'\nserver_script 's.lua'\nserver_export 'Declared'"), ("b/s.lua", """
                function Declared() return 7 end
                AddEventHandler("onResourceStop", function(name) print("stopping " .. name .. " " .. GetResourceState(name)) end)
                RegisterCommand("try", function() print("try", pcall(function() return exports.a:n() end)) print("mine", exports.b:Declared()) end)
                """));
        ScriptClient c = new(srv, await srv.EnterAsync("p", "P"));
        Run(srv, "/clientscripts on");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "a"), "a player who was already inside hears nothing");
        Assert.Single(c.Of(ScriptMessageKind.ResourceStart), m => m.Name == "a");
        await Say("script:b] started");
        Run(srv, "/try");
        await Say("try\ttrue\t5");
        await Say("mine\t7");
        Run(srv, "/resource stop a");
        await Say("stopping a started");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStop).Any(m => m.Name == "a"), "the client goes on with it");
        Assert.False(srv.Host.ScriptWorld!.HasCommand("gone"));
        Run(srv, "/try");
        await Say("there is no export 'n' in resource 'a'");

        c.Got.Clear();
        Put(srv.Host, "a/client.lua", "x = 2");
        Run(srv, "/resource start a");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(), "it does not start again");
        Assert.Equal("x = 2", (await c.DownloadAsync(c.Of(ScriptMessageKind.ResourceStart).Last().Data))["client.lua"]);

        // Off: the client is told, and the previous engine takes over.
        Run(srv, "/clientscripts off");
        await c.Until(() => !c.Hellos[^1].On, "the client does not know that it is off");
        Assert.Null(srv.Host.ScriptWorld);
        c.Got.Clear();
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "try"));
        await c.Quiet();
        Assert.Empty(c.Got);
        // And on again, with a new generation: nothing from before is mixed in.
        Run(srv, "/clientscripts on");
        await c.Until(() => c.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "a"), "it does not come back");
        Assert.Equal(3, c.Hellos.Select(h => h.Generation).Distinct().Count());
        Assert.Equal(ScriptMessageKind.Begin, c.Got[0].Kind);
    }

    [Fact]
    public async Task OldClient_StaysInTheGame_AndIsStillAPlayer()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 's.lua'"), ("a/s.lua", "RegisterCommand('who', function() TriggerClientEvent('x', -1) print('who', #GetPlayers(), GetPlayerName(1), GetEntityCoords(GetPlayerPed(1)).x) end)"));
        Run(srv, "/clientscripts on");
        ScriptClient old = await ScriptClient.EnterAsync(srv, "old", "Old", answers: false, x: 12);
        await Say("script:a] started");
        Run(srv, "/who");
        await Say("who\t1\tOld\t12.0");
        await old.Quiet();
        Assert.Empty(old.Got);
        Assert.Single(old.Hellos);
        Assert.True(srv.Relay.Snet2Transport!.TryGetSessionByPlayerId("old", out _));
    }

    /// <summary>Six threads that never end, one after another: whoever comes from outside does not wait for all of them.</summary>
    [Fact]
    public async Task AStuckResource_DoesNotKeepOutWhoComesIn()
    {
        await using UdpTestServer srv = Open(("slow/fxmanifest.lua", "server_script 's.lua'"), ("slow/s.lua", "for i = 1, 6 do CreateThread(function() while true do end end) end"));
        int Cuts() { lock (_log) return _log.Count(l => l.Contains("ran for too long")); }
        Run(srv, "/clientscripts on");
        await Say("ran for too long");
        Assert.InRange(await srv.Host.ScriptWorld!.Ask(Cuts), 1, 4);
        await Say("stopped: it blocked the server 5 times in a minute");
    }

    [Fact]
    public async Task Convars_Kvp_AndSlowResources()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 's.lua'"), ("a/s.lua", """
            SetConvarReplicated("shown", "1") SetConvar("hidden", "2")
            print("convars", GetConvar("shown", "x"), GetConvarInt("hidden", 0), GetConvar("other", "default"))
            SetResourceKvp("k:1", "v") SetResourceKvpInt("k:2", 5)
            local find, found = StartFindKvp("k:"), {}
            while true do local key = FindKvp(find) if not key then break end found[#found + 1] = key end
            EndFindKvp(find)
            print("kvp", GetResourceKvpString("k:1"), GetResourceKvpInt("k:2"), table.concat(found, ","), GetResourceKvpString("no"))
            print("file", LoadResourceFile("a", "s.lua") ~= nil, LoadResourceFile("a", "../../server-config.json"), LoadResourceFile("a", "C:/Windows/win.ini"))
            """),
            ("slow/fxmanifest.lua", "server_script 's.lua'"), ("slow/s.lua", "CreateThread(function() while true do pcall(function() while true do end end) Wait(0) end end) for i = 1, 6 do CreateThread(function() while true do end end) end"));
        Run(srv, "/clientscripts on");
        await Say("convars\t1\t2\tdefault");
        await Say("kvp\tv\t5\tk:1,k:2\tnil");
        await Say("file\ttrue\tnil\tnil");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Until(() => c.Of(ScriptMessageKind.Convar).Any(m => m.Name == "shown"), "the replicated one did not arrive");
        Assert.DoesNotContain(c.Of(ScriptMessageKind.Convar), m => m.Name == "hidden");
        await Say("stopped: it blocked the server 5 times in a minute");
        for (int i = 0; i < 100 && srv.Host.Resources.IsRunning("slow"); i++) await Task.Delay(20);
        Assert.False(srv.Host.Resources.IsRunning("slow"));
    }

    [Fact]
    public async Task ScriptVehicle_ReachesThePlayer_WhoTakesCareOfIt_AndLeavesWithItsResource()
    {
        await using UdpTestServer srv = Open(("a/fxmanifest.lua", "server_script 's.lua'"), ("a/s.lua", """
            RegisterCommand("make", function()
                car = CreateVehicle(0x1234567890ABCDEF, vector3(3.0, 0.0, 0.0), 90.0)
                Entity(car).state.plate = "HI"
                print("made", DoesEntityExist(car), GetEntityCoords(car).x, GetEntityHeading(car), GetEntityType(car), NetworkGetEntityOwner(car), #GetAllVehicles())
            end)
            RegisterCommand("who", function() print("owner", NetworkGetEntityOwner(car), Entity(car).state.plate) end)
            AddEventHandler("entityRemoved", function(id) print("removed", id == car, Entity(car).state.plate) end)
            RegisterCommand("bad", function() print("bad", pcall(CreateVehicle, GetHashKey("adder"), 0.0, 0.0, 0.0, 0.0)) end)
            """));
        Run(srv, "/clientscripts on");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await Say("[script:a] started");
        Run(srv, "/entities off");
        Run(srv, "/make");
        await Say("made\tfalse");  // the registry is off
        Run(srv, "/entities vehicles");
        Run(srv, "/bad");
        await Say("GetHashKey does not work here");
        Run(srv, "/make");
        await Say("made\ttrue\t3.0\t90.0\t2\t-1\t1");
        uint car = srv.Relay.Entities.GetAll().Single().NetId;

        var mine = new EntityClient("p") { CreateDelayMs = 30 };
        c.Other = t => mine.OnMessage(t, Environment.TickCount64);
        c.Extra = () => mine.Step(Environment.TickCount64);
        await c.Until(() => mine.Owns(car), "nobody takes care of the car");
        Assert.Equal((0x1234567890ABCDEFUL, Snet2EntityOrigin.Script), (mine.Copies[car].ModelHash, mine.Copies[car].Origin));
        Run(srv, "/who");
        await Say($"owner\t{c.Number}\tHI");
        Assert.Equal("a24849", c.State("entity:" + car, "plate"));
        // Who simulates it may write its state.
        c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, "entity:" + car, "plate") { Data = [0xA2, (byte)'O', (byte)'K'] });
        await c.Quiet(100);
        Run(srv, "/who");
        await Say($"owner\t{c.Number}\tOK");

        Run(srv, "/resource stop a");
        await c.Until(() => !mine.Copies.ContainsKey(car), "the car stays without its resource");
        await c.Until(() => c.Of(ScriptMessageKind.BagDrop).Any(m => m.Name == "entity:" + car), "and so does its state");
        Assert.Equal(0, srv.Relay.Entities.Count);
    }
}
