using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>Functions of FiveM and VI-MP that the resources of others call: the same names, with what this server can do behind them.</summary>
public sealed class CompatFunctionsTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private string All() { lock (_log) return string.Join("\n", _log); }
    private async Task Say(string text) { for (int i = 0; i < 400 && !Said(text); i++) await Task.Delay(15); Assert.True(Said(text), $"'{text}' was not said:\n{All()}"); }

    private UdpTestServer Open(params (string Path, string Content)[] files) => new(null, prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });
    private static (string, string) Manifest(string name, string more = "") => ($"{name}/fxmanifest.lua", $"fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'\n{more}\n");
    private static bool Run(UdpTestServer srv, string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
    private static MpWriter Args(int n) => new MpWriter().Array(n);

    /// <summary>The same pairs as selfcheck_scripts.cpp: the two sides have to agree on which model a name is.</summary>
    [Theory]
    [InlineData("prop_am_rub_litter_33a", 0x0000B9523A38520Dul)]
    [InlineData("PROP_AM_CARWASH_WAX_01A", 0x0002211C5409A72Aul)]
    [InlineData("prefab_am_sign_ramp2_b2_01e", 0x0004951B2498EF89ul)]
    [InlineData("player_story000_00", 0x6B13B6B43F959856ul)]
    [InlineData("", 0ul)]
    public void ModelKey_IsTheOneOfTheGame(string name, ulong key) => Assert.Equal(key, RageHashHelper.ModelKey(name));

    /// <summary>
    /// tools/compat crosses this list with what the resources of others call. After adding a function:
    /// SCARLETT_WRITE_LISTS=1 dotnet test --filter FunctionList
    /// </summary>
    [Fact]
    public async Task FunctionList_IsTheOneThatTheMatrixReads()
    {
        await using UdpTestServer srv = Open(Manifest("list"), ("list/s.lua", """
            local names = {}
            for name, value in next, _G do
                if type(value) == 'function' or (type(value) == 'table' and value ~= _G) then names[#names + 1] = name end
                if type(value) == 'table' and value ~= _G then for field, f in next, value do if type(f) == 'function' then names[#names + 1] = name .. '.' .. tostring(field) end end end
            end
            table.sort(names)
            for i = 1, #names, 40 do print('list', table.concat(names, ' ', i, math.min(#names, i + 39))) end
            """));
        await Say("[script:list] started");
        List<string> lines;
        lock (_log) lines = _log.Where(l => l.Contains("] list\t")).Select(l => l[(l.IndexOf("list\t", StringComparison.Ordinal) + 5)..]).ToList();
        string[] all = [.. lines.SelectMany(l => l.Split(' ')).Concat(srv.Host.ScriptWorld!.FunctionNames).Distinct().Order(StringComparer.Ordinal)];
        static bool Own(string name) => name.StartsWith("Scarlett", StringComparison.Ordinal);  // no resource of others calls them
        string text = string.Join('\n', all.Where(n => !Own(n))) + "\n", own = string.Join('\n', all.Where(Own)) + "\n";
        string repo = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(repo, "docs", "compat"))) repo = Path.GetDirectoryName(repo)!;
        string file = Path.Combine(repo, "docs", "compat", "functions-server.txt");
        if (Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1") await File.WriteAllTextAsync(file, text);
        Assert.Equal((await File.ReadAllTextAsync(file)).ReplaceLineEndings("\n"), text);
        string ownFile = Path.Combine(repo, "docs", "compat", "functions-own-server.txt");
        if (Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1") await File.WriteAllTextAsync(ownFile, own);
        Assert.Equal((await File.ReadAllTextAsync(ownFile)).ReplaceLineEndings("\n"), own);
        // The ones that answer and do nothing go apart: they are not offered.
        string idle = string.Join('\n', ScriptWorld.IdleNames.OrderBy(i => i.Name, StringComparer.Ordinal).Select(i => $"{i.Name}: {i.Why}")) + "\n", idleFile = Path.Combine(repo, "docs", "compat", "functions-idle-server.txt");
        if (Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1") await File.WriteAllTextAsync(idleFile, idle);
        Assert.Equal((await File.ReadAllTextAsync(idleFile)).ReplaceLineEndings("\n"), idle);
        List<string> silent = [.. ScriptWorld.IdleNames.Select(i => i.Name)];
        Assert.Empty(silent.Intersect(srv.Host.ScriptWorld!.FunctionNames));
        Assert.Equal(silent.Count, silent.Distinct().Count());
    }

    /// <summary>The same bytes are in selfcheck_scripts.cpp of ScarlettLauncher ("fivem: an order of the server").</summary>
    [Fact]
    public async Task AnOrderOnSomebody_GoesToTheirComputer_AndWhatDoesNothingSaysSo()
    {
        await using UdpTestServer srv = Open(Manifest("orders"), ("orders/s.lua", """
            RegisterCommand('move', function(_, a)
                local ped = GetPlayerPed(a[1])
                SetEntityCoords(ped, 1.5, 2.0, 3.0, false, false, false, true)
                TaskWarpPedIntoVehicle(ped, 77, -1)
                print('idle', CreateObjectNoOffset(77, 1), #GetAllObjects(), CreateObject(1, 2, 3, 4), TaskPlayAnimAdvanced(ped, 'a', 'b'))
                CreateObjectNoOffset(77, 1)
                print('online', GetPlayerTimeOnline(a[1]) >= 0, GetPlayerTimeOnline(99))
            end)
            """));
        await Say("[script:orders] started");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        List<string> Orders(ScriptClient c) => c.Of(ScriptMessageKind.Event).Where(m => m.Name == ScriptWorld.OrderEvent).Select(m => ScriptClient.Show(m.Data)).ToList();
        Run(srv, $"/move {a.Number}");
        await a.Until(() => Orders(a).Count == 2, "two orders");
        string who = ScriptClient.Show(new MpWriter().Array(2).Int(0).Int(a.Number).ToArray());
        Assert.Equal([ScriptClient.Show(OrderVector.Coords(a.Number)), ScriptClient.Show(OrderVector.Warp(a.Number))], Orders(a));
        Assert.Contains(who, Orders(a)[0]);
        Assert.Empty(Orders(b));
        await Say("idle\t0\t0\t0");
        await Say("online\ttrue\t0");
        lock (_log) Assert.Single(_log, l => l.Contains("CreateObjectNoOffset does nothing here"));
        Assert.Equal("99af536574456e74697479436f6f726473920003cb3ff8000000000000cb4000000000000000cb4008000000000000c2c2c2c3", Convert.ToHexString(OrderVector.Coords(3)).ToLowerInvariant());
        Assert.Equal("94b65461736b57617270506564496e746f56656869636c6592000392014dff", Convert.ToHexString(OrderVector.Warp(3)).ToLowerInvariant());
    }

    [Fact]
    public async Task TakingWeaponsAway_IsDoneByTheComputerOfThatPlayer()
    {
        await using UdpTestServer srv = Open(Manifest("search"), ("search/s.lua", """
            RegisterCommand('search', function(_, a)
                RemoveWeaponFromPed(GetPlayerPed(a[1]), `WEAPON_PISTOL`)
                RemoveAllPedWeapons(GetPlayerPed(a[1]), true)
            end)
            """));
        await Say("[script:search] started");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        List<string> Orders(ScriptClient c) => c.Of(ScriptMessageKind.Event).Where(m => m.Name == ScriptWorld.OrderEvent).Select(m => ScriptClient.Show(m.Data)).ToList();
        Run(srv, $"/search {a.Number}");
        await a.Until(() => Orders(a).Count == 2, "two orders");
        Assert.Contains(Convert.ToHexString("RemoveWeaponFromPed"u8).ToLowerInvariant(), Orders(a)[0]);
        Assert.Equal(ScriptClient.Show(new MpWriter().Array(3).Text("RemoveAllPedWeapons").Array(2).Int(0).Int(a.Number).Bool(true).ToArray()), Orders(a)[1]);
        Assert.Empty(Orders(b));
    }

    [Fact]
    public async Task TheClockOfTheServer_IsReadAsInTheGame()
    {
        await using UdpTestServer srv = Open(Manifest("hour"), ("hour/s.lua", """
            RegisterCommand('hour', function()
                local year, month, day, hour, minute, second = GetLocalTime()
                local now = os.date('*t')
                print('cloud', math.abs(GetCloudTimeAsInt() - os.time()) <= 2, math.type(GetCloudTimeAsInt()), math.abs(GetVimpServerTime() // 1000 - os.time()) <= 2)
                print('local', year == now.year, month == now.month, day == now.day, hour == now.hour, second ~= nil)
                print('clock', GetClockHours(), GetClockMinutes(), GetClockSeconds() < 60)
                print('timer', GetGameTimer() > 0, math.type(GetGameTimer()))
            end)
            """));
        await Say("[script:hour] started");
        srv.Host.WorldSync.SetEnvironment("clear", 21, 34, 0);
        Run(srv, "/hour");
        await Say("cloud\ttrue\tinteger\ttrue");
        await Say("local\ttrue\ttrue\ttrue\ttrue\ttrue");
        await Say("clock\t21\t34\ttrue");
        await Say("timer\ttrue\tinteger");
    }

    private static class OrderVector
    {
        private static MpWriter On(string name, int count, int number) => new MpWriter().Array(count + 1).Text(name).Array(2).Int(0).Int(number);
        public static byte[] Coords(int number) => On("SetEntityCoords", 8, number).Number(1.5).Number(2).Number(3).Bool(false).Bool(false).Bool(false).Bool(true).ToArray();
        public static byte[] Warp(int number) => On("TaskWarpPedIntoVehicle", 3, number).Array(2).Int(1).Int(77).Int(-1).ToArray();
    }

    [Fact]
    public async Task Callbacks_AnswerInBothDirections_AndSayWhyWhenTheyDoNot()
    {
        await using UdpTestServer srv = Open(Manifest("cb"), ("cb/s.lua", """
            RegisterServerCallback('double', function(who, n) Wait(20) return n * 2, nil, who end)
            RegisterServerCallback('bad', function() error('on purpose') end)
            AddEventHandler('ask', function(what, who, ...)
                local r = table.pack(TriggerClientCallbackAwait(what, who, ...))
                print('answer', r.n, table.unpack(r, 1, r.n))
            end)
            RegisterCommand('ask', function(_, a) TriggerEvent('ask', { name = a[1], timeout = tonumber(a[3]), cooldown = tonumber(a[4]) }, a[2], 'hello') end)
            print('twice', pcall(RegisterServerCallback, 'double', print))
            print('everybody', pcall(TriggerClientCallback, 'x', -1, print))
            """));
        const string ask = "__scarlett_ask:cb", reply = "__scarlett_reply:cb";
        await Say("'double' is already registered");
        await Say("argument 2 must be the number of one player");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        List<string> Replies(ScriptClient c) => c.Of(ScriptMessageKind.Event).Where(m => m.Name == reply).Select(m => ScriptClient.Show(m.Data)).ToList();
        string Reply(int ticket, params object?[] values)
        {
            MpWriter w = Args(values.Length + 1).Int(ticket);
            foreach (object? v in values) { if (v is int n) w.Int(n); else w.Text((string?)v); }
            return ScriptClient.Show(w.ToArray());
        }

        // From the client: with the number that the server gives it, and a nil in the middle.
        a.Emit(ask, Args(3).Text("double").Int(7).Int(21));
        await a.Until(() => Replies(a).Contains(Reply(7, "ok", 42, null, a.Number)), "the answer");
        a.Emit(ask, Args(2).Text("none").Int(8));
        await a.Until(() => Replies(a).Contains(Reply(8, "not_found")), "one that does not exist");
        a.Emit(ask, Args(2).Text("bad").Int(9));
        await a.Until(() => Replies(a).Contains(Reply(9, "handler_error")), "one that fails");
        await Say("on purpose");
        Assert.DoesNotContain(Replies(a), r => r.Contains(Convert.ToHexString(Encoding.UTF8.GetBytes("purpose")).ToLowerInvariant()));  // the details stay here

        // From the server. Only the one that was asked may answer.
        int Ticket(ScriptClient c) { var r = new MpReader(c.Of(ScriptMessageKind.Event).Last(m => m.Name == ask).Data); r.ReadArrayHeader(); r.ReadRaw(); return (int)r.ReadInt(); }
        Run(srv, $"/ask mode {a.Number}");
        await a.Until(() => a.Of(ScriptMessageKind.Event).Any(m => m.Name == ask), "the question");
        b.Emit(reply, Args(3).Int(Ticket(a)).Text("ok").Text("forged"));
        await b.Quiet(200);
        a.Emit(reply, Args(4).Int(Ticket(a)).Text("ok").Text("compact").Raw(MpWriter.Nil));
        await a.Until(() => Said("answer\t2\tcompact\tnil"), "the answer of the client");
        Assert.False(Said("forged"));

        Run(srv, $"/ask slow {a.Number} 100 60000");
        await a.Until(() => Said("answer\t2\tnil\ttimeout"), "nobody answers");
        Run(srv, $"/ask slow {a.Number} 100 60000");
        await a.Until(() => Said("answer\t2\tnil\tcooldown"), "again too soon");
        Run(srv, "/ask mode 999");
        await a.Until(() => Said("answer\t2\tnil\tdisconnected"), "somebody who is not here");
    }

    [Fact]
    public async Task Colshapes_SeeWhoEntersAndLeaves_AndAnswerAtOnce()
    {
        await using UdpTestServer srv = Open(Manifest("zones"), ("zones/s.lua", """
            local ball = CreateColshapeSphere(vector3(100.0, 0.0, 0.0), 20.0)
            local box = CreateColshapeRectangle(0.0, 0.0, 0.0, 4.0, 20.0, 90.0)
            local area = CreateColshapePolygon(-5.0, 5.0, { 0, 0, 10, 0, 10, 10, 0, 10 })
            local pipe = CreateColshapeCylinder(0.0, 0.0, 10.0, 5.0, 4.0)
            SetColshapeEntityType(box, 11, false)
            SetColshapeEntityType(area, 11, false)
            for _, name in ipairs({ 'onColshapeEnter', 'onColshapeExit' }) do
                AddEventHandler(name, function(entity, shape) print(name, shape == ball, entity == GetPlayerPed(GetPlayers()[1])) end)
            end
            print('box', IsPointInsideColshape(box, 9.0, 0.0, 0.0), IsPointInsideColshape(box, 0.0, 9.0, 0.0))
            print('area', IsPointInsideColshape(area, 5, 5, 0), IsPointInsideColshape(area, 5, 5, 6), IsPointInsideColshape(area, 11, 5, 0))
            print('pipe', IsPointInsideColshape(pipe, vector3(1, 1, 12)), IsPointInsideColshape(pipe, 1, 1, 13))
            print('data', IsColshapeSphere(ball), GetColshapeSphereData(ball))
            print('other', IsColshapeCircle(ball), GetColshapeCircleData(ball), GetColshapePolygonData(area))
            print('types', IsColshapeEntityTypeSet(box, 11), IsColshapeEntityTypeSet(box, 0))
            print('none', pcall(CreateColshapeSphere, 1, 2, 'x', 3))
            RegisterCommand('near', function() print('near', #GetEntitiesInRadius(vector3(100, 0, 0), 20.0, 1), #GetEntitiesInRadius(100, 0, 0, 20.0, 2), #GetGamePool('CPed'), #GetGamePool('CVehicle')) end)
            RegisterCommand('gone', function() DeleteColshape(ball) print('gone', DoesColshapeExist(ball)) end)
            """));
        await Say("box\ttrue\tfalse");  // with 90 degrees its length goes along x
        await Say("area\ttrue\tfalse\tfalse");
        await Say("pipe\ttrue\tfalse");
        await Say("data\ttrue\ttrue\t100.0\t0.0\t0.0\t20.0");
        await Say("other\tfalse\tfalse\ttrue\t-5.0\t5.0");
        await Say("types\tfalse\ttrue");
        await Say("argument 3 must be a number");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await a.Quiet(400);
        Assert.False(Said("onColshapeEnter"));
        await a.Udp.SendTextAsync(Sync("a", 95));
        await a.Until(() => Said("onColshapeEnter\ttrue\ttrue"), "it entered");
        Run(srv, "/near");
        await Say("near\t1\t0\t1\t0");
        await a.Udp.SendTextAsync(Sync("a", 60));
        await a.Until(() => Said("onColshapeExit\ttrue\ttrue"), "it left");
        Run(srv, "/gone");
        await Say("gone\tfalse");
        Assert.Equal(1, _log.Count(l => l.Contains("onColshapeEnter")));
    }

    [Fact]
    public async Task Web_AResourceAnswersAndAsks_AndItsPageCannotReadTheOneOfTheServer()
    {
        await using UdpTestServer srv = Open(Manifest("site"), ("site/s.lua", """
            SetHttpHandler(function(req, res)
                if req.path == '/fail' then error('broken page') end
                req.setDataHandler(function(body)
                    res.writeHead(201, { ['Content-Type'] = 'text/html', ['X-Test'] = 'yes', ['Set-Cookie'] = 'a=b', ['Content-Security-Policy'] = 'none' })
                    res.write(req.method .. ' ' .. req.path .. ' ')
                    CreateThread(function() Wait(20) res.send(body .. ' ' .. tostring(req.headers['X-Ask'])) end)
                end)
            end)
            RegisterCommand('call', function(_, a)
                local status, body, headers, problem = PerformHttpRequestAwait(a[1], a[2] or 'GET', 'data', { ['X-Ask'] = 7 })
                print('web', status, body, headers['X-Test'], problem)
            end)
            """));
        await Say("[script:site] started");
        using var ask = new HttpRequestMessage(HttpMethod.Post, "/Site/Some/Path?q=1") { Content = new StringContent("body") };
        ask.Headers.Add("X-Ask", "hi");
        using HttpResponseMessage page = await srv.Http.SendAsync(ask);
        Assert.Equal(201, (int)page.StatusCode);
        Assert.Equal("POST /Some/Path?q=1 body hi", await page.Content.ReadAsStringAsync());
        Assert.StartsWith("sandbox", page.Headers.GetValues("Content-Security-Policy").Single());
        Assert.DoesNotContain("allow-same-origin", page.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(page.Headers.Contains("Set-Cookie"));

        Assert.Equal(HttpStatusCode.InternalServerError, (await srv.Http.GetAsync("/site/fail")).StatusCode);
        await Say("broken page");
        Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync("/other/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await srv.Http.GetAsync("/api/info")).StatusCode);

        Run(srv, $"/call \"http://localhost:{srv.Config.InfoPort}/site/x\" POST");
        await Say("web\t201\tPOST /x data 7\tyes\tnil");
        Run(srv, $"/call \"http://localhost:{srv.Config.InfoPort}/none/x\"");
        await Say("HTTP 404: ");
        Run(srv, "/call \"file:///c:/windows/win.ini\"");
        await Say("web\t0\tnil\tnil\tthe address must begin with http://");

        Run(srv, "/web off");
        Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync("/site/x")).StatusCode);
        Run(srv, $"/call \"http://localhost:{srv.Config.InfoPort}/site/x\"");
        await Say("web\t0\tnil\tnil\tthe owner of the server turned the web of the resources off");
        Run(srv, "/web on");
        Assert.Equal(201, (int)(await srv.Http.GetAsync("/site/x")).StatusCode);
    }

    [Fact]
    public async Task Files_AreOnlyWrittenInside_AndDoNotStartTheResourceAgain()
    {
        await using UdpTestServer srv = Open(Manifest("saver"), ("saver/s.lua", """
            local me = GetCurrentResourceName()
            print('path', GetResourcePath(me):find('/saver$') ~= nil, GetResourcePath('none'))
            RegisterCommand('save', function()
                print('saved', SaveResourceFile(me, 'data/new/list.json', '{"a":1}xx', 7), LoadResourceFile(me, 'data/new/list.json'))
                for _, bad in ipairs({ '../out.txt', 'c:/out.txt', '', 'a/../../out.txt' }) do print('bad', SaveResourceFile(me, bad, 'x', -1)) end
                print('other', SaveResourceFile('target', 'x.txt', 'x'))
            end)
            """), Manifest("target"), ("target/s.lua", ""));
        await Say("path\ttrue\tnil");
        await Say("[script:target] started");
        Run(srv, "/save");
        await Say("saved\ttrue\t{\"a\":1}");
        await Say("other\tfalse");
        await Say("add_ace resource.saver files.target allow");
        Assert.Equal(4, _log.Count(l => l.Contains("bad\tfalse")));
        Assert.False(File.Exists(Path.Combine(srv.Host.Resources.DirectoryPath, "out.txt")));
        await Task.Delay(1200);
        Assert.Equal(1, _log.Count(l => l.Contains("[script:saver] started")));
        Run(srv, "/add_ace resource.saver files.target allow");
        Run(srv, "/save");
        await Say("other\ttrue");
    }

    [Fact]
    public async Task Settings_TellWhoWatchesThem_AndTheConsoleHidesTheSecrets()
    {
        await using UdpTestServer srv = Open(Manifest("watch"), ("watch/s.lua", """
            SetConvar('w_speed', '1.5') SetConvar('w_on', 'true') SetConvar('w_api_key', 'sk-12345')
            print('read', GetConvarFloat('w_speed', 2.0), GetConvarFloat('w_none', 2.5), GetConvarBool('w_on', false), GetConvarBool('w_none', true), GetConvarBool('w_none', false))
            local all = AddConvarChangeListener('w_*', function(name) print('changed', name, GetConvar(name, '')) end)
            RegisterConsoleListener(function(channel, line) if line:find('marker') then SetConvar('w_seen', line:match('marker.*')) print('heard marker') end end)
            RegisterCommand('go', function() SetConvar('w_speed', '3') SetConvar('other', '1') Wait(50) RemoveConvarChangeListener(all) SetConvar('w_on', 'false') end)
            RegisterCommand('mark', function() print('marker sk-12345') end)
            RegisterCommand('seen', function() print('seen', GetConvar('w_seen', ''), GetConsoleBuffer():find('sk%-12345') == nil) end)
            """));
        await Say("read\t1.5\t2.5\ttrue\ttrue\tfalse");
        await Say("[script:watch] started");  // its orders exist from here on
        Run(srv, "/go");
        await Say("changed\tw_speed\t3");
        await Task.Delay(200);
        Assert.False(Said("changed\tother"));
        Assert.False(Said("changed\tw_on"));
        Run(srv, "/mark");
        await Say("heard marker");
        await Task.Delay(200);
        Assert.Equal(1, _log.Count(l => l.Contains("heard marker")));  // what it prints while it listens does not come back
        Run(srv, "/seen");
        await Say("seen\tmarker ***\ttrue");
    }

    [Fact]
    public async Task Players_CommandsBansVoiceAndPlates()
    {
        await using UdpTestServer srv = Open(Manifest("staff"), ("staff/s.lua", """
            RegisterCommand('hello', function(who, args) print('hello', who, args[1]) end)
            RegisterCommand('secret', function(who) print('secret', who) end, true)
            RegisterCommand('all', function()
                local p = GetPlayers()[1]
                print('ran', ExecutePlayerCommand(p, '/hello you'), ExecutePlayerCommand(p, 'secret'), ExecutePlayerCommand(p, 'none'))
                print('commands', #GetResourceCommands('staff'), GetResourceCommands('staff')[1].name, #GetResourceCommands('none'))
                print('player', GetPlayerEP(p), GetPlayerLastMsg(p) < 60000, GetPlayerGuid(p) == GetPlayerIdentifierByType(p, 'license'), IsPedInAnyVehicle(GetPlayerPed(p)), IsPedAPlayer(GetPlayerPed(p)))
                MumbleSetPlayerMuted(p, true) print('voice', MumbleIsPlayerMuted(p)) MumbleSetPlayerMuted(p, false) print('voice', MumbleIsPlayerMuted(p))
                print('jump', VimpAllowTeleport(p, 5000), VimpAllowTeleport(p, 0))
                print('chat', VimpModeratePlayerChat(0, p, true), VimpModeratePlayerChat(0, 999, true))
                Player(p).state:set('key', 1, true)
                print('bags', GetStateBagKeys('player:' .. p)[1], StateBagHasKey('player:' .. p, 'key'), StateBagHasKey('player:' .. p, 'no'), GetPlayerFromStateBagName('player:' .. p) == tonumber(p), GetPlayerFromStateBagName('player:999'))
                print('names', GetGameName(), IsVimp(), IsScarlett(), GetNumPlayerTokens(p), ProfilerIsRecording())
            end)
            RegisterCommand('out', function() TempBanPlayer(GetPlayers()[1], 'go away') end)
            """));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        Run(srv, "/all");
        await a.Until(() => Said("names\tfivem\tfalse\ttrue\t0\tfalse"), "all of them:\n" + All());
        Assert.True(Said($"hello\t{a.Number}\tyou"));
        Assert.True(Said("ran\ttrue\ttrue\tfalse"));  // it exists, so it answers, but it does not run
        Assert.False(Said($"secret\t{a.Number}"));
        Assert.True(Said("commands\t4\tall\t0"));
        Assert.True(Said("player\t127.0.0.1\ttrue\ttrue\tfalse\ttrue"));
        Assert.True(Said("voice\ttrue"));
        Assert.True(Said("voice\tfalse"));
        Assert.True(Said("jump\ttrue\tfalse\tthe time must be"));
        Assert.True(Said("chat\ttrue\tfalse\tthere is no such player"));
        Assert.True(Said("bags\tkey\ttrue\tfalse\ttrue\t0"));
        Run(srv, "/out");
        await WaitUntil(() => srv.Host.Moderation.FindActiveBan("a", null) is not null);
        BanRecord ban = srv.Host.Moderation.FindActiveBan("a", null)!;
        Assert.Contains("go away", ban.Reason);
        Assert.InRange((ban.ExpiresUtc!.Value - DateTimeOffset.UtcNow).TotalMinutes, 9, 10.1);
    }

    [Fact]
    public async Task Vehicles_PlatesSeatsAndInstances()
    {
        await using UdpTestServer srv = Open(Manifest("cars"), ("cars/s.lua", """
            local car
            RegisterCommand('make', function()
                car = CreateVehicle(0x1234567890ABCDEF, vector3(3.0, 0.0, 0.0), 90.0)
                print('plate', GetVehicleNumberPlateText(car), SetVehicleNumberPlateText(car, 'SCARLETT99'), GetVehicleNumberPlateText(car), SetVehicleNumberPlateText(1, 'x'))
                print('there', NetworkDoesNetworkIdExist(car), NetworkDoesNetworkIdExist(1), GetPedInVehicleSeat(car, -1), GetEntityRotation(car).z)
                print('around', #GetEntitiesInRadius(0, 0, 0, 10.0, 2), #GetEntitiesInRadius(0, 0, 0, 10.0, 2, 0, { 0x1234567890ABCDEF }), #GetEntitiesInRadius(0, 0, 0, 10.0, 2, 0, { 5 }))
                SetEntityRoutingBucket(car, 3) print('bucket', GetEntityRoutingBucket(car)) SetEntityRoutingBucket(car, 0)
                print('car ' .. car)
            end)
            RegisterCommand('keys', function()
                local who = tonumber(GetPlayers()[1])
                print('keys', ScarlettHasVehicleKey(car, who), ScarlettGiveVehicleKey(car, who), ScarlettHasVehicleKey(car, who), ScarlettLockVehicle(car, true), ScarlettLockVehicle(1, true), GetVehicleDoorLockStatus(car))
                SetTimeout(200, function()
                    ScarlettTakeVehicleKey(car, who) ScarlettLockVehicle(car, false)
                    print('opens', ScarlettHasVehicleKey(car, who), GetVehicleDoorLockStatus(car), GetVehicleFuelLevel(car))
                end)
            end)
            RegisterCommand('plate', function() print('now', GetVehicleNumberPlateText(car)) end)
            RegisterCommand('end', function() DeleteVehicle(car) print('left', DoesEntityExist(car)) end)
            """));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        Run(srv, "/make");
        await Say("plate\tnil\ttrue\tSCARLETT\tfalse");
        await Say("there\ttrue\tfalse\t0\t90.0");
        await Say("around\t1\t1\t0");
        await Say("bucket\t3");
        await a.Until(() => a.Of(ScriptMessageKind.BagSet).Any(m => m.Key == ScriptWorld.PlateKey), "the players know the plate");
        Run(srv, "/keys");
        await Say("keys\tfalse\ttrue\ttrue\ttrue\tfalse\t2");
        byte[] shut = new MpWriter().Map(2).Text("closed").Bool(true).Text("keys").Array(1).Int(a.Number).ToArray();
        await a.Until(() => a.Of(ScriptMessageKind.BagSet).Any(m => m.Key == ScriptWorld.LockKey && m.Data.AsSpan().SequenceEqual(shut)), "the players know who has the keys");
        await Say("opens\tfalse\t1\t100.0");
        Run(srv, "/end");
        await Say("left\tfalse");
    }

    [Fact]
    public void VoiceLines_ReachByChannelByListeningAndByName()
    {
        static VoiceRoute Route(int channel, int[] listens, int[] channels, int[] players)
        {
            MpWriter w = Args(4).Int(channel);
            foreach (int[] set in new[] { listens, channels, players }) { w.Array(set.Length); foreach (int n in set) w.Int(n); }
            return VoiceRoute.Read(w.ToArray())!;
        }
        VoiceRoute none = Route(0, [], [], []);
        Assert.False(none.Reaches(2, none));  // channel 0 is not one
        Assert.True(Route(5, [], [], []).Reaches(2, Route(5, [], [], [])));
        Assert.True(Route(5, [], [], []).Reaches(2, Route(0, [5], [], [])));
        Assert.False(Route(0, [5], [], []).Reaches(2, Route(5, [], [], [])));  // listening is not speaking
        Assert.True(Route(0, [], [7], []).Reaches(2, Route(7, [], [], [])));
        Assert.True(Route(0, [], [7], []).Reaches(2, Route(0, [7], [], [])));
        Assert.False(Route(0, [], [7], []).Reaches(2, null));
        Assert.True(Route(0, [], [], [2]).Reaches(2, null));
        Assert.False(Route(0, [], [], [2]).Reaches(3, null));
        Assert.Null(VoiceRoute.Read([0x91, 0x01]));
        Assert.Null(VoiceRoute.Read([0x94, 0x01, 0xDD, 0xFF, 0xFF, 0xFF, 0xFF]));
    }

    [Fact]
    public async Task Voice_OfARadioArrivesFarAway_AndOnlyToItsChannel()
    {
        await using UdpTestServer srv = Open(Manifest("radio"), ("radio/s.lua", ""));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea", x: 3000), c = await ScriptClient.EnterAsync(srv, "c", "Caz", x: 3000);
        int heardB = 0, heardC = 0;
        b.Other += t => { if (t.Tag == (byte)Snet2Tag.VoiceOpusFrame) heardB++; };
        c.Other += t => { if (t.Tag == (byte)Snet2Tag.VoiceOpusFrame) heardC++; };
        uint sequence = 0;
        async Task Speak(Func<bool> until, string why)
        {
            long end = Environment.TickCount64 + 4000;
            while (!until())
            {
                Assert.True(Environment.TickCount64 < end, why);
                await a.Udp.SendAsync([(new Snet2Tlv((byte)Snet2Tag.VoiceOpusFrame, Snet2NodeCodecs.EncodeVoiceFrame(new Snet2VoiceFrame("a", ++sequence, 0, 1, [1, 2, 3]))), false)]);
                await b.Pump(); await c.Pump(); await a.Pump();
                await Task.Delay(30);
            }
        }
        await Speak(() => sequence >= 8, "speaking");
        Assert.Equal((0, 0), (heardB, heardC));
        static MpWriter Line(int channel, int target) { MpWriter w = Args(4).Int(channel).Array(0).Array(target > 0 ? 1 : 0); if (target > 0) w.Int(target); return w.Array(0); }
        b.Emit(VoiceRoute.Event, Line(9, 0));
        a.Emit(VoiceRoute.Event, Line(0, 9));
        await Speak(() => heardB > 2, "the one of the channel hears it");
        Assert.Equal(0, heardC);
    }
}
