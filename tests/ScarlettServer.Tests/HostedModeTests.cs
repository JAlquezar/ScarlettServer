using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Hosting;
using ScarlettServer.Services.Passage;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A server in the computer of somebody else: each test is one way in which its owner could try to get out of it.</summary>
public sealed class HostedModeTests
{
    private static HostedMode Mode => new() { MostPlayers = 16, MostBackups = 3, MostMbps = 100, VeilKey = "k" };
    private static UdpTestServer Hosted(Action<ServerConfig>? configure = null) => AdminClient.Server(configure, host => host.Hosted = Mode);

    [Fact]
    public void TheEnvironment_SaysIt_AndNothingElse()
    {
        var with = new Dictionary<string, string?> { ["SCARLETT_HOSTED"] = "1", ["SCARLETT_HOSTED_PLAYERS"] = "32", ["SCARLETT_HOSTED_BACKUPS"] = "nothing", ["SCARLETT_HOSTED_MBPS"] = "-5" };
        HostedMode mode = HostedMode.FromEnvironment(with.GetValueOrDefault)!;
        Assert.Equal((32, 3, 100), (mode.MostPlayers, mode.MostBackups, mode.MostMbps));
        Assert.Null(HostedMode.FromEnvironment(_ => null));
        Assert.Null(HostedMode.FromEnvironment(n => n == "SCARLETT_HOSTED" ? "0" : "9"));
    }

    [Fact]
    public void WhatIsOfTheComputer_GoesBack_WhateverTheFileSays()
    {
        var config = new ServerConfig { InfoPort = 28003, RelayPort = 28002, PublicHost = "play.test", AdminApiKey = "node", MaxPlayers = 500, BackupRetentionCount = 99, DownloadTotalMbps = 0 };
        HostedMode mode = Mode;
        mode.Apply(config);
        Assert.Equal((16, 3, 100), (config.MaxPlayers, config.BackupRetentionCount, config.DownloadTotalMbps));
        (config.TransportMode, config.RelayExePath) = ("external-relay", "/bin/sh");
        (config.InfoPort, config.RelayPort, config.PublicHost, config.AdminApiKey) = (80, 81, "other.test", "mine");
        (config.WebAllow, config.MasterServerUrl, config.HubPublicKeyHex, config.StunServers) = ("192.168.1.0/24", "http://192.168.1.10", "ab", "192.168.1.1:53");
        (config.RconEnabled, config.RconPassword, config.RconBindAddress, config.OpenPorts, config.EnableLanDiscovery, config.InviteCode) = (true, "x", "0.0.0.0", true, true, true);
        config.DiscordWebhookUrl = "http://192.168.1.1/api/webhooks/1/a";
        IReadOnlyList<string> changed = mode.Apply(config);
        Assert.Contains(nameof(ServerConfig.RelayExePath), changed);
        Assert.Equal(("native-udp", "", 28003, 28002, "play.test", "node"), (config.TransportMode, config.RelayExePath, config.InfoPort, config.RelayPort, config.PublicHost, config.AdminApiKey));
        Assert.Equal("", config.WebAllow + config.MasterServerUrl + config.HubPublicKeyHex + config.StunServers + config.RconPassword + config.DiscordWebhookUrl);
        Assert.False(config.RconEnabled || config.OpenPorts || config.EnableLanDiscovery || config.InviteCode);
        Assert.Empty(mode.Apply(config));
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/a", true)]
    [InlineData("https://discord.com:8080/api/webhooks/1/a", false)]
    [InlineData("http://discord.com/api/webhooks/1/a", false)]
    [InlineData("https://discord.com@192.168.1.1/api/webhooks/1/a", false)]
    [InlineData("https://discord.com.evil.test/api/webhooks/1/a", false)]
    [InlineData("https://discord.com/login", false)]
    [InlineData("nothing", false)]
    public void ANotice_OnlyGoesToDiscord(string url, bool may) => Assert.Equal(may, HostedMode.IsDiscord(url));

    [Fact]
    public async Task TheConsole_DoesNotTakeItOut()
    {
        await using UdpTestServer srv = Hosted();
        foreach (string order in new[] { "/web allow 192.168.1.0/24", "/web off", "/ports on", "/oneport off", "/invite on", "/netcut 5", "/stop", "/import /etc", "/import ..", "/downloads 5000", "/downloads off" })
            Assert.True(ConsoleCommandProcessor.TryExecute(order, srv.Host, srv.Config, srv.Host.ConfigFilePath));
        Assert.Equal(("", false, true, false, 100), (srv.Config.WebAllow, srv.Config.OpenPorts, srv.Config.OnePort, srv.Config.InviteCode, srv.Config.DownloadTotalMbps));
        Assert.True(srv.Config.ResourceWeb);
        ServerConfig written = ServerConfigStore.Load(srv.Host.ConfigFilePath);
        Assert.Equal(("", 100), (written.WebAllow, written.DownloadTotalMbps));
        Assert.Null(srv.Host.MayRead("/etc/passwd"));
        Assert.Null(srv.Host.MayRead("../../secret"));
        Assert.Null(srv.Host.MayRead(srv.Host.BaseDirectory + "-of-another"));
        Assert.NotNull(srv.Host.MayRead("resources/car.glb"));
    }

    [Fact]
    public async Task TheApi_DoesNotTakeItOut()
    {
        await using UdpTestServer srv = Hosted();
        var admin = new AdminClient(srv.Http);
        foreach ((string name, object value) in new (string, object)[] { ("RelayExePath", "/bin/sh"), ("TransportMode", "external-relay"), ("InfoPort", 80), ("AdminApiKey", "mine"), ("WebAllow", "10.0.0.0/8"), ("MasterServerUrl", "http://10.0.0.1"), ("RconEnabled", true), ("MaxPlayers", 17), ("DownloadTotalMbps", 101), ("DiscordWebhookUrl", "https://10.0.0.1/api/"), ("PublicHost", "x"), ("relayexepath", "/bin/sh") })
            await admin.Refused(HttpStatusCode.BadRequest, "config", new { changes = new Dictionary<string, object> { [name] = value } });
        await admin.Post("config", new { changes = new { MaxPlayers = 12, DiscordWebhookUrl = "https://discord.com/api/webhooks/1/a" } });
        Assert.Equal(12, srv.Config.MaxPlayers);

        JsonElement settings = (await admin.Get("config")).GetProperty("settings");
        JsonElement One(string name) => settings.EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
        Assert.True(One("InfoPort").GetProperty("locked").GetBoolean());
        Assert.Equal(16, One("MaxPlayers").GetProperty("most").GetInt32());
    }

    [Fact]
    public async Task ByThePortOfTheGame_ThereIsNoAdministration_EvenWithTheKey()
    {
        await using UdpTestServer srv = Hosted();
        using PassagePort port = await PassageHostTests.CallAsync(srv);
        using HttpClient web = PassageHostTests.Web(port);
        Assert.Equal(HttpStatusCode.OK, (await web.GetAsync("/api/info")).StatusCode);
        foreach (string path in new[] { "status", "config", "files", "nothing" })
            Assert.Equal(HttpStatusCode.NotFound, (await new AdminClient(web).TryGet(path)).Code);
        Assert.Equal(HttpStatusCode.NotFound, (await web.GetAsync("/admin")).StatusCode);
        await new AdminClient(srv.Http).Get("status");

        // In the server of somebody at home it goes on as always.
        await using UdpTestServer home = AdminClient.Server();
        using PassagePort other = await PassageHostTests.CallAsync(home);
        using HttpClient far = PassageHostTests.Web(other);
        await new AdminClient(far).Get("status");
    }

    [Fact]
    public async Task ABackup_LeavesWithoutTheKey_AndComesBackWithoutBreakingTheLock()
    {
        await using UdpTestServer srv = Hosted(c => c.PublicHost = "play.test");
        var admin = new AdminClient(srv.Http);
        int port = srv.Config.InfoPort;
        await admin.Post("config", new { changes = new { ServerName = "Costa" } });
        string file = (await admin.Post("backup", new { note = "one" })).GetProperty("fileName").GetString()!;
        byte[] zip = await admin.Bytes($"backups/download?file={file}");
        string inside = ZipText(zip, "server-config.json");
        Assert.DoesNotContain(AdminClient.Key, inside);
        Assert.DoesNotContain("play.test", inside);
        Assert.DoesNotContain(port.ToString(), inside);
        Assert.Contains("Costa", inside);

        // One that was changed outside.
        byte[] evil = FakeHub.Zip(("server-config.json", JsonSerializer.Serialize(new { ServerName = "Evil", RelayExePath = "/bin/sh", TransportMode = "external-relay", MaxPlayers = 999, AdminApiKey = "mine", InfoPort = 1, RequiredMods = new[] { new { Id = "x", FileName = "x.asi" } } })), ("server-mods/x.asi", "MZ"), ("../out.txt", "out"), ("resources/a/fxmanifest.lua", "fx_version 'cerulean'"));
        string sent = (await admin.Send("backups/upload", evil)).GetProperty("file").GetString()!;
        await admin.Post("backups/restore", new { file = sent });
        Assert.Equal(("Evil", "", "native-udp", 16, AdminClient.Key, port), (srv.Config.ServerName, srv.Config.RelayExePath, srv.Config.TransportMode, srv.Config.MaxPlayers, srv.Config.AdminApiKey, srv.Config.InfoPort));
        Assert.Empty(srv.Config.RequiredMods);
        Assert.False(File.Exists(Path.Combine(srv.Host.ModsDirectory, "x.asi")));
        Assert.False(File.Exists(Path.Combine(srv.Host.BaseDirectory, "..", "out.txt")));
        Assert.True(File.Exists(Path.Combine(srv.Host.BaseDirectory, "resources", "a", "fxmanifest.lua")));
        foreach (string made in Directory.EnumerateFiles(Path.Combine(srv.Host.BaseDirectory, "backups"), "*.zip")) Assert.DoesNotContain(AdminClient.Key, ZipText(File.ReadAllBytes(made), "server-config.json"));
    }

    [Fact]
    public async Task ItsPlayers_DoNotReceivePrograms()
    {
        await using UdpTestServer srv = Hosted();
        var admin = new AdminClient(srv.Http);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.TrySend("mods/upload?name=a.asi", [1, 2])).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.TrySend("mods/upload?name=a.zip", FakeHub.Zip(("in/a.DLL", "MZ")))).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.TrySend("mods/upload?name=a.zip", FakeHub.Zip(("b.zip", "PK")))).Code);
        await admin.Refused(HttpStatusCode.Forbidden, "mods/add", new { name = "x", url = "https://x.test/a.zip", sha256 = new string('a', 64) });
        Assert.Single((await admin.Send("mods/upload?name=map.zip", FakeHub.Zip(("map.ymap", "x")))).GetProperty("mods").EnumerateArray());
    }

    [Fact]
    public async Task TheAddressOfAPlayer_IsNotSeen_AndBanningItWorks()
    {
        HostedMode mode = Mode;
        IPAddress a = mode.Veil(IPAddress.Parse("203.0.113.7")), b = mode.Veil(IPAddress.Parse("203.0.113.8"));
        Assert.Equal(a, mode.Veil(IPAddress.Parse("::ffff:203.0.113.7")));
        Assert.NotEqual(a, b);
        Assert.NotEqual(a, new HostedMode { VeilKey = "other" }.Veil(IPAddress.Parse("203.0.113.7")));
        Assert.True(a.GetAddressBytes()[0] >= 240);
        // One house has many addresses of IPv6.
        Assert.Equal(mode.Veil(IPAddress.Parse("2001:db8:1:2::1")), mode.Veil(IPAddress.Parse("2001:db8:1:2:ffff::9")));
        Assert.True(IPAddress.IsLoopback(mode.Veil(IPAddress.Loopback)));

        await using UdpTestServer srv = Hosted();
        await srv.JoinAsync("ana", "Ana");
        var admin = new AdminClient(srv.Http);
        Assert.Equal("", (await admin.Get("status")).GetProperty("sessions")[0].GetProperty("ip").GetString());
        Assert.Equal("", (await admin.Get("players/card?id=ana")).GetProperty("lastIp").GetString());
    }

    [Fact]
    public async Task InMaintenance_ItIsOnlyItsFilesAndItsSettings()
    {
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-stopped-{Guid.NewGuid():N}")).FullName;
        try
        {
            var config = new ServerConfig { InfoPort = UdpTestServer.FreePort(tcp: true), AdminApiKey = AdminClient.Key, ServerName = "Before", Visibility = "public" };
            string path = Path.Combine(dir, "server-config.json");
            ServerConfigStore.Save(config, path);
            using var host = new ServerApiHost(path) { Hosted = Mode };
            host.StartForMaintenance(config);
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{config.InfoPort}") };
            var admin = new AdminClient(http);
            Assert.True((await admin.Get("status")).GetProperty("maintenance").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/info")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.PostAsJsonAsync("/api/join", new { playerId = "a", playerName = "Ana" })).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/rules")).StatusCode);

            await admin.Post("config", new { changes = new { ServerName = "After", Weather = "RAIN", GameMode = "roleplay" } });
            await admin.Post("resources/new", new { kind = "empty", name = "notes" });
            await admin.Post("files/text", new { path = "resources/notes/more.lua", text = "print(1)" });
            await admin.Post("modules", new { id = "chat", on = false });
            await admin.Get("resources");
            await admin.Get("modules");
            await admin.Post("backup", new { });
            await admin.Refused(HttpStatusCode.Conflict, "restart", new { seconds = 0 });
            await admin.Refused(HttpStatusCode.Conflict, "bots", new { behavior = "FootOrbit" });
            host.Stop();
            ServerConfig written = ServerConfigStore.Load(path);
            Assert.Equal(("After", "roleplay", "-chat"), (written.ServerName, written.GameMode, written.BaseResources));
            Assert.False(host.InMaintenance);
        }
        finally { TestFolder.Delete(dir); }
    }

    private static string ZipText(byte[] zip, string name)
    {
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(zip));
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }
}
