using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The resources that come with the server: on by default, replaceable, and each one with what it does.</summary>
public sealed class BaseResourcesTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private async Task Say(string text)
    {
        for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15);
        lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join("\n", _log)}");
    }

    private UdpTestServer Open(params (string Path, string Content)[] files) => new(c => c.BaseResources = "", prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = path == "server.cfg" ? Path.Combine(host.BaseDirectory, path) : Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });

    private static void Do(UdpTestServer srv, string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config), line);
    private static string? Hud(ScriptClient c) => c.Of(ScriptMessageKind.Convar).LastOrDefault(m => m.Name == ScriptWorld.HudConvar)?.Text;
    private static IEnumerable<string> Lines(ScriptClient c) => c.Of(ScriptMessageKind.Event).Where(m => m.Name is "chat:addMessage" or "scarlett:notify").Select(m => Encoding.UTF8.GetString(m.Data));
    private static bool Heard(ScriptClient c, string text) => Lines(c).Any(l => l.Contains(text));
    private static void Type(ScriptClient c, string command) => c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: command));
    private static void Chat(ScriptClient c, string text) => c.Send(new ScriptMessage(ScriptMessageKind.ClientEvent, ScarlettUdpRelay.ChatEvent) { Data = new MpWriter().Array(1).Text(text).ToArray() });

    /// <summary>The lines that the game draws arrive outside the script channel.</summary>
    private static List<string> Drawn(ScriptClient c)
    {
        var lines = new List<string>();
        c.Other += t => { string text = UdpTestServer.Text(t); if (text.StartsWith("CHAT:", StringComparison.Ordinal)) lines.Add(text); };
        return lines;
    }

    /// <summary>The server tells the scripts who killed whom, and the one who died is shown who did it. Nobody has to report it.</summary>
    [Fact]
    public async Task WhoeverIsKilled_IsShownWhoDidIt()
    {
        await using UdpTestServer srv = Open(("own/fxmanifest.lua", "fx_version 'cerulean'\ngame 'common'\nserver_script 's.lua'"),
            ("own/s.lua", "AddEventHandler('scarlett:playerKilled', function(victim, killer) print('died', victim, killer) end)"));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        await b.Until(() => b.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "killcam"), "killcam does not reach the player");
        async Task Live(int health) { await b.Udp.SendTextAsync(Sync("b", 5, health: health)); await b.Quiet(150); }
        await Live(200);
        await Live(0);
        await Say($"died\t{b.Number}\tnil");
        Assert.DoesNotContain(b.Of(ScriptMessageKind.Event), m => m.Name == "killcam:show");
        await Live(200);
        await a.Udp.SendTextAsync("HIT:a|b|0x1|200");
        await a.Quiet(150);
        await Live(0);
        await Say($"died\t{b.Number}\t{a.Number}");
        await b.Until(() => b.Of(ScriptMessageKind.Event).Any(m => m.Name == "killcam:show"), "is not shown who did it");
        Assert.DoesNotContain(a.Of(ScriptMessageKind.Event), m => m.Name == "killcam:show");
    }

    /// <summary>The phone needs nothing: any server has it, it reaches the player whole, and one order turns it off.</summary>
    [Fact]
    public async Task ThePhone_IsInEveryServer()
    {
        await using UdpTestServer srv = Open();
        Assert.True(srv.Host.Resources.IsBase("scarlett-phone"));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "scarlett-phone"), "the phone does not reach the player");
        foreach (string file in new[] { "client.lua", "config.lua", "texts.lua", "html/index.html", "html/app.js", "html/style.css" })
            Assert.NotNull(srv.Host.Resources.ResolveResourceFile("scarlett-phone", file));
        Do(srv, "/base scarlett-phone off");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStop).Any(m => m.Name == "scarlett-phone"), "it does not go");
    }

    /// <summary>Any server has a loading screen. The one that its owner installs takes the place of ours, whatever the order in which they start.</summary>
    [Fact]
    public async Task TheLoadingScreen_IsInEveryServer_AndGivesWayToAnother()
    {
        await using UdpTestServer srv = Open(("mine/fxmanifest.lua", "loadscreen 'x.html'\n"), ("mine/x.html", "x"));
        async Task Sees(string who, string? screen)
        {
            ScriptClient c = await ScriptClient.EnterAsync(srv, who, who, answers: false);
            if (screen is not null) await c.Until(() => c.Screens.Any(s => s.Resource == screen), $"{who} does not see {screen}");
            else await c.Quiet();
            Assert.All(c.Screens, s => Assert.Equal(screen, s.Resource));
            if (screen != "scarlett-loadscreen") return;
            Assert.False(c.Screens[0].Manual || c.Screens[0].Cursor);
            Dictionary<string, string> files = await c.DownloadAsync(c.Screens[0].Digest);
            Assert.Equal(["*", "config.js", "html/app.js", "html/dusk.webp", "html/index.html", "html/kit.woff2", "html/logo.webp", "html/night.webp", "html/style.css"], files.Keys.Order(StringComparer.Ordinal));
        }
        await Sees("a", "mine");
        Do(srv, "/resource stop mine");
        await Say("[script:scarlett-loadscreen] its loading screen is the one of the server");
        await Sees("b", "scarlett-loadscreen");
        Do(srv, "/base scarlett-loadscreen off");
        await Say("[script:scarlett-loadscreen] stopped");
        await Sees("c", null);
        Do(srv, "/base scarlett-loadscreen on");
        Do(srv, "/resource start mine");
        await Say("[script:mine] its loading screen is the one of the server");
        await Sees("d", "mine");
    }

    [Fact]
    public async Task TheLoadingScreen_IsNotTheOneOfAFramework_UnlessTheOwnerSaysSo()
    {
        const string Page = "loadscreen 'x.html'\nloadscreen_manual_shutdown 'yes'\n";
        await using UdpTestServer srv = Open(("[bazaar]/qbcore/qb-loading/fxmanifest.lua", Page), ("[bazaar]/qbcore/qb-loading/x.html", "x"),
            ("esx_loadingscreen/fxmanifest.lua", Page), ("esx_loadingscreen/x.html", "x"));
        async Task Sees(string who, string screen, bool manual)
        {
            ScriptClient c = await ScriptClient.EnterAsync(srv, who, who, answers: false);
            await c.Until(() => c.Screens.Count > 0, $"{who} sees no loading screen");
            Assert.All(c.Screens, s => Assert.Equal((screen, manual), (s.Resource, s.Manual)));
        }
        Assert.True(srv.Host.Resources.IsRunning("qb-loading") && srv.Host.Resources.IsRunning("esx_loadingscreen"));
        await Sees("a", "scarlett-loadscreen", false);
        Do(srv, "/setr scarlett_loadscreen qb-loading");
        await Say("[script:qb-loading] its loading screen is the one of the server");
        await Sees("b", "qb-loading", true);
        Do(srv, "/setr scarlett_loadscreen auto");
        await Say("[script:scarlett-loadscreen] its loading screen is the one of the server");
        await Sees("c", "scarlett-loadscreen", false);
        Do(srv, "/base scarlett-loadscreen off");
        await Say("[script:scarlett-loadscreen] stopped");
        ScriptClient d = await ScriptClient.EnterAsync(srv, "d", "d", answers: false);
        await d.Until(() => d.Screens.Any(s => s.Resource is "qb-loading" or "esx_loadingscreen"), "without ours, the one of the framework");
    }

    /// <summary>The guides say "setr scarlett_chat native". In the console of the panel what is not an order is said to the players.</summary>
    [Fact]
    public async Task ASettingIsAnOrder_AlsoWithoutTheSlash_AndAResourceStartsAgain()
    {
        await using UdpTestServer srv = Open();
        bool Is(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, srv.Host.ConfigFilePath);
        Assert.True(Is("setr scarlett_chat native") && Is("SET scarlett_needs off") && Is("setr esx:locale \"en\"") && Is("setr scarlett_phone_game"));
        foreach ((string setting, string value) in new[] { ("scarlett_chat", "native"), ("scarlett_needs", "off"), ("esx:locale", "en") })
            Assert.StartsWith($"\"{value}\"", srv.Host.SettingShown(setting));
        foreach (string said in new[] { "set up the event at the pier", "setr", "settings: ask me", "hello, set_ is odd" }) Assert.False(Is(said), said);

        lock (_log) _log.Clear();
        Assert.True(Is("/resource restart admin"));
        await Say("[script:admin] started");
        await Say("Restarted resource 'admin'");
        Assert.True(srv.Host.Resources.IsRunning("admin"));
    }

    [Fact]
    public async Task AllOfThemRun_AndDecideWhatTheGameDraws()
    {
        const string All = "chat,playernames,playerblips,voice,-shop";
        await using UdpTestServer srv = Open();
        foreach (string name in BaseResources.Names) Assert.True(srv.Host.Resources.IsRunning(name) != BaseResources.IsRoleplay(name), name);  // that one goes with the mode
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await a.Until(() => Hud(a) == All, "the parts of the game");
        Assert.False(Said("WARN] [script:"));
        Assert.False(Said("ERROR] [script:"));

        foreach (string part in ScriptWorld.HudParts.Where(p => p != "playerlist"))  // the list has a page of its own
        {
            string without = string.Join(',', All.Split(',').Where(p => p != part));
            Do(srv, $"/base {part} off");
            await a.Until(() => Hud(a) == without, $"without {part}");
            Do(srv, $"/base {part} on");
            await a.Until(() => Hud(a) == All, $"with {part} again");
        }
        // Without on or off nothing changes: "/base roleplay" was read as turning all of them off.
        foreach (string line in new[] { "/base roleplay", "/base admin of", "/base nothing" }) Do(srv, line);
        await a.Quiet();
        Assert.True(srv.Host.Resources.IsRunning("chat") && srv.Host.Resources.IsRunning("admin") && Hud(a) == All);
        Do(srv, "/base off");
        await a.Until(() => Hud(a) == string.Join(',', ScriptWorld.HudParts) && !srv.Host.Resources.IsRunning("chat"), "without resources the game draws everything, as before");
        Do(srv, "/base on");
        await a.Until(() => srv.Host.Resources.IsRunning("chat"), "and with them again");
    }

    /// <summary>/radio: one is in the channel that they ask for, and nobody gets in the ones of the resources by writing its number.</summary>
    [Fact]
    public async Task TheRadio_HasChannels()
    {
        await using UdpTestServer srv = Open();
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        string? Last() => a.Of(ScriptMessageKind.Event).LastOrDefault(m => m.Name == "voice:radio") is { Name.Length: > 0 } m ? OfficialScript.Words(m.Data) : null;
        async Task Writes(string line, string answer, int channel)
        {
            Type(a, line);
            await a.Until(() => Last() == answer, $"{line}: {Last()}");
            Assert.Equal(channel, srv.Relay.RadioOf("a").Talks);
        }
        await Writes("radio", "in|1", 1);
        await Writes("radio 25", "in|25", 25);
        await Writes("radio 911", "how|899", 25);
        await Writes("radio off", "off|0", 0);
        await Writes("radio x", "how|899", 0);
        srv.Relay.SetRadio("a", 911);
        await Writes("radio", "work|911", 911);

        // And how loud each one is: the server only says who it is.
        ScriptClient b = await ScriptClient.EnterAsync(srv, "b", "Bea Sol", x: 900), d = await ScriptClient.EnterAsync(srv, "d", "Beatriz", x: 900);
        string? Volume() => a.Of(ScriptMessageKind.Event).LastOrDefault(m => m.Name == "voice:volume") is { Name.Length: > 0 } m ? OfficialScript.Words(m.Data) : null;
        foreach ((string line, string answer) in new[] { ("volume bea sol 40", "set|Bea Sol|2|40"), ("volume beatriz", "set|Beatriz|3|"), ("volume bea 10", "several|bea"), ("volume 3 150", "set|Beatriz|3|150"), ("volume zoe 1", "nobody|zoe"), ("volume", "how") })
        {
            Type(a, line);
            await a.Until(() => Volume()?.StartsWith(answer, StringComparison.Ordinal) == true, $"{line}: {Volume()}");
        }
        Do(srv, "/base voice off");
        await a.Until(() => !srv.Host.Resources.IsRunning("voice"), "without the resource");
        Assert.False(Said("ERROR] [script:"));
    }

    [Fact]
    public async Task OneOfTheOwner_TakesThePlace()
    {
        await using UdpTestServer srv = Open(
            ("mychat/fxmanifest.lua", "game 'gta5'\nprovide 'chat'\nui_page 'i.html'\nfile 'i.html'\nclient_script 'c.lua'\n"), ("mychat/i.html", "<html></html>"), ("mychat/c.lua", ""),
            ("playernames/fxmanifest.lua", "game 'gta5'\nclient_script 'c.lua'\n"), ("playernames/c.lua", ""),
            ("playerlist/fxmanifest.lua", "game 'gta5'\n"),
            ("pma-voice/fxmanifest.lua", "game 'gta5'\nprovide 'voice'\nclient_script 'c.lua'\n"), ("pma-voice/c.lua", ""));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        // The chat with a page and the names with a script draw their own. The list says nothing, so the one of the game stays.
        await a.Until(() => Hud(a) == "playerlist,playerblips,voice,-shop", $"the parts of the game: {Hud(a)}");
        Assert.False(srv.Host.Resources.IsBase("chat"));
    }

    [Fact]
    public async Task Chat_GoesThroughTheScripts_AndComesBackToWhoeverWrote()
    {
        await using UdpTestServer srv = Open(("rules/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"), ("rules/s.lua", """
            AddEventHandler('chatMessage', function(player, name, text)
                print('heard', player, name, text)
                if text:find('badword') then CancelEvent() end
                if text == '/old' then CancelEvent() exports.chat:addMessage(player, { args = { 'the old way' } }) end
            end)
            RegisterCommand('open', function() end, false)
            RegisterCommand('closed', function() end, true)
            RegisterCommand('hush', function(_, args) print('muted', SetPlayerChatMuted(1, args[1] == 'on')) end, true)
            """));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        Snet2UdpClient old = await srv.EnterAsync("old", "Old", 3);
        List<string> atA = Drawn(a), atB = Drawn(b);
        Chat(a, "hello | there");
        await a.Until(() => atA.Contains("CHAT:Ana|hello   there"), "whoever writes sees it when it comes back");
        await b.Until(() => atB.Contains("CHAT:Ana|hello   there"), "and the others too");
        await Say("heard\t1\tAna\thello   there");
        Chat(a, "a badword");
        await a.Pump();
        await Say("heard\t1\tAna\ta badword");
        await old.SendTextAsync("CHAT:x|from an old game");
        await b.Until(() => atB.Contains("CHAT:Old|from an old game"), "the games of before are heard");
        await b.Quiet();
        Assert.Single(atB, l => l.StartsWith("CHAT:Ana", StringComparison.Ordinal));
        Assert.DoesNotContain("CHAT:Old|from an old game", await CollectText(old, 200));  // it drew its own line when it was written

        Do(srv, "/hush on");
        await Say("muted\ttrue");
        Chat(a, "nobody hears this");
        await a.Pump();
        await b.Quiet();
        Assert.Single(atB, l => l.StartsWith("CHAT:Ana", StringComparison.Ordinal));
        Do(srv, "/hush off");

        I18n.Apply("es");
        Type(a, "nothing here");
        await a.Until(() => Heard(a, "/nothing"), $"an unknown command is answered: {string.Concat(Lines(a))}");
        Type(a, "old");
        await a.Until(() => Heard(a, "the old way"), "and the commands that only the chat knows work");

        // Without the resource, nobody has a chat.
        Do(srv, "/base chat off");
        await a.Until(() => Hud(a) == "playernames,playerblips,voice,-shop", "no chat");
        await Task.Delay(1100);
        Chat(a, "into the void");
        await a.Pump();
        await b.Quiet();
        Assert.DoesNotContain(atB, l => l.Contains("void"));
    }

    [Fact]
    public async Task Chat_TellsEachOneItsCommands()
    {
        await using UdpTestServer srv = Open(("x/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"), ("x/s.lua", "RegisterCommand('openone', function() end, false) RegisterCommand('closedone', function() end, true)"));
        srv.Host.Access.SetRole("boss", "admin");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), boss = await ScriptClient.EnterAsync(srv, "boss", "Boss");
        string Told(ScriptClient c) => string.Concat(c.Of(ScriptMessageKind.Event).Where(m => m.Name == "chat:addSuggestions").Select(m => Encoding.UTF8.GetString(m.Data)));
        a.Emit("chat:init", new MpWriter().Array(0));
        boss.Emit("chat:init", new MpWriter().Array(0));
        await a.Until(() => Told(a).Contains("/openone"), "the commands of anybody");
        await boss.Until(() => Told(boss).Contains("/closedone") && Told(boss).Contains("/kick"), "the ones of an admin");
        Assert.DoesNotContain("/closedone", Told(a));
        Assert.DoesNotContain("/kick", Told(a));
    }

    /// <summary>What a player is told of each order: its name and the bytes of its help and of what goes after it.</summary>
    private static Dictionary<string, string> Orders(ScriptClient c)
    {
        var all = new Dictionary<string, string>();
        foreach (ScriptMessage m in c.Of(ScriptMessageKind.Event).Where(m => m.Name == "chat:addSuggestions"))
        {
            var r = new MpReader(m.Data);
            r.ReadArrayHeader();
            for (int n = r.ReadArrayHeader(); n > 0; n--)
            {
                string name = "", about = "";
                Assert.True(r.TryReadMapHeader(out int parts));
                for (int k = parts; k > 0; k--)
                    if (r.ReadString() == "name") name = r.ReadString(); else about += ScriptClient.Show(r.ReadRaw().ToArray());
                all[name] = about;
            }
        }
        return all;
    }

    private static string Text(string text) => ScriptClient.Show(new MpWriter().Text(text).ToArray());

    [Fact]
    public async Task Chat_ExplainsTheOrders_ToWhoMayUseThem()
    {
        await using UdpTestServer srv = Open(("x/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"), ("x/s.lua", """
            RegisterCommand('house', function() end, false)
            RegisterCommand('bare', function() end, false)
            exports.chat:describe('/house buy', { en = 'Buys', es = 'Compra' }, { { name = 'number', type = 'number', min = 1 } })
            exports.chat:describe('house SELL', 'Sells')
            exports.chat:describe('house burn', 'Burns', nil, 'house.burn')
            exports.chat:describe('house SELL', 'Sells it')
            exports.chat:describe('nobody-has-this', 'x')
            """));
        srv.Host.Access.SetRole("boss", "admin");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), boss = await ScriptClient.EnterAsync(srv, "boss", "Boss");
        a.Emit("chat:init", new MpWriter().Array(0));
        boss.Emit("chat:init", new MpWriter().Array(0));
        await a.Until(() => Orders(a).ContainsKey("/house buy"), "the forms of an order");
        await boss.Until(() => Orders(boss).GetValueOrDefault("/kick", "").Contains(Text("jugador")), "the ones of the server, with what goes after them");
        Dictionary<string, string> mine = Orders(a);
        Assert.Contains(Text("Compra"), mine["/house buy"]);
        Assert.Contains(Text("number"), mine["/house buy"]);
        Assert.Contains(Text("Sells it"), mine["/house SELL"]);
        Assert.Contains("/bare", mine.Keys);
        foreach (string none in new[] { "/house", "/house burn", "/nobody-has-this", "/kick", "/players" }) Assert.DoesNotContain(none, mine.Keys);

        // What stops is forgotten, by the server and by whoever knew it.
        Do(srv, "/resource stop x");
        await a.Until(() => Encoding.UTF8.GetString([.. a.Of(ScriptMessageKind.Event).Where(m => m.Name == "chat:removeSuggestion").SelectMany(m => m.Data)]) is var gone
            && gone.Contains("/house buy") && gone.Contains("/house SELL") && gone.Contains("/bare"), "the orders of what stopped");

        // The chat starts again, and everybody tells it their orders again.
        int before = boss.Of(ScriptMessageKind.Event).Count(m => m.Name == "chat:addSuggestions");
        Do(srv, "/resource restart chat");
        await boss.Until(() => boss.Of(ScriptMessageKind.Event).Where(m => m.Name == "chat:addSuggestions").Skip(before).Any(m => ScriptClient.Show(m.Data).Contains(Text("jugador"))), "after it starts again");
    }

    /// <summary>Whoever adds an order to one of our resources has to say what it does, in the two languages.</summary>
    [Fact]
    public async Task EveryOrderOfOurResources_IsExplained_InTheThreeLanguages()
    {
        string bazaar = Path.Combine(OfficialScript.Repo, "bazaar");
        (string, string)[] files = [.. Directory.EnumerateDirectories(bazaar).Where(d => File.Exists(Path.Combine(d, "orders.lua")))
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)).Where(f => f.EndsWith(".lua", StringComparison.Ordinal) || f.EndsWith(".html", StringComparison.Ordinal))
            .Select(f => (Path.GetRelativePath(bazaar, f).Replace('\\', '/'), File.ReadAllText(f)))];
        await using UdpTestServer srv = Open(files);
        srv.Host.Access.SetRole("boss", "admin");
        ScriptClient boss = await ScriptClient.EnterAsync(srv, "boss", "Boss");
        boss.Emit("chat:init", new MpWriter().Array(0));
        await boss.Until(() => new[] { "/garage buy", "/group invite", "/race delete", "/lab start", "/team", "/unmute" }.All(Orders(boss).ContainsKey), "the orders of all of them");
        foreach ((string name, string about) in Orders(boss)) Assert.True(new[] { "en", "es", "pt" }.All(l => about.Contains(Text(l))), $"{name} is not explained in the three languages");
    }

    [Fact]
    public void Pvp_PassiveIsNotAWayOut()
    {
        long now = 1000;
        var pvp = new PvpService(() => now);
        Assert.True(pvp.MayHurt("a", "b"));
        pvp.Order("b", "passive");
        Assert.False(pvp.MayHurt("a", "b"));
        Assert.False(pvp.MayHurt("b", "a"));
        pvp.Order("b", "/pvp");
        Assert.False(pvp.MayHurt("a", "b"));  // it takes a while to come back
        now += (long)PvpService.ToComeBack.TotalMilliseconds;
        Assert.True(pvp.MayHurt("a", "b"));

        pvp.Hurt("a");
        pvp.Order("a", "passive on");
        Assert.True(pvp.MayHurt("a", "b"));
        now += (long)PvpService.AfterHurting.TotalMilliseconds - 1;
        pvp.Order("a", "passive on");
        Assert.True(pvp.MayHurt("a", "b"));
        now += 1;
        pvp.Order("a", "passive status");
        Assert.True(pvp.MayHurt("a", "b"));
        pvp.Order("a", "passive on");
        Assert.False(pvp.MayHurt("a", "b"));

        // A safe place: nobody hurts from there, and nobody escapes there from a fight of their own.
        pvp = new PvpService(() => now);
        pvp.SetSafe("b", true);
        Assert.False(pvp.MayHurt("a", "b"));
        Assert.False(pvp.MayHurt("b", "a"));
        pvp.Hurt("b");
        Assert.True(pvp.MayHurt("a", "b"));
        Assert.False(pvp.MayHurt("b", "a"));
        now += (long)PvpService.AfterHurting.TotalMilliseconds;
        Assert.False(pvp.MayHurt("a", "b"));
        pvp.SetSafe("b", false);
        Assert.True(pvp.MayHurt("a", "b"));

        pvp = new PvpService(() => now) { Rule = PvpRule.OptIn };
        Assert.False(pvp.MayHurt("a", "b"));
        pvp.SetPassive("a", false);
        Assert.False(pvp.MayHurt("a", "b"));
        pvp.SetPassive("b", false);
        Assert.True(pvp.MayHurt("a", "b"));

        pvp.Rule = PvpRule.Teams;
        Assert.True(pvp.MayHurt("a", "b"));  // without a team, nobody is a friend
        pvp.Order("a", "team 3");
        Assert.True(pvp.MayHurt("a", "b"));
        pvp.Order("b", "team 3");
        Assert.False(pvp.MayHurt("a", "b"));
        pvp.Order("b", "team 99");
        Assert.Equal(3, pvp.TeamOf("b"));
        pvp.Rule = PvpRule.Off;
        pvp.SetTeam("b", 0);
        Assert.False(pvp.MayHurt("a", "b"));
        foreach (string text in new[] { "on", "opt-in", "teams", "off" }) Assert.Equal(text, PvpService.NameOf(PvpService.Parse(text)!.Value));
        Assert.Null(PvpService.Parse("sometimes"));
    }

    [Fact]
    public async Task Pvp_TheServerStopsTheHits()
    {
        await using UdpTestServer srv = Open(("server.cfg", "set vimp_pvp opt-in\n"));
        Assert.Equal(PvpRule.OptIn, srv.Host.Pvp.Rule);
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea", x: 2);
        int hits = 0;
        b.Other = t => { if (UdpTestServer.Text(t).StartsWith("HIT:", StringComparison.Ordinal)) hits++; };
        async Task<int> Hit() { hits = 0; await a.Udp.SendTextAsync("HIT:a|b|0x1|20"); await b.Quiet(250); return hits; }
        Assert.Equal(0, await Hit());
        Do(srv, "/pvp on");
        Assert.Equal("on", srv.Config.Pvp);
        Assert.Equal(1, await Hit());
        Type(b, "passive");
        await b.Until(() => srv.Host.Pvp.IsPassive("b") && Lines(b).Any(), "passive, with an answer");
        Assert.Equal(0, await Hit());
        Type(b, "pvp");
        await b.Until(() => Lines(b).Count() == 2, "an answer that says when");
        srv.Host.Pvp.SetPassive("b", false);
        Assert.Equal(1, await Hit());
        Do(srv, "/pvp off");
        Assert.Equal(0, await Hit());
    }

    [Fact]
    public async Task Admin_OnlyForWhoeverHasPermission()
    {
        await using UdpTestServer srv = Open();
        srv.Host.Access.SetRole("boss", "admin");
        ScriptClient boss = await ScriptClient.EnterAsync(srv, "boss", "Boss", x: 10), ana = await ScriptClient.EnterAsync(srv, "ana", "Ana Belen", x: 50), anton = await ScriptClient.EnterAsync(srv, "anton", "Anton", x: 90);
        Dictionary<string, string>? Moved(string id) => srv.Host.Commands.PollForPlayer(id).LastOrDefault(c => c.Type == "teleport")?.Payload;
        async Task<Dictionary<string, string>> Move(ScriptClient who, string id)
        {
            Dictionary<string, string>? to = null;
            await who.Until(() => (to = Moved(id)) is not null, $"{id} was not moved");
            return to!;
        }

        Type(ana, "tp boss");
        await ana.Quiet();
        Assert.Null(Moved("ana"));
        Type(boss, "players");
        await boss.Until(() => Heard(boss, "Ana Belen") && Heard(boss, "40 m") && Heard(boss, "3/"), "the list, with distances");
        Type(boss, "tp an");
        await boss.Until(() => Heard(boss, "/players"), "two players begin with that");
        Type(boss, "tp ana");
        Assert.Equal("51", (await Move(boss, "boss"))["x"]);
        Type(boss, $"bring {anton.Number}");
        Assert.Equal("11", (await Move(boss, "anton"))["x"]);
        Type(boss, "announce dinner is ready");
        await boss.Until(() => srv.Host.Commands.PollForPlayer("ana").Concat(srv.Host.Commands.PollForLauncher("ana")).Any(c => c.Type == "announce" && c.Payload["text"] == "dinner is ready"), "the announcement");
        List<string> atBoss = Drawn(boss);
        Type(boss, "mute ana");
        await boss.Until(() => Heard(boss, "mute: Ana Belen"), "muted");
        Chat(ana, "can you hear me");
        await ana.Pump();
        await boss.Quiet();
        Assert.Empty(atBoss);
        Type(boss, "unmute ana");
        await boss.Until(() => Heard(boss, "unmute: Ana Belen"), "not muted");
        Chat(ana, "and now");
        await ana.Pump();
        await boss.Until(() => atBoss.Count == 1, "heard again");
        Type(boss, "kick anton too loud");
        await boss.Until(() => srv.Relay.FindPlayer("anton") is null, "kicked");
        await Say("Boss: /kick Anton too loud");
    }

    [Fact]
    public async Task Hardcap_AndTheSession()
    {
        await using UdpTestServer srv = Open(("x/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"), ("x/s.lua", """
            print('at first', GetConvarInt('sv_maxclients', 0))
            RegisterCommand('limit', function(_, args) SetConvar('sv_maxclients', args[1]) print('limit', GetConvarInt('sv_maxclients', 0)) end, true)
            RegisterCommand('who', function()
                local n, name = 0, nil
                for player, data in pairs(exports.sessionmanager:getSession()) do n = n + 1 name = data.name end
                local other = 0
                for _ in pairs(exports.sessionmanager:getSessionInBucket(5)) do other = other + 1 end
                print('session', n, name, other)
            end, true)
            """));
        await Say($"at first\t{srv.Config.MaxPlayers}");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await Say("[script:x] started");
        Do(srv, "/limit 1");
        await Say("limit\t1");
        using (HttpResponseMessage no = await srv.Http.JoinAsync(new { playerId = "b", playerName = "Bea" }))
        {
            Assert.False(no.IsSuccessStatusCode);
            using JsonDocument why = JsonDocument.Parse(await no.Content.ReadAsStringAsync());
            Assert.Contains("(1/1)", why.RootElement.GetProperty("message").GetString());
        }
        await srv.JoinAsync("a", "Ana");  // whoever lost the connection is not one more
        Do(srv, "/who");
        await Say("session\t1\tAna\t0");
        a.Emit("hostingSession", new MpWriter().Array(0));
        await a.Until(() => a.Of(ScriptMessageKind.Event).Any(m => m.Name == "sessionHostResult"), "no host is needed");
        Do(srv, "/limit 2");
        await Say("limit\t2");
        await srv.JoinAsync("b", "Bea");
        using HttpResponseMessage third = await srv.Http.JoinAsync(new { playerId = "c", playerName = "Carla" });
        Assert.False(third.IsSuccessStatusCode);  // Bea has passed the door and is still loading
    }

    [Fact]
    public async Task PlayerBlips_FarAwayOnlyWhenTheOwnerWants()
    {
        await using UdpTestServer srv = Open(("server.cfg", "setr playerblips_global true\n"));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await a.Until(() => a.Of(ScriptMessageKind.Event).Any(m => m.Name == "scarlett:playerblips"), "where everybody is", 8000);
        await using UdpTestServer quiet = Open();
        ScriptClient b = await ScriptClient.EnterAsync(quiet, "b", "Bea");
        await b.Quiet(3000);
        Assert.DoesNotContain(b.Of(ScriptMessageKind.Event), m => m.Name == "scarlett:playerblips");
    }

    [Fact]
    public async Task ConsoleOrders_OnlyWithPermission()
    {
        await using UdpTestServer srv = Open(
            ("x/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\n"),
            ("x/s.lua", "RegisterCommand('go', function() print('gave', RunServerCommand('time 7'), pcall(ExecuteCommand, 'stop pvp')) end, true)"));
        await Say("[script:x] started");
        Do(srv, "/go");
        await Say("needs: add_ace resource.x command.time allow");
        Assert.True(srv.Host.Resources.IsRunning("pvp"));
        srv.Host.Ace.AddAce("resource.x", "command.time", true, persist: false);
        srv.Host.Ace.AddAce("resource.x", "command.stop", true, persist: false);
        Do(srv, "/go");
        await WaitUntil(() => srv.Config.GameHour == 7 && !srv.Host.Resources.IsRunning("pvp"));
    }
}
