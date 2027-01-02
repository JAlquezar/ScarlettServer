using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Security;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>All that the window does, from another computer. One test for each group of routes.</summary>
public sealed class AdminApiTests
{
    private static string[] Names(JsonElement list, string name) => [.. list.EnumerateArray().Select(e => e.GetProperty(name).GetString()!)];

    [Fact]
    public async Task TheSettings_AreDescribed_ChangeWithEverybodyInside_AndAreAllOrNone()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        JsonElement all = await admin.Get("config");
        JsonElement One(string name) => all.GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
        Assert.Equal(("whole", 0, 23), (One("GameHour").GetProperty("type").GetString(), One("GameHour").GetProperty("least").GetInt32(), One("GameHour").GetProperty("most").GetInt32()));
        Assert.Contains("rain", One("Weather").GetProperty("words").EnumerateArray().Select(w => w.GetString()));
        Assert.Equal(JsonValueKind.Null, One("AdminApiKey").GetProperty("value").ValueKind);
        Assert.True(One("AdminApiKey").GetProperty("isSet").GetBoolean());
        Assert.DoesNotContain(AdminClient.Key, all.GetRawText());

        JsonElement done = await admin.Post("config", new { changes = new Dictionary<string, object> { ["ServerName"] = " Costa\u0007 ", ["weather"] = "RAIN", ["GameHour"] = 23, ["TrafficDensity"] = 0.5, ["AutoAnnounceMessages"] = new[] { "one", " ", "two" }, ["Pvp"] = "OFF", ["RconPort"] = 30000 } });
        Assert.True(done.GetProperty("restart").GetBoolean());
        Assert.Equal(("Costa", "rain", 23, 0.5, "off"), (srv.Config.ServerName, srv.Config.Weather, srv.Config.GameHour, srv.Config.TrafficDensity, srv.Config.Pvp));
        Assert.Equal(["one", "two"], srv.Config.AutoAnnounceMessages);
        WorldStateSnapshot world = srv.Host.WorldSync.GetSnapshot();
        Assert.Equal((23, 0.5), (world.GameHour, world.TrafficDensity));
        Assert.Equal("Costa", ServerConfigStore.Load(srv.Host.ConfigFilePath).ServerName);
        Assert.Empty((await admin.Post("config", new { changes = new { ServerName = "Costa" } })).GetProperty("changed").EnumerateArray());

        foreach (object wrong in new object[] { new { GameHour = 24 }, new { GameHour = "x" }, new { Weather = "SOUP" }, new { Nothing = 1 }, new { PasswordHash = "a" }, new { AdminApiKey = "a" }, new { WebAllow = "a b//" }, new { AntiCheatPenalties = "x=y" }, new { ServerName = new string('a', 30_000) }, new { ServerName = (string?)null } })
            await admin.Refused(HttpStatusCode.BadRequest, "config", new { changes = wrong });
        await admin.Refused(HttpStatusCode.BadRequest, "config", new { changes = new { ServerName = "Half", GameHour = 99 } });
        Assert.Equal("Costa", srv.Config.ServerName);

        await admin.Post("config", new { password = "secret" });
        Assert.True(PasswordHasher.Verify(srv.Config.PasswordSalt, srv.Config.PasswordHash, "secret"));
        Assert.DoesNotContain("secret", File.ReadAllText(Path.Combine(srv.Host.BaseDirectory, "logs", "audit.log")));
        await admin.Post("config", new { password = "" });
        Assert.Equal("", srv.Config.PasswordHash);
    }

    [Fact]
    public async Task ThePlayers_AreListed_Changed_AndHelped()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        await srv.JoinAsync("ana", "Ana Belen");
        await srv.JoinAsync("luis", "Luis");
        JsonElement found = await admin.Get("players?search=bel");
        Assert.Equal(["ana"], Names(found.GetProperty("players"), "playerId"));
        Assert.Equal(2, (await admin.Get("players?limit=1")).GetProperty("total").GetInt32());
        JsonElement card = await admin.Get("players/card?id=ana");
        Assert.True(card.GetProperty("online").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.TryGet("players/card?id=nobody")).Code);

        await admin.Post("players/stats", new { playerId = "ana", money = 7, level = 3 });
        PlayerRecord ana = srv.Host.Players.GetById("ana")!;
        Assert.Equal((7, 15000, 3), (ana.Stats.Money, ana.Stats.Bank, ana.Stats.Level));
        Assert.True((await admin.Post("players/action", new { playerId = "ana", type = "heal" }, "Ana (owner) = x")).GetProperty("delivered").GetBoolean());
        Assert.Contains(srv.Host.Commands.PollForPlayer("ana"), c => c.Type == "heal");
        foreach (string type in new[] { "restart", "", "announce" }) await admin.Refused(HttpStatusCode.BadRequest, "players/action", new { playerId = "ana", type });
        await admin.Refused(HttpStatusCode.NotFound, "players/action", new { playerId = "nobody", type = "heal" });

        JsonElement audit = (await admin.Get("audit")).GetProperty("lines");
        JsonElement heal = audit.EnumerateArray().First(l => l.GetProperty("action").GetString() == "heal");
        Assert.Equal(("Ana__owner____x", "ana"), (heal.GetProperty("actor").GetString(), heal.GetProperty("target").GetString()));

        await admin.Post("role", new { playerId = "ana", role = "admin" });
        Assert.Equal("admin", (await admin.Get("roles")).GetProperty("roles").GetProperty("ana").GetString());
        await admin.Post("whitelist", new { playerId = "ana", note = "first" });
        Assert.Equal(["ana"], Names((await admin.Get("whitelist")).GetProperty("players"), "playerId"));
        await admin.Post("players/resetkey", new { playerId = "ana" });
        Assert.False((await admin.Get("players/card?id=ana")).GetProperty("online").GetBoolean());
        await admin.Refused(HttpStatusCode.NotFound, "players/resetkey", new { playerId = "nobody" });
    }

    [Fact]
    public async Task Bots_Items_AndPlaces()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        Assert.Contains("FootOrbit", (await admin.Get("bots")).GetProperty("behaviors").EnumerateArray().Select(b => b.GetString()));
        string bot = (await admin.Post("bots", new { name = "Eva", behavior = "footorbit" })).GetProperty("botId").GetString()!;
        Assert.Equal(["Eva"], Names((await admin.Get("bots")).GetProperty("bots"), "name"));
        await admin.Post("bots/event", new { botId = bot, @event = "downed" });
        await admin.Refused(HttpStatusCode.NotFound, "bots/event", new { botId = bot, @event = "nothing" });
        await admin.Refused(HttpStatusCode.BadRequest, "bots", new { behavior = "99" });
        await admin.Post("bots/stop", new { botId = bot });
        await admin.Post("bots/stop", new { });
        Assert.Empty(srv.Host.Bot.GetActiveBots());

        string item = (await admin.Post("items", new { name = "Old map", category = "misc", weight = 1, maxStack = 3 })).GetProperty("item").GetProperty("id").GetString()!;
        Assert.Contains(item, Names((await admin.Get("items")).GetProperty("items"), "id"));
        await admin.Post("items/remove", new { id = item });
        await admin.Refused(HttpStatusCode.NotFound, "items/remove", new { id = item });

        await srv.JoinAsync("ana", "Ana");
        string place = (await admin.Post("waypoints", new { name = "Pier", x = 10.5, y = -3, z = 20 })).GetProperty("waypoint").GetProperty("id").GetString()!;
        Assert.Equal(1, (await admin.Post("waypoints/teleport", new { id = place })).GetProperty("players").GetInt32());
        await admin.Post("waypoints/teleport", new { id = place, playerId = "ana" });
        Assert.Equal("10.5", srv.Host.Commands.PollForPlayer("ana").Last(c => c.Type == "teleport").Payload["x"]);
        await admin.Refused(HttpStatusCode.NotFound, "waypoints/teleport", new { id = "nowhere" });
        await admin.Post("waypoints/remove", new { id = place });
    }

    [Fact]
    public async Task TheBazaar_InstallsWithProgress_AndTheResourcesAreManaged()
    {
        var hub = new FakeHub();
        hub.Put("notes", "1.0.0", [("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'"), ("s.lua", "print('hello')")]);
        await using UdpTestServer srv = AdminClient.Server(c => c.MasterServerUrl = FakeHub.Url, host => host.UseBazaar(hub.Http()));
        var admin = new AdminClient(srv.Http);
        JsonElement row = (await admin.Get("bazaar?language=es")).GetProperty("rows")[0];
        Assert.Equal(("notes", "Lo hace."), (row.GetProperty("id").GetString(), row.GetProperty("summary").GetString()));
        Assert.Contains("esx", Names((await admin.Get("bazaar")).GetProperty("frameworks"), "id"));

        Assert.True((await Work("install", "notes")).GetProperty("success").GetBoolean());
        Assert.True(srv.Host.Resources.IsRunning("notes"));
        JsonElement mine = (await admin.Get("resources")).GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("id").GetString() == "notes");
        Assert.Equal("bazaar", mine.GetProperty("from").GetString());
        await admin.Post("resources/restart", new { id = "notes" });
        await admin.Post("resources/state", new { id = "notes", running = false });
        Assert.False(srv.Host.Resources.IsRunning("notes"));
        JsonElement failed = await Work("install", "not-there");
        Assert.False(failed.GetProperty("success").GetBoolean());
        Assert.NotEqual("", failed.GetProperty("message").GetString());
        Assert.True((await Work("remove", "notes")).GetProperty("success").GetBoolean());
        await admin.Refused(HttpStatusCode.BadRequest, "bazaar", new { action = "install", id = "../x" });
        await admin.Refused(HttpStatusCode.BadRequest, "bazaar", new { action = "burn", id = "x" });
        await admin.Refused(HttpStatusCode.NotFound, "bazaar/framework", new { id = "nothing", running = true });

        await admin.Post("resources/new", new { kind = "page", name = "my-page" });
        await admin.Refused(HttpStatusCode.BadRequest, "resources/new", new { kind = "page", name = "my-page" });
        await admin.Refused(HttpStatusCode.BadRequest, "resources/new", new { kind = "page", name = "../x" });
        Assert.True(srv.Host.Resources.IsRunning("my-page"));
        await admin.Refused(HttpStatusCode.NotFound, "resources/restart", new { id = "nothing" });

        async Task<JsonElement> Work(string action, string id)
        {
            string work = (await admin.Post("bazaar", new { action, id })).GetProperty("work").GetString()!;
            for (int i = 0; i < 400; i++)
            {
                JsonElement now = await admin.Get($"bazaar/work?id={work}");
                if (now.GetProperty("done").GetBoolean()) return now;
                await Task.Delay(25);
            }
            throw new TimeoutException(action);
        }
    }

    [Fact]
    public async Task TheModules_TurnOnAndOff_AndCanBeCopied()
    {
        await using UdpTestServer srv = AdminClient.Server(c => c.BaseResources = "");
        var admin = new AdminClient(srv.Http);
        await admin.Post("modules", new { id = "chat", on = false });
        Assert.Equal("-chat", srv.Config.BaseResources);
        JsonElement chat = (await admin.Get("modules")).GetProperty("modules").EnumerateArray().Single(m => m.GetProperty("id").GetString() == "chat");
        Assert.False(chat.GetProperty("on").GetBoolean());
        await admin.Post("modules", new { id = "chat", on = true });
        Assert.True(srv.Host.Resources.IsRunning("chat"));
        Assert.Equal("chat", (await admin.Post("modules", new { id = "chat", copy = true })).GetProperty("copied")[0].GetString());
        Assert.True(File.Exists(Path.Combine(srv.Host.Resources.DirectoryPath, "chat", "fxmanifest.lua")));
        await admin.Refused(HttpStatusCode.NotFound, "modules", new { id = "nothing", on = true });
        await admin.Refused(HttpStatusCode.BadRequest, "modules", new { id = "chat" });
    }

    [Fact]
    public async Task TheMods_TheTemplate_AndTheBackups()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        await admin.Send("mods/upload?name=plugin.asi", [1, 2, 3]);
        string id = (await admin.Get("mods")).GetProperty("mods")[0].GetProperty("id").GetString()!;
        await admin.Post("mods/change", new { id, name = "My plugin", required = false });
        Assert.Equal(("My plugin", false), (srv.Config.RequiredMods[0].Name, srv.Config.RequiredMods[0].Required));
        foreach (string name in new[] { "../a.asi", "a.exe", "", ".asi", "a%2Fb.zip" }) Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend($"mods/upload?name={name}", [1])).Code);
        await admin.Post("mods/add", new { name = "Far one", url = "https://x.test/a.zip", sha256 = new string('a', 64) });
        await admin.Refused(HttpStatusCode.BadRequest, "mods/add", new { name = "Far", url = "http://x.test/a.zip", sha256 = new string('a', 64) });
        await admin.Post("mods/remove", new { id });
        Assert.Equal(["far-one"], srv.Config.RequiredMods.Select(m => m.Id));
        Assert.Empty(Directory.EnumerateFiles(srv.Host.ModsDirectory, "*.asi"));
        await admin.Post("mods/scan", new { });

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend("mods/template?name=x.zip", new byte[500])).Code);
        await admin.Send("mods/template?name=mine.zip", FakeHub.Zip(("saves/0009", new string('a', 500)), ("saves/other", "b")));
        Assert.Equal("mine.zip", (await admin.Get("mods")).GetProperty("template").GetProperty("fileName").GetString()![^8..]);
        await admin.Post("mods/template/clear", new { });

        await admin.Post("files/text", new { path = "resources/notes/fxmanifest.lua", text = "fx_version 'cerulean'" });
        await admin.Post("files/text", new { path = "server.cfg", text = "sv_hostname \"x\"" });
        string file = (await admin.Post("backup", new { note = "before" })).GetProperty("fileName").GetString()!;
        Assert.Equal("before", (await admin.Get("backups")).GetProperty("backups")[0].GetProperty("note").GetString());
        await admin.Post("files/delete", new { path = "resources/notes" });
        await admin.Post("config", new { changes = new { ServerName = "Changed" } });
        await admin.Post("backups/restore", new { file });
        Assert.Equal("F1", srv.Config.ServerName);
        Assert.True(File.Exists(Path.Combine(srv.Host.BaseDirectory, "resources", "notes", "fxmanifest.lua")));
        byte[] taken = await admin.Bytes($"backups/download?file={file}");
        await admin.Post("backups/delete", new { file });
        foreach (string bad in new[] { file, "../server-config.json", "nothing.zip", "" }) await admin.Refused(HttpStatusCode.NotFound, "backups/restore", new { file = bad });
        await admin.Send("backups/upload", taken);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend("backups/upload", FakeHub.Zip(("photo.png", "x")))).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend("backups/upload", [1, 2, 3])).Code);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(srv.Host.BaseDirectory, ".uploads")));
    }

    [Fact]
    public async Task TheConsole_IsFollowed_Completed_AndTheRestartIsPlanned()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        long last = (await admin.Get("logs/live")).GetProperty("last").GetInt64();
        Task<JsonElement> waiting = admin.Get($"logs/live?after={last}&wait=10");
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        srv.Host.EmitLog("WARN", "test", "something new");
        JsonElement line = (await waiting).GetProperty("lines")[0];
        Assert.Equal(("WARN", "test", "something new"), (line.GetProperty("level").GetString(), line.GetProperty("category").GetString(), line.GetProperty("text").GetString()));
        for (int i = 0; i < 1100; i++) srv.Host.Logs.WriteLog("INFO", "many", $"{i}");
        JsonElement after = await admin.Get($"logs/live?after={last}&max=1000");
        Assert.Equal(1000, after.GetProperty("lines").GetArrayLength());
        Assert.Equal(last + 1101, after.GetProperty("last").GetInt64());

        Assert.Contains("/weather", (await admin.Post("rcon", new { command = "help" })).GetProperty("output").GetRawText());
        JsonElement end = await admin.Post("console/complete", new { text = "/weath" });
        Assert.Equal("weather", end.GetProperty("items")[0].GetProperty("value").GetString());
        await admin.Post("restart", new { seconds = 3600 });
        Assert.NotEqual(JsonValueKind.Null, (await admin.Get("status")).GetProperty("restart").ValueKind);
        Assert.True((await admin.Post("restart", new { cancel = true })).GetProperty("cancelled").GetBoolean());
        Assert.NotEmpty(await admin.Bytes("logs/export"));
        Assert.Equal(HttpStatusCode.BadGateway, (await admin.TryPost("webhooks/test", new { })).Code);
    }

    [Fact]
    public async Task TheStatus_DoesNotGiveWhatOpensASession()
    {
        await using UdpTestServer srv = AdminClient.Server();
        string token = await srv.JoinAsync("ana", "Ana");
        string said = (await new AdminClient(srv.Http).Get("status")).GetRawText();
        Assert.Contains("\"ana\"", said);
        Assert.DoesNotContain(token, said);
        Assert.DoesNotContain("grant", said, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhoTriesKeys_Waits()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var wrong = new AdminClient(srv.Http, "nope");
        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await wrong.TryGet("status")).Code);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await wrong.TryGet("status")).Code);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await new AdminClient(srv.Http).TryGet("status")).Code);

        var tries = new FailedTries(3, 60);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Assert.False(tries.Failed("a", now));
        Assert.False(tries.Failed("a", now.AddSeconds(1)));
        Assert.False(tries.IsLocked("a", now.AddSeconds(1)));
        Assert.True(tries.Failed("a", now.AddSeconds(2)));
        Assert.True(tries.IsLocked("a", now.AddSeconds(50)));
        Assert.False(tries.IsLocked("b", now.AddSeconds(50)));
        Assert.False(tries.IsLocked("a", now.AddSeconds(63)));
        tries.Failed("c", now);
        tries.Failed("c", now);
        Assert.False(tries.Failed("c", now.AddMinutes(5)));  // slips of another moment do not count
    }

    [Fact]
    public async Task WhatIsPublic_SaysNothingOfOtherPlayers_AndHasALimit()
    {
        await using UdpTestServer srv = AdminClient.Server(c => c.EnableWhitelist = false);
        string token = await srv.JoinAsync("ana", "Ana");
        await srv.EnterAsync("luis", "Luis", 50);
        Assert.Equal(HttpStatusCode.NotFound, (await srv.Http.GetAsync("/api/player/profile?playerId=ana")).StatusCode);
        Assert.Contains("\"ana\"", await srv.Http.GetStringAsync($"/api/player/profile?token={token}"));
        Assert.DoesNotContain("luis", await srv.Http.GetStringAsync("/api/world/state"));
        Assert.Contains("luis", await srv.Http.GetStringAsync($"/api/world/state?token={token}"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await srv.Http.GetAsync("/api/statebags")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await srv.Http.GetAsync($"/api/statebags?token={token}")).StatusCode);
        await srv.Http.PostAsJsonAsync("/api/whitelist/request", new { playerId = "eva", playerName = "Eva", note = "my phone is 555", publicKeyHex = "ab" });
        string asked = await srv.Http.GetStringAsync("/api/whitelist/status?playerId=eva");
        Assert.Contains("pending", asked);
        Assert.DoesNotContain("555", asked);

        using HttpResponseMessage big = await srv.Http.PostAsync("/api/join", new StringContent(new string('a', 300_000), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, big.StatusCode);
        using HttpResponseMessage bad = await srv.Http.PostAsync("/api/join", new StringContent("{ not json", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task ARouteThatIsNotThere_IsSaid()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        foreach (string path in new[] { "nothing", "files/nothing", "players/nothing", "bots/nothing", "mods/nothing", "backups/nothing" })
        {
            await admin.Refused(HttpStatusCode.NotFound, path, new { });
            Assert.Equal(HttpStatusCode.NotFound, (await admin.TryGet(path)).Code);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Ask(HttpMethod.Post, "config")).Code);
    }
}
