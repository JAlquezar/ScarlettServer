using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ServerCoreTests
{
    private static string LocateRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ScarlettServer.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ScarlettServer root.");
    }

    private static int GetFreeTcpPort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }

    [Fact]
    public void PasswordHasher_CreateAndVerify_RoundTrip()
    {
        (string salt, string hash) = PasswordHasher.CreateHash("ScarlettHost!99");
        Assert.False(string.IsNullOrEmpty(salt));
        Assert.False(string.IsNullOrEmpty(hash));
        Assert.True(PasswordHasher.Verify(salt, hash, "ScarlettHost!99"));
        Assert.False(PasswordHasher.Verify(salt, hash, "wrong"));
    }

    [Fact]
    public void AdminCommandQueue_DeduplicatesRepeatedTeleportInsideWindow()
    {
        var queue = new AdminCommandQueue();
        var destination = new Dictionary<string, string> { ["x"] = "-1042", ["y"] = "-2745", ["z"] = "21.3" };

        queue.Enqueue("player-1", "teleport", new Dictionary<string, string>(destination));
        queue.Enqueue("player-1", "teleport", new Dictionary<string, string>(destination));
        Assert.Single(queue.PollForPlayer("player-1"));

        queue.Enqueue("player-1", "teleport", new Dictionary<string, string> { ["x"] = "10", ["y"] = "20", ["z"] = "30" });
        Assert.Single(queue.PollForPlayer("player-1"));

        queue.Enqueue("player-2", "teleport", new Dictionary<string, string>(destination));
        Assert.Single(queue.PollForPlayer("player-2"));
    }

    [Fact]
    public void PlayerDatabase_UpsertAndStats_PersistsToDisk()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-db-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string file = Path.Combine(tmp, "players.json");
            var db = new PlayerDatabase(file);
            db.UpsertOnJoin("p1", "Alice", "#E23B4E", "Pilot", "127.0.0.1");
            var stats = new PlayerStats { Money = 12_345, Bank = 99_000, Level = 14 };
            db.UpdateStats("p1", stats);

            var reloaded = new PlayerDatabase(file);
            PlayerRecord? rec = reloaded.GetById("p1");
            Assert.NotNull(rec);
            Assert.Equal("Alice", rec!.Username);
            Assert.Equal(12_345, rec.Stats.Money);
            Assert.Equal(14, rec.Stats.Level);
        }
        finally
        {
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public void ModerationService_PlayerAndIpBan_MatchesAndUnbans()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-ban-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var mod = new ModerationService(Path.Combine(tmp, "bans.json"));
            BanRecord ban = mod.BanPlayer("p-bad", "Griefer", "10.0.0.5", "Rule breach", TimeSpan.FromHours(1), includeIp: true);
            Assert.NotNull(mod.FindActiveBan("p-bad", null));
            Assert.NotNull(mod.FindActiveBan(null, "10.0.0.5"));

            Assert.True(mod.Unban(ban.Id));
            Assert.Null(mod.FindActiveBan("p-bad", "10.0.0.5"));
        }
        finally
        {
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public void AccessControlService_RolesAndWhitelist_EnforcesStaffBypass()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-acl-{Guid.NewGuid():N}");
        try
        {
            var acl = new AccessControlService(tmp);
            acl.SetRole("staff-1", "mod");
            Assert.True(acl.IsWhitelisted("staff-1"));
            Assert.False(acl.IsWhitelisted("guest-1"));

            acl.AddToWhitelist("guest-1", "Friend");
            Assert.True(acl.IsWhitelisted("guest-1"));
        }
        finally
        {
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public void QueueAndRateLimiter_OrdersByRolePriorityAndRateLimitsIp()
    {
        var gate = new QueueAndRateLimiter();
        gate.EnqueueOrRefresh("u1", "NormalUser", "player");
        gate.EnqueueOrRefresh("u2", "VipUser", "vip");
        (int ownerPos, int total) = gate.EnqueueOrRefresh("u3", "OwnerUser", "owner");
        (int vipPosAfter, _) = gate.EnqueueOrRefresh("u2", "VipUser", "vip");
        Assert.Equal(1, ownerPos);
        Assert.Equal(2, vipPosAfter);
        Assert.Equal(3, total);

        Assert.True(gate.TryConsumeJoinAttempt("192.0.2.10", 2).Allowed);
        Assert.True(gate.TryConsumeJoinAttempt("192.0.2.10", 2).Allowed);
        Assert.False(gate.TryConsumeJoinAttempt("192.0.2.10", 2).Allowed);
    }

    /// <summary>Reading the folders takes a while. What was stopped in the meantime is stopped, and not as it was when it began.</summary>
    [Fact]
    public async Task AResourceStoppedWhileTheFoldersAreRead_StaysStopped()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "scarlett-scan-" + Guid.NewGuid().ToString("N"));
        for (int i = 0; i < 30; i++)
        {
            Directory.CreateDirectory(Path.Combine(tmp, "r" + i));
            File.WriteAllText(Path.Combine(tmp, "r" + i, "scarlett.toml"), $"id = \"r{i}\"\nname = \"R\"\nversion = \"1.0.0\"\nauto_start = true\n");
        }
        try
        {
            var res = new ResourcePackService(tmp);
            res.ScanAndReload();
            for (int turn = 0; turn < 20; turn++)
            {
                Assert.True(res.SetRunning("r0", true));
                Task scan = Task.Run(res.ScanAndReload);
                await Task.Delay(turn % 7);
                Assert.True(res.SetRunning("r0", false));
                await scan;
                Assert.False(res.IsRunning("r0"), $"it woke up on turn {turn}");
            }
        }
        finally { Directory.Delete(tmp, true); }
    }

    [Fact]
    public void WorldAndResources_CatalogSyncAndTraversalProtection()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-world-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var res = new ResourcePackService(tmp);
            ResourceInfo sample = res.CreateSampleResource();
            Assert.Equal("welcome-banner", sample.Id);
            Assert.NotNull(res.ResolveDownloadPath("welcome-banner", "client.json"));
            Assert.Null(res.ResolveDownloadPath("welcome-banner", "../../windows/win.ini"));

            var sync = new WorldSyncService();
            sync.SetEnvironment("thunder", 23, 45, 0);
            sync.UpsertEntityState("p1", 10, 20, 30, 180, "infernus");
            WorldStateSnapshot snap = sync.GetSnapshot();
            Assert.Equal("thunder", snap.Weather);
            Assert.Equal(23, snap.GameHour);
            Assert.Single(snap.Entities);
        }
        finally
        {
            TestFolder.Delete(tmp);
        }
    }

    [Theory]
    [InlineData("es")]
    [InlineData("pt")]
    public void Locales_HaveTheKeysOfTheEnglish_AndItsPlaces(string code)
    {
        string folder = Path.Combine(LocateRepoRoot(), "locales");
        Dictionary<string, string> Strings(string of)
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, of + ".json")));
            return doc.RootElement.GetProperty("strings").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
        }
        static IEnumerable<string> Places(string text) => Regex.Matches(text, @"\{\d+").Select(m => m.Value).Distinct().Order();

        Dictionary<string, string> en = Strings("en"), other = Strings(code);
        Assert.Equal(en.Keys.Order(), other.Keys.Order());
        Assert.All(en, kv =>
        {
            Assert.False(string.IsNullOrWhiteSpace(kv.Value) || string.IsNullOrWhiteSpace(other[kv.Key]), kv.Key);
            Assert.True(Places(kv.Value).SequenceEqual(Places(other[kv.Key])), $"{code}: {kv.Key}");
        });
        Assert.Contains(code, I18n.DiscoverLocales().Select(d => d.Code));
    }

    [Fact]
    public async Task ServerApiHost_LoadTest_Handles72ConcurrentSessionsAndWebAdmin()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-load-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        int port = GetFreeTcpPort();
        string cfgPath = Path.Combine(tmp, "server-config.json");

        var cfg = new ServerConfig
        {
            ServerId = "load-test",
            ServerName = "Scarlett Load Test",
            InfoPort = port,
            RelayPort = port + 1,
            MaxPlayers = 100,
            RateLimitPerMinute = 0,
            AdminApiKey = "load-secret-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{port}") };

            string adminHtml = await http.GetStringAsync("/admin");
            Assert.Contains("SCARLETT", adminHtml);

            Task<string>[] joins = Enumerable.Range(1, 72).Select(async i =>
            {
                HttpResponseMessage res = await http.JoinAsync(new
                {
                    playerId = $"load-p-{i}",
                    playerName = $"Runner{i}",
                });
                res.EnsureSuccessStatusCode();
                using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                return doc.RootElement.GetProperty("sessionToken").GetString()!;
            }).ToArray();

            string[] tokens = await Task.WhenAll(joins);
            Assert.Equal(72, tokens.Length);
            Assert.Equal(72, host.PlayersOnline);

            await Task.WhenAll(tokens.Select(async tok =>
            {
                HttpResponseMessage poll = await http.GetAsync($"/api/commands/poll?token={Uri.EscapeDataString(tok)}");
                poll.EnsureSuccessStatusCode();
            }));
        }
        finally
        {
            host.Stop();
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public async Task BotSimulator_JoinsAndStreamsSyncPackets()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-bot-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        int httpPort = GetFreeTcpPort();
        int udpPort = GetFreeUdpPort();
        string cfgPath = Path.Combine(tmp, "server-config.json");

        var cfg = new ServerConfig
        {
            ServerId = "bot-test",
            ServerName = "Scarlett Bot Test",
            InfoPort = httpPort,
            RelayPort = udpPort,
            MaxPlayers = 16,
            AdminApiKey = "bot-test-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        using var udp = new ScarlettUdpRelay();
        host.AttachUdpRelay(udp);
        host.Start(cfg);
        udp.Start(udpPort, host.WorldSync);
        try
        {
            host.WorldSync.UpsertEntityState("human-tester", 125.0, -340.0, 28.5, 1.2);
            host.Bot.Start(host, cfg, "TestBot3D");

            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline &&
                   (host.Bot.PacketsSent < 4 ||
                    !host.WorldSync.GetSnapshot().Entities.Any(e => e.PlayerId == BotSimulatorService.DefaultBotPlayerId)))
            {
                await Task.Delay(50);
            }

            Assert.True(host.Bot.IsRunning);
            Assert.True(host.Bot.PacketsSent >= 4);
            Assert.Contains(host.WorldSync.GetSnapshot().Entities, e => e.PlayerId == BotSimulatorService.DefaultBotPlayerId);
            Assert.Contains(host.GetOnlineSessions(), s => s.PlayerId == BotSimulatorService.DefaultBotPlayerId);

            host.Bot.Stop(host);
            Assert.False(host.Bot.IsRunning);
            Assert.DoesNotContain(host.WorldSync.GetSnapshot().Entities, e => e.PlayerId == BotSimulatorService.DefaultBotPlayerId);
        }
        finally
        {
            host.Bot.Stop(host);
            udp.Stop();
            host.Stop();
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public async Task UdpRelay_ForwardsChatAndEvents_And_AdminChatBroadcasts()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-chat-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        int httpPort = GetFreeTcpPort();
        int udpPort = GetFreeUdpPort();
        string cfgPath = Path.Combine(tmp, "server-config.json");

        var cfg = new ServerConfig
        {
            ServerId = "chat-test",
            ServerName = "Scarlett Chat Test",
            InfoPort = httpPort,
            RelayPort = udpPort,
            MaxPlayers = 16,
            AdminApiKey = "chat-test-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
            AllowLegacyTextProtocol = true,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        using var udp = new ScarlettUdpRelay();
        host.AttachUdpRelay(udp);
        host.Start(cfg);
        udp.Start(udpPort, host.WorldSync);
        try
        {
            using var peer1 = new System.Net.Sockets.UdpClient(0);
            using var peer2 = new System.Net.Sockets.UdpClient(0);
            var serverEp = new IPEndPoint(IPAddress.Loopback, udpPort);

            await peer1.SendAsync(Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("chat-p1", "Alice")), serverEp);
            await peer2.SendAsync(Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("chat-p2", "Bob")), serverEp);
            _ = await peer1.ReceiveAsync(); // WELCOME
            _ = await peer2.ReceiveAsync(); // WELCOME

            await peer1.SendAsync(Encoding.UTF8.GetBytes("CHAT:Alice|Hola mundo"), serverEp);
            string receivedChat = "";
            DateTime deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline && string.IsNullOrEmpty(receivedChat))
            {
                var res = await peer2.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
                string txt = Encoding.UTF8.GetString(res.Buffer);
                if (txt.StartsWith("CHAT:", StringComparison.Ordinal)) receivedChat = txt;
            }
            Assert.Equal("CHAT:Alice|Hola mundo", receivedChat);

            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };
            http.DefaultRequestHeaders.Add("X-Admin-Key", "chat-test-key");
            HttpResponseMessage adminRes = await http.PostAsJsonAsync("/api/admin/chat", new { sender = "[Admin]", message = "Bienvenidos" });
            adminRes.EnsureSuccessStatusCode();

            string adminBroadcast = "";
            deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline && string.IsNullOrEmpty(adminBroadcast))
            {
                var res = await peer1.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
                string txt = Encoding.UTF8.GetString(res.Buffer);
                if (txt.StartsWith("CHAT:[Admin]", StringComparison.Ordinal)) adminBroadcast = txt;
            }
            Assert.Equal("CHAT:[Admin]|Bienvenidos", adminBroadcast);

            HttpResponseMessage joinRes = await http.JoinAsync(new
            {
                playerId = "char-p1",
                playerName = "Marco",
                password = "",
                characterModel = "0x3D4B2FC9141785F8",
            });
            joinRes.EnsureSuccessStatusCode();

            using JsonDocument? joinDoc = await joinRes.Content.ReadFromJsonAsync<JsonDocument>();
            string tok = joinDoc!.RootElement.GetProperty("sessionToken").GetString()!;
            using JsonDocument prof = JsonDocument.Parse(await http.GetStringAsync($"/api/player/profile?token={tok}"));
            Assert.Equal("0x3D4B2FC9141785F8", prof.RootElement.GetProperty("characterModel").GetString());

            HttpResponseMessage bankDep = await http.PostAsJsonAsync("/api/economy/bank", new { sessionToken = tok, action = "deposit", amount = 2000 });
            bankDep.EnsureSuccessStatusCode();
            using JsonDocument depDoc = JsonDocument.Parse(await bankDep.Content.ReadAsStringAsync());
            Assert.True(depDoc.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(3000, depDoc.RootElement.GetProperty("cash").GetInt64());
            Assert.Equal(17000, depDoc.RootElement.GetProperty("bank").GetInt64());

            HttpResponseMessage buy1 = await http.PostAsJsonAsync("/api/economy/buy", new { sessionToken = tok, itemId = "sanchez" });
            buy1.EnsureSuccessStatusCode();
            using JsonDocument buy1Doc = JsonDocument.Parse(await buy1.Content.ReadAsStringAsync());
            Assert.True(buy1Doc.RootElement.GetProperty("ok").GetBoolean());
            Assert.False(buy1Doc.RootElement.GetProperty("alreadyOwned").GetBoolean());
            Assert.Equal(12000, buy1Doc.RootElement.GetProperty("cash").GetInt64() + buy1Doc.RootElement.GetProperty("bank").GetInt64());

            HttpResponseMessage buy2 = await http.PostAsJsonAsync("/api/economy/buy", new { sessionToken = tok, itemId = "sanchez" });
            buy2.EnsureSuccessStatusCode();
            using JsonDocument buy2Doc = JsonDocument.Parse(await buy2.Content.ReadAsStringAsync());
            Assert.True(buy2Doc.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(buy2Doc.RootElement.GetProperty("alreadyOwned").GetBoolean());
            Assert.Equal(12000, buy2Doc.RootElement.GetProperty("cash").GetInt64() + buy2Doc.RootElement.GetProperty("bank").GetInt64());

            HttpResponseMessage liveRes = await http.PostAsJsonAsync("/api/player/live", new { sessionToken = tok, cash = 2500, health = 140, x = 412.5, y = -910.25, z = 29.0 });
            liveRes.EnsureSuccessStatusCode();
            using JsonDocument profAfter = JsonDocument.Parse(await http.GetStringAsync($"/api/player/profile?token={Uri.EscapeDataString(tok)}"));
            JsonElement stAfter = profAfter.RootElement.GetProperty("stats");
            Assert.Equal(412.5, stAfter.GetProperty("posX").GetDouble());
            Assert.Contains("sanchez", stAfter.GetProperty("ownedVehicles").EnumerateArray().Select(v => v.GetString()));
        }
        finally
        {
            udp.Stop();
            host.Stop();
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public async Task WorldSyncAndUdpRelay_EnforcesSpatialScopeFriendlyFireAndRevive()
    {
        var world = new WorldSyncService();
        world.SetRules("freeroam", friendlyFire: false, scopeRadiusMeters: 100.0);
        Assert.Equal("freeroam", world.GameMode);
        Assert.False(world.FriendlyFire);
        Assert.False(world.IsPvpAllowed);
        Assert.Equal(100.0, world.ScopeRadiusMeters);
        string compact = world.SerializeCompactState();
        Assert.Contains("\"gameMode\":\"freeroam\"", compact);
        Assert.Contains("\"friendlyFire\":false", compact);
        Assert.Contains("\"scope\":100", compact);

        world.SetRules("deathmatch", friendlyFire: false, scopeRadiusMeters: 100.0);
        Assert.True(world.IsPvpAllowed);
        world.SetRules("freeroam", friendlyFire: false, scopeRadiusMeters: 100.0);

        int udpPort = GetFreeUdpPort();
        using var udp = new ScarlettUdpRelay();
        var sessions = new InMemorySessionAuthority();
        sessions.Grant("t1", "p-sender", "Sender");
        sessions.Grant("t2", "p-near", "Near");
        sessions.Grant("t3", "p-far", "Far");
        udp.Authority = sessions;
        udp.AllowLegacyText = true;
        udp.Start(udpPort, world);
        try
        {
            using var sender = new System.Net.Sockets.UdpClient(0);
            using var nearPeer = new System.Net.Sockets.UdpClient(0);
            using var farPeer = new System.Net.Sockets.UdpClient(0);
            var serverEp = new IPEndPoint(IPAddress.Loopback, udpPort);

            await sender.SendAsync(Encoding.UTF8.GetBytes("HELLO:t1"), serverEp);
            await nearPeer.SendAsync(Encoding.UTF8.GetBytes("HELLO:t2"), serverEp);
            await farPeer.SendAsync(Encoding.UTF8.GetBytes("HELLO:t3"), serverEp);
            _ = await sender.ReceiveAsync();
            _ = await nearPeer.ReceiveAsync();
            _ = await farPeer.ReceiveAsync();

            await sender.SendAsync(Encoding.UTF8.GetBytes("SYNC:p-sender|0|0|0|0|0|0|Sender|0"), serverEp);
            await nearPeer.SendAsync(Encoding.UTF8.GetBytes("SYNC:p-near|10|0|0|0|0|0|Near|0|0|0|0|0|1|0|0|0|-1|0x0|0x0|200"), serverEp);
            await farPeer.SendAsync(Encoding.UTF8.GetBytes("SYNC:p-far|500|0|0|0|0|0|Far|0"), serverEp);
            await Task.Delay(80);
            while (nearPeer.Available > 0) _ = await nearPeer.ReceiveAsync();
            while (farPeer.Available > 0) _ = await farPeer.ReceiveAsync();

            // 1. Spatial culling: burst 4 rapid SYNCs -> near gets 4, far gets throttled (<= 1)
            for (int i = 1; i <= 4; i++)
            {
                await sender.SendAsync(Encoding.UTF8.GetBytes($"SYNC:p-sender|{i}|0|0|0|0|0|Sender|0"), serverEp);
                await Task.Delay(25);
            }
            await Task.Delay(80);
            int nearCount = 0;
            while (nearPeer.Available > 0)
            {
                string txt = Encoding.UTF8.GetString((await nearPeer.ReceiveAsync()).Buffer);
                if (txt.StartsWith("SYNC:p-sender|", StringComparison.Ordinal)) nearCount++;
            }
            int farCount = 0;
            while (farPeer.Available > 0)
            {
                string txt = Encoding.UTF8.GetString((await farPeer.ReceiveAsync()).Buffer);
                if (txt.StartsWith("SYNC:p-sender|", StringComparison.Ordinal)) farCount++;
            }
            Assert.Equal(4, nearCount);
            Assert.True(farCount <= 1, $"Expected farPeer SYNC throttling, got {farCount}");

            // 2. FriendlyFire=false in freeroam blocks HIT
            await sender.SendAsync(Encoding.UTF8.GetBytes("HIT:p-sender|p-near|0x1234|40"), serverEp);
            await Task.Delay(80);
            Assert.Equal(0, nearPeer.Available);

            // 3. FriendlyFire=true allows HIT (clamped) & REVIVE works
            world.SetRules("freeroam", friendlyFire: true, scopeRadiusMeters: 100.0);
            await sender.SendAsync(Encoding.UTF8.GetBytes("HIT:p-sender|p-near|0x1234|999"), serverEp);
            await sender.SendAsync(Encoding.UTF8.GetBytes("REVIVE:p-sender|p-near"), serverEp);

            var nearMsgs = new List<string>();
            DateTime dl = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < dl && nearMsgs.Count < 2)
            {
                if (nearPeer.Available > 0)
                {
                    nearMsgs.Add(Encoding.UTF8.GetString((await nearPeer.ReceiveAsync()).Buffer));
                }
                else
                {
                    await Task.Delay(20);
                }
            }
            Assert.Contains("HIT:p-sender|p-near|0x1234|200", nearMsgs);
            Assert.Contains("REVIVE:p-sender|p-near", nearMsgs);

            // 4. OUTFIT forward; a kill announced by a client counts for nothing, a death after a relayed hit does
            await sender.SendAsync(Encoding.UTF8.GetBytes("OUTFIT:p-sender|0xA14F843D"), serverEp);
            await sender.SendAsync(Encoding.UTF8.GetBytes("EVENT:kill|Sender|Far"), serverEp);
            await Task.Delay(60);
            Assert.Empty(world.GetScoreboardSummary());
            byte[] nearDead = Encoding.UTF8.GetBytes("SYNC:p-near|10|0|0|0|0|0|Near|0|0|0|0|0|1|0|0|0|-1|0x0|0x0|0");
            await nearPeer.SendAsync(nearDead, serverEp);
            await Task.Delay(60);
            await nearPeer.SendAsync(nearDead, serverEp); // still dead: not a second kill

            var moreMsgs = new List<string>();
            dl = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < dl && moreMsgs.Count < 3)
            {
                if (nearPeer.Available > 0)
                    moreMsgs.Add(Encoding.UTF8.GetString((await nearPeer.ReceiveAsync()).Buffer));
                else
                    await Task.Delay(20);
            }
            Assert.Contains("OUTFIT:p-sender|0xA14F843D", moreMsgs);

            IReadOnlyList<PlayerScore> scores = world.GetScoreboardSummary();
            PlayerScore killerScore = Assert.Single(scores, s => s.Player == "Sender");
            PlayerScore victimScore = Assert.Single(scores, s => s.Player == "Near");
            Assert.Equal(1, killerScore.Kills);
            Assert.Equal(0, killerScore.Deaths);
            Assert.Equal(1, victimScore.Deaths);

            // 5. SHOT forwarding obeys spatial scope (near gets it, far drops it)
            while (nearPeer.Available > 0) _ = await nearPeer.ReceiveAsync();
            while (farPeer.Available > 0) _ = await farPeer.ReceiveAsync();
            string shotPkt = "SHOT:p-sender|1.0|2.0|3.0|10.0|20.0|3.0|0x1234";
            await sender.SendAsync(Encoding.UTF8.GetBytes(shotPkt), serverEp);
            await Task.Delay(80);

            var nearShots = new List<string>();
            while (nearPeer.Available > 0)
                nearShots.Add(Encoding.UTF8.GetString((await nearPeer.ReceiveAsync()).Buffer));
            var farShots = new List<string>();
            while (farPeer.Available > 0)
                farShots.Add(Encoding.UTF8.GetString((await farPeer.ReceiveAsync()).Buffer));

            Assert.Contains(shotPkt, nearShots);
            Assert.DoesNotContain(shotPkt, farShots);
        }
        finally
        {
            udp.Stop();
        }
    }

    [Theory]
    [InlineData("off")]
    [InlineData("all")]
    public async Task BotSimulator_MultiBotVehicleAndPassengerSync_TracksPlayerVehNetId(string entities)
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-mbot-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        int httpPort = GetFreeTcpPort();
        int udpPort = GetFreeUdpPort();
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerId = "mbot-test",
            ServerName = "MultiBot Test",
            EntityAuthority = entities,
            InfoPort = httpPort,
            RelayPort = udpPort,
            MaxPlayers = 32,
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        using var udp = new ScarlettUdpRelay();
        var said = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        host.Log += line => { lock (said) said.Add($"{clock.ElapsedMilliseconds} {line}"); };
        host.AttachUdpRelay(udp);
        host.Start(cfg);
        udp.Start(udpPort, host.WorldSync);
        try
        {
            host.WorldSync.UpsertEntityState("driver-p1", 100.0, 200.0, 25.0, 1.5, "0xC5D2D4E1", 12.0, seat: 0, vehicleNetId: 0x10203u);

            BotInstanceInfo? driverBot = host.Bot.SpawnBot(host, cfg, new BotSpawnRequest("DriverA", BotBehavior.DriveVehicle, "banshee", "none", 14.0, 0.02));
            BotInstanceInfo? passBot = host.Bot.SpawnBot(host, cfg, new BotSpawnRequest("CopilotB", BotBehavior.RidePlayerVehicle, "banshee", "WEAPON_PISTOL_M1899", 4.0, 0.02, "0x0", 2));
            Assert.NotNull(driverBot);
            Assert.NotNull(passBot);

            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                IReadOnlyList<BotInstanceInfo> active = host.Bot.GetActiveBots();
                if (active.Count == 2 && active.All(b => b.PacketsSent >= 3)
                    && active.Any(b => b.BotId == driverBot!.BotId && b.ActiveSeat == 0)
                    && active.Any(b => b.BotId == passBot!.BotId && b.ActiveSeat == 2 && b.VehicleNetId == 0x10203u))
                {
                    break;
                }
                await Task.Delay(50);
            }

            IReadOnlyList<BotInstanceInfo> list = host.Bot.GetActiveBots();
            Assert.Equal(2, list.Count);
            BotInstanceInfo drv = Assert.Single(list, b => b.BotId == driverBot!.BotId);
            BotInstanceInfo pas = Assert.Single(list, b => b.BotId == passBot!.BotId);
            lock (said) Assert.True(drv.ActiveSeat == 0 && pas.ActiveSeat == 2, $"{drv}\n{pas}\n{udp.FormatSnet2Stats()}\n{string.Join('\n', said)}");
            Assert.Equal(0, drv.ActiveSeat);
            Assert.True(drv.VehicleNetId != 0);
            Assert.Equal(2, pas.ActiveSeat);
            Assert.Equal(0x10203u, pas.VehicleNetId);

            Assert.True(host.Bot.TriggerBotEvent(pas.BotId, "kill", host));
            Assert.Contains(host.WorldSync.GetScoreboardSummary(), s => s.Player == "CopilotB" && s.Kills == 1);

            Assert.True(host.Bot.StopBot(drv.BotId, host));
            Assert.Single(host.Bot.GetActiveBots());
        }
        finally
        {
            host.Bot.Stop(host);
            udp.Stop();
            host.Stop();
            TestFolder.Delete(tmp);
        }
    }

    [Fact]
    public async Task ConsoleCommandProcessor_ExecutesWorldModeAndBotCommands()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-cmd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig { InfoPort = GetFreeTcpPort(), RelayPort = GetFreeUdpPort(), EnableMasterDirectory = false, AutoBackupEnabled = false };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            Assert.False(ConsoleCommandProcessor.TryExecute("hola mundo", host, cfg, cfgPath));
            Assert.True(ConsoleCommandProcessor.TryExecute("/weather storm", host, cfg, cfgPath));
            Assert.True(ConsoleCommandProcessor.TryExecute("/weather thunder", host, cfg, cfgPath));
            Assert.Equal("thunder", host.WorldSync.GetSnapshot().Weather);
            Assert.True(ConsoleCommandProcessor.TryExecute("/weather EXTRASUNNY", host, cfg, cfgPath));  // as in FiveM
            Assert.Equal(("sunny", "sunny"), (host.WorldSync.GetSnapshot().Weather, cfg.Weather));
            Assert.All(WorldSyncService.ValidWeathers, w => Assert.Equal(w, WorldSyncService.WeatherOf(w.ToUpperInvariant())));

            Assert.True(ConsoleCommandProcessor.TryExecute("/mode deathmatch", host, cfg, cfgPath));
            Assert.Equal("deathmatch", host.WorldSync.GameMode);

            Assert.True(ConsoleCommandProcessor.TryExecute("/ff off", host, cfg, cfgPath));
            Assert.False(host.WorldSync.FriendlyFire);

            Assert.True(ConsoleCommandProcessor.TryExecute("/time 21 45", host, cfg, cfgPath));
            WorldStateSnapshot snap = host.WorldSync.GetSnapshot();
            Assert.Equal(21, snap.GameHour);
            Assert.Equal(45, snap.GameMinute);

            Assert.True(ConsoleCommandProcessor.TryExecute("/bot squad", host, cfg, cfgPath));
            Assert.Equal(4, host.Bot.ActiveCount);
            await Task.Delay(80);
            Assert.True(ConsoleCommandProcessor.TryExecute("/bot clear", host, cfg, cfgPath));
            Assert.Equal(0, host.Bot.ActiveCount);
        }
        finally
        {
            host.Stop();
            await Task.Delay(80);
            try { Directory.Delete(tmp, recursive: true); } catch { /* ignore OS lock on temp */ }
        }
    }

    [Fact]
    public async Task MasterBackendClient_ChecksReachableAndImportsMods()
    {
        int port = GetFreeTcpPort();
        using var stub = new HttpListener();
        stub.Prefixes.Add($"http://127.0.0.1:{port}/");
        stub.Start();
        _ = Task.Run(async () =>
        {
            while (stub.IsListening)
            {
                try
                {
                    var ctx = await stub.GetContextAsync();
                    string path = ctx.Request.Url?.AbsolutePath ?? "/";
                    string json = path == "/api/catalog/mods"
                        ? "{\"schemaVersion\":1,\"mods\":[{\"id\":\"backend-mod\",\"name\":\"Backend Mod\",\"version\":\"1.2.0\",\"downloadUrl\":\"https://example.com/b.zip\",\"sha256\":\"deadbeef\"}]}"
                        : "{\"ok\":true,\"httpReachable\":true,\"latencyMs\":4,\"testedHost\":\"203.0.113.5\",\"infoPort\":27020,\"relayPort\":27019,\"serverName\":\"Test\",\"message\":\"Reachable in 4 ms\"}";
                    byte[] data = Encoding.UTF8.GetBytes(json);
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = data.Length;
                    await ctx.Response.OutputStream.WriteAsync(data);
                    ctx.Response.Close();
                }
                catch { break; }
            }
        });

        try
        {
            string url = $"http://127.0.0.1:{port}";
            BackendPortProbeResult probe = await MasterBackendClient.CheckPortsViaBackendAsync(url, new PortCheckAsk("203.0.113.5", 27020, 27019), CancellationToken.None);
            Assert.True(probe.Ok);
            Assert.True(probe.HttpReachable);
            Assert.Equal("203.0.113.5", probe.TestedHost);

            IReadOnlyList<ServerModEntry> mods = await MasterBackendClient.FetchBackendModsCatalogAsync(url, CancellationToken.None);
            ServerModEntry imported = Assert.Single(mods);
            Assert.Equal("backend-mod", imported.Id);
            Assert.Equal("1.2.0", imported.Version);
            Assert.Equal("deadbeef", imported.Sha256);
        }
        finally
        {
            stub.Stop();
        }
    }

    [Fact]
    public async Task ServerApiHost_EnforcesServerAuthoritativeEconomy_RejectingClientForgedCashAndVehicles()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-auth-econ-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Auth Econ Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{cfg.InfoPort}") };
            HttpResponseMessage joinRes = await http.JoinAsync(new
            {
                playerId = "tamper-p1",
                playerName = "TamperUser",
                password = "",
            });
            joinRes.EnsureSuccessStatusCode();
            using JsonDocument joinDoc = JsonDocument.Parse(await joinRes.Content.ReadAsStringAsync());
            Assert.True(joinDoc.RootElement.GetProperty("authoritativeEconomy").GetBoolean());
            string tok = joinDoc.RootElement.GetProperty("sessionToken").GetString()!;
            long initialCash = joinDoc.RootElement.GetProperty("stats").GetProperty("money").GetInt64();
            long initialBank = joinDoc.RootElement.GetProperty("stats").GetProperty("bank").GetInt64();

            // Attempt 1: forge cash via /api/player/live
            HttpResponseMessage liveForge = await http.PostAsJsonAsync("/api/player/live", new
            {
                sessionToken = tok,
                cash = 999_999_999L,
                health = 180,
                x = 120.5,
                y = -300.25,
                z = 14.0,
            });
            liveForge.EnsureSuccessStatusCode();

            // Attempt 2: forge cash, bank, level, and ownedVehicles via /api/player/sync
            HttpResponseMessage syncForge = await http.PostAsJsonAsync("/api/player/sync", new
            {
                sessionToken = tok,
                stats = new
                {
                    money = 888_888_888L,
                    bank = 777_777_777L,
                    level = 999,
                    xp = 999999,
                    health = 175,
                    posX = 250.5,
                    posY = -410.0,
                    posZ = 18.0,
                    ownedVehicles = new[] { "forged_hypercar" },
                },
            });
            syncForge.EnsureSuccessStatusCode();

            using JsonDocument profDoc = JsonDocument.Parse(await http.GetStringAsync($"/api/player/profile?token={Uri.EscapeDataString(tok)}"));
            JsonElement stats = profDoc.RootElement.GetProperty("stats");
            Assert.Equal(initialCash, stats.GetProperty("money").GetInt64());
            Assert.Equal(initialBank, stats.GetProperty("bank").GetInt64());
            Assert.DoesNotContain("forged_hypercar", stats.GetProperty("ownedVehicles").EnumerateArray().Select(v => v.GetString()));
            Assert.Equal(250.5, stats.GetProperty("posX").GetDouble());
            Assert.Equal(175, stats.GetProperty("health").GetInt32());
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ServerApiHost_ServesSaveTemplateZip_WithSha256InInfoAndJoin()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-savetpl-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        string sampleZip = Path.Combine(tmp, "freeroam-100.zip");
        using (var fs = File.Create(sampleZip))
        using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("saves/0009000000000001/SARC0000/slot.dat");
            using Stream es = e.Open();
            es.Write(new byte[256]);
        }
        byte[] expectedBytes = File.ReadAllBytes(sampleZip);

        var cfg = new ServerConfig
        {
            ServerName = "Template Save Server",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        (bool ok, _, SaveTemplateInfo info) = host.SaveTemplate.SetTemplateFromFile(sampleZip);
        Assert.True(ok);
        Assert.True(info.HasTemplate);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{cfg.InfoPort}") };

            using JsonDocument infoDoc = JsonDocument.Parse(await http.GetStringAsync("/api/info"));
            Assert.Equal(info.Sha256, infoDoc.RootElement.GetProperty("saveTemplateSha256").GetString());
            Assert.Equal(expectedBytes.LongLength, infoDoc.RootElement.GetProperty("saveTemplateSize").GetInt64());

            HttpResponseMessage joinRes = await http.JoinAsync(new
            {
                playerId = "tpl-p1",
                playerName = "TplUser",
                password = "",
            });
            joinRes.EnsureSuccessStatusCode();
            using JsonDocument joinDoc = JsonDocument.Parse(await joinRes.Content.ReadAsStringAsync());
            Assert.Equal(info.Sha256, joinDoc.RootElement.GetProperty("saveTemplateSha256").GetString());

            using HttpResponseMessage dl = await http.GetAsync("/api/save-template");
            Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
            Assert.Equal(info.Sha256, dl.Headers.GetValues("X-Sha256").Single());
            Assert.Equal(expectedBytes, await dl.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AdminCommandQueue_LauncherPollDoesNotStealGameCommands()
    {
        var queue = new AdminCommandQueue();
        Assert.True(queue.Enqueue("p1", "teleport", new Dictionary<string, string> { ["x"] = "10", ["y"] = "20", ["z"] = "3" }));
        Assert.True(queue.Enqueue("p1", "godmode", new Dictionary<string, string> { ["enabled"] = "true" }));
        Assert.True(queue.Enqueue("p1", "announce", new Dictionary<string, string> { ["text"] = "Hola" }));

        var launcherPoll = queue.PollForLauncher("p1");
        Assert.Single(launcherPoll);
        Assert.Equal("announce", launcherPoll[0].Type);

        var gamePoll = queue.PollForPlayer("p1");
        Assert.Equal(3, gamePoll.Count);
        Assert.Contains(gamePoll, c => c.Type == "teleport");
        Assert.Contains(gamePoll, c => c.Type == "godmode");
        Assert.Contains(gamePoll, c => c.Type == "announce");
    }

    [Fact]
    public void AdminCommandQueue_DedupeTeleportReturnsFalse()
    {
        var queue = new AdminCommandQueue();
        var payload = new Dictionary<string, string> { ["x"] = "100", ["y"] = "200", ["z"] = "5" };
        Assert.True(queue.Enqueue("p1", "teleport", payload));
        Assert.False(queue.Enqueue("p1", "teleport", payload));

        var cmds = queue.PollForPlayer("p1");
        Assert.Single(cmds);
    }

    [Fact]
    public async Task TeleportAllOnline_SpreadsPlayersApart()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-tpall-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "TP All Spread Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{cfg.InfoPort}") };
            var r1 = await http.JoinAsync(new { playerId = "tp-p1", playerName = "Alice", password = "" });
            var r2 = await http.JoinAsync(new { playerId = "tp-p2", playerName = "Bob", password = "" });
            r1.EnsureSuccessStatusCode();
            r2.EnsureSuccessStatusCode();
            using var d1 = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
            using var d2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
            string tok1 = d1.RootElement.GetProperty("sessionToken").GetString()!;
            string tok2 = d2.RootElement.GetProperty("sessionToken").GetString()!;

            int sent = host.TeleportAllOnline(new WaypointEntry("wp1", "Airport", -1042.0, -2745.0, 3.6, "transport"));
            Assert.Equal(2, sent);

            // Launcher poll should see nothing for teleport and must NOT steal commands from game.
            using var l1 = JsonDocument.Parse(await http.GetStringAsync($"/api/commands/poll?token={Uri.EscapeDataString(tok1)}&consumer=launcher"));
            Assert.Equal(0, l1.RootElement.GetProperty("commands").GetArrayLength());

            using var g1 = JsonDocument.Parse(await http.GetStringAsync($"/api/commands/poll?token={Uri.EscapeDataString(tok1)}"));
            using var g2 = JsonDocument.Parse(await http.GetStringAsync($"/api/commands/poll?token={Uri.EscapeDataString(tok2)}"));
            var cmd1 = g1.RootElement.GetProperty("commands").EnumerateArray().Single();
            var cmd2 = g2.RootElement.GetProperty("commands").EnumerateArray().Single();

            double x1 = double.Parse(cmd1.GetProperty("payload").GetProperty("x").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
            double x2 = double.Parse(cmd2.GetProperty("payload").GetProperty("x").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
            Assert.NotEqual(x1, x2);
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void WorldCatalogService_MigratesLegacyAirportWaypointZ()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-wp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string wpPath = Path.Combine(tmp, "waypoints.json");
            File.WriteAllText(wpPath, """[{"Id":"airport_runway","Name":"International Airport","X":-1042.0,"Y":-2745.0,"Z":21.3,"Category":"transport"}]""");

            var catalog = new WorldCatalogService(tmp);
            WaypointEntry wp = Assert.Single(catalog.GetWaypoints());
            Assert.Equal(3.6, wp.Z, precision: 2);

            var reloaded = JsonSerializer.Deserialize<List<WaypointEntry>>(File.ReadAllText(wpPath));
            Assert.NotNull(reloaded);
            Assert.Equal(3.6, reloaded![0].Z, precision: 2);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ServerApiHost_HeadRequest_Returns200EmptyBody()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-head-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Head Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);
        using var host = new ServerApiHost(cfgPath);
        try
        {
            host.Start(cfg);
            using var http = new HttpClient();
            using var req = new HttpRequestMessage(HttpMethod.Head, $"http://localhost:{cfg.InfoPort}/");
            using HttpResponseMessage res = await http.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal(0, res.Content.Headers.ContentLength);
            Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ScarlettUdpRelay_RepeatedHello_PreservesPeerPositionAndPlayerId()
    {
        int port = GetFreeUdpPort();
        var world = new WorldSyncService();
        world.SetRules("freeroam", friendlyFire: false, scopeRadiusMeters: 50.0);
        using var relay = new ScarlettUdpRelay();
        var sessions = new InMemorySessionAuthority();
        sessions.Grant("tokA", "pA", "Alex");
        sessions.Grant("tokB", "pB", "Bro");
        relay.Authority = sessions;
        relay.AllowLegacyText = true;
        relay.Start(port, world);

        using var peerA = new System.Net.Sockets.UdpClient(0);
        using var peerB = new System.Net.Sockets.UdpClient(0);
        peerA.Client.ReceiveTimeout = 2000;
        peerB.Client.ReceiveTimeout = 2000;
        var relayEp = new IPEndPoint(IPAddress.Loopback, port);

        byte[] helloA = System.Text.Encoding.UTF8.GetBytes("HELLO:tokA");
        await peerA.SendAsync(helloA, relayEp);
        await peerA.ReceiveAsync(); // WELCOME
        byte[] syncA = System.Text.Encoding.UTF8.GetBytes("SYNC:pA|10.00|20.00|3.00|0.00|0|0|Alex|0|1");
        await peerA.SendAsync(syncA, relayEp);
        await Task.Delay(40);

        // Heartbeat HELLO every 5 s must not wipe pA's PlayerId/HasPos/X/Y/Z.
        await peerA.SendAsync(helloA, relayEp);
        await peerA.ReceiveAsync(); // WELCOME

        await peerB.SendAsync(System.Text.Encoding.UTF8.GetBytes("HELLO:tokB"), relayEp);
        await peerB.ReceiveAsync(); // WELCOME
        byte[] syncB = System.Text.Encoding.UTF8.GetBytes("SYNC:pB|1000.00|1000.00|3.00|0.00|0|0|Bro|0|1");
        await peerB.SendAsync(syncB, relayEp);
        await Task.Delay(40);

        // Even while pA is now far from pB, sending SYNC:pA should throttle at 2s (proving HasPos wasn't wiped).
        await peerA.SendAsync(syncA, relayEp);
        var recv1 = await peerB.ReceiveAsync();
        Assert.Contains("SYNC:pA", System.Text.Encoding.UTF8.GetString(recv1.Buffer));

        await peerA.SendAsync(syncA, relayEp);
        await Task.Delay(80);
        Assert.Equal(0, peerB.Available);
    }

    [Fact]
    public async Task WorldSyncAndConsole_PopulationDensityAndRandomCops_ClampsPersistsAndBroadcasts()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-pop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Pop Density Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "secret-pop-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            Assert.True(ConsoleCommandProcessor.TryExecute("/traffic off", host, cfg, cfgPath));
            Assert.True(ConsoleCommandProcessor.TryExecute("/peds low", host, cfg, cfgPath));
            Assert.True(ConsoleCommandProcessor.TryExecute("/cops off", host, cfg, cfgPath));

            WorldStateSnapshot snap = host.WorldSync.GetSnapshot();
            Assert.Equal(0.0, snap.TrafficDensity, precision: 2);
            Assert.Equal(0.4, snap.PedDensity, precision: 2);
            Assert.False(snap.RandomCops);

            string compact = host.WorldSync.SerializeCompactState();
            Assert.Contains("\"trafficDensity\":0", compact);
            Assert.Contains("\"pedDensity\":0.4", compact);
            Assert.Contains("\"randomCops\":false", compact);

            ServerConfig reloaded = ServerConfigStore.Load(cfgPath);
            Assert.Equal(0.0, reloaded.TrafficDensity, precision: 2);
            Assert.Equal(0.4, reloaded.PedDensity, precision: 2);
            Assert.False(reloaded.RandomCopsEnabled);

            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{cfg.InfoPort}") };
            http.DefaultRequestHeaders.Add("X-Admin-Key", "secret-pop-key");
            var res = await http.PostAsJsonAsync("/api/admin/world", new { trafficDensity = 9.0, pedDensity = -2.0, randomCops = true });
            res.EnsureSuccessStatusCode();

            WorldStateSnapshot afterApi = host.WorldSync.GetSnapshot();
            Assert.Equal(1.5, afterApi.TrafficDensity, precision: 2);
            Assert.Equal(0.0, afterApi.PedDensity, precision: 2);
            Assert.True(afterApi.RandomCops);
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AreaHostCoordinator_ClustersHysteresisMergeAndFailover()
    {
        var coord = new AreaHostCoordinator();
        DateTimeOffset now = DateTimeOffset.UtcNow;

        // 1. Solo real player (bot ignored) -> host with 0 followers.
        var solo = coord.Evaluate([
            new AreaPeerSample("pB", 0, 0, 3, now),
            new AreaPeerSample("scarlett-bot-1", 5, 5, 3, now),
        ], now);
        Assert.Single(solo);
        Assert.True(solo["pB"].IsHost);
        Assert.Equal("pB", solo["pB"].HostPlayerId);
        Assert.Equal(0, solo["pB"].FollowerCount);

        // 2. Second peer pA joins existing host pB <= 260 m -> established host pB keeps authority (no pop!), pA follows.
        var joined = coord.Evaluate([
            new AreaPeerSample("pA", 100, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now),
        ], now);
        Assert.True(joined["pB"].IsHost);
        Assert.Equal(1, joined["pB"].FollowerCount);
        Assert.False(joined["pA"].IsHost);
        Assert.Equal("pB", joined["pA"].HostPlayerId);

        // 3. Hysteresis: drift apart to 300 m (> 260 m join, <= 340 m leave) -> pA still follows pB!
        var hold = coord.Evaluate([
            new AreaPeerSample("pA", 300, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now),
        ], now);
        Assert.False(hold["pA"].IsHost);
        Assert.Equal("pB", hold["pA"].HostPlayerId);

        // 4. Beyond 340 m (360 m) -> splits into two solo hosts.
        var split = coord.Evaluate([
            new AreaPeerSample("pA", 360, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now),
        ], now);
        Assert.True(split["pA"].IsHost);
        Assert.True(split["pB"].IsHost);
        Assert.Equal(0, split["pA"].FollowerCount);
        Assert.Equal(0, split["pB"].FollowerCount);

        // 5. Merge: pC joins pB (pB hosts {pB,pC} = 2), then pA walks within 200 m -> pB keeps leadership of merged 3!
        coord.Evaluate([
            new AreaPeerSample("pA", 800, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now),
            new AreaPeerSample("pC", 50, 0, 3, now),
        ], now);
        var merged = coord.Evaluate([
            new AreaPeerSample("pA", 180, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now),
            new AreaPeerSample("pC", 50, 0, 3, now),
        ], now);
        Assert.True(merged["pB"].IsHost);
        Assert.Equal(2, merged["pB"].FollowerCount);
        Assert.Equal("pB", merged["pA"].HostPlayerId);
        Assert.Equal("pB", merged["pC"].HostPlayerId);

        // 6. Failover: pB goes stale (> 8 s) -> remaining cluster {pA,pC} elects pA deterministically.
        var failover = coord.Evaluate([
            new AreaPeerSample("pA", 180, 0, 3, now),
            new AreaPeerSample("pB", 0, 0, 3, now.AddSeconds(-12)),
            new AreaPeerSample("pC", 50, 0, 3, now),
        ], now);
        Assert.Equal(2, failover.Count);
        Assert.True(failover["pA"].IsHost);
        Assert.Equal("pA", failover["pC"].HostPlayerId);
    }

    [Fact]
    public void AreaHostCoordinator_PrefersDriverOverPassengerInSharedVehicle()
    {
        var coord = new AreaHostCoordinator();
        DateTimeOffset now = DateTimeOffset.UtcNow;

        // 1. Both on foot: pA < pB lexicographically, so pA starts as Host.
        var initial = coord.Evaluate([
            new AreaPeerSample("pA", 0, 0, 3, now),
            new AreaPeerSample("pB", 10, 0, 3, now),
        ], now);
        Assert.True(initial["pA"].IsHost);
        int epochBefore = initial["pA"].Epoch;

        // 2. pB enters driver seat (0) and pA enters passenger seat (1) in same vehicle -> pB immediately takes Host.
        var drivingShared = coord.Evaluate([
            new AreaPeerSample("pA", 12, 0, 3, now, Seat: 1, VehicleNetId: 0x1234),
            new AreaPeerSample("pB", 12, 0, 3, now, Seat: 0, VehicleNetId: 0x1234),
        ], now);
        Assert.True(drivingShared["pB"].IsHost);
        Assert.Equal("pB", drivingShared["pA"].HostPlayerId);
        Assert.True(drivingShared["pB"].Epoch > epochBefore);

        // 3. Even if pA's VehicleNetId briefly reads 0 while still seated as passenger, driver pB retains Host.
        var passengerTransientNetZero = coord.Evaluate([
            new AreaPeerSample("pA", 40, 0, 3, now, Seat: 1, VehicleNetId: 0),
            new AreaPeerSample("pB", 40, 0, 3, now, Seat: 0, VehicleNetId: 0x1234),
        ], now);
        Assert.True(passengerTransientNetZero["pB"].IsHost);
        Assert.Equal("pB", passengerTransientNetZero["pA"].HostPlayerId);

        // 4. Both exit on foot -> pB retains Host via hysteresis (no flapping back to pA).
        var exited = coord.Evaluate([
            new AreaPeerSample("pA", 42, 0, 3, now, Seat: -1, VehicleNetId: 0),
            new AreaPeerSample("pB", 40, 0, 3, now, Seat: -1, VehicleNetId: 0),
        ], now);
        Assert.True(exited["pB"].IsHost);
        Assert.Equal("pB", exited["pA"].HostPlayerId);

        // 5. Two solo drivers in distinct vehicles -> previous host pB retains Host via hysteresis.
        var soloDrivers = coord.Evaluate([
            new AreaPeerSample("pA", 42, 0, 3, now, Seat: 0, VehicleNetId: 1),
            new AreaPeerSample("pB", 40, 0, 3, now, Seat: 0, VehicleNetId: 2),
        ], now);
        Assert.True(soloDrivers["pB"].IsHost);
        Assert.Equal("pB", soloDrivers["pA"].HostPlayerId);
    }

    [Fact]
    public async Task WorldSyncAndConsole_SharedAmbientToggle_PersistsAndBroadcasts()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-amb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Ambient Sync Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "secret-amb-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            Assert.True(host.WorldSync.SharedAmbient);
            Assert.True(ConsoleCommandProcessor.TryExecute("/sharedtraffic off", host, cfg, cfgPath));
            Assert.False(host.WorldSync.SharedAmbient);
            Assert.Contains("\"sharedAmbient\":false", host.WorldSync.SerializeCompactState());
            Assert.False(ServerConfigStore.Load(cfgPath).SharedAmbientSync);

            Assert.True(ConsoleCommandProcessor.TryExecute("/sharedtraffic on", host, cfg, cfgPath));
            Assert.True(host.WorldSync.SharedAmbient);
            Assert.Contains("\"sharedAmbient\":true", host.WorldSync.SerializeCompactState());

            Assert.True(ConsoleCommandProcessor.TryExecute("/areahost", host, cfg, cfgPath));
        }
        finally
        {
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ScarlettUdpRelay_VoiceProximityRoutingAndMute_FiltersByDistanceAndModeration()
    {
        int port = GetFreeUdpPort();
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-voice-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Voice Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = port,
            VoiceProximityMeters = 35.0,
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
            AllowLegacyTextProtocol = true,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        using var relay = new ScarlettUdpRelay();
        host.AttachUdpRelay(relay);
        host.Start(cfg);
        relay.Start(port, host.WorldSync);

        try
        {
            using var pA = new System.Net.Sockets.UdpClient(0);
            using var pNear = new System.Net.Sockets.UdpClient(0);
            using var pFar = new System.Net.Sockets.UdpClient(0);
            pA.Client.ReceiveTimeout = 1500;
            pNear.Client.ReceiveTimeout = 1500;
            pFar.Client.ReceiveTimeout = 1500;
            var ep = new IPEndPoint(IPAddress.Loopback, port);

            await pA.SendAsync(System.Text.Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("pA", "A")), ep);
            await pNear.SendAsync(System.Text.Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("pNear", "Near")), ep);
            await pFar.SendAsync(System.Text.Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("pFar", "Far")), ep);
            await pA.ReceiveAsync();
            await pNear.ReceiveAsync();
            await pFar.ReceiveAsync();

            await pA.SendAsync(System.Text.Encoding.UTF8.GetBytes("SYNC:pA|0|0|3|0|0|0|A|0|1"), ep);
            await pNear.SendAsync(System.Text.Encoding.UTF8.GetBytes("SYNC:pNear|20|0|3|0|0|0|Near|0|1"), ep);
            await pFar.SendAsync(System.Text.Encoding.UTF8.GetBytes("SYNC:pFar|200|0|3|0|0|0|Far|0|1"), ep);
            await Task.Delay(80);
            while (pA.Available > 0) await pA.ReceiveAsync();
            while (pNear.Available > 0) await pNear.ReceiveAsync();
            while (pFar.Available > 0) await pFar.ReceiveAsync();

            // 1. Proximity (channel 0): pNear receives, pFar (> 35+12 m) does not.
            byte[] proxVoice = System.Text.Encoding.UTF8.GetBytes("VOICE:pA|1|0|AAAA");
            await pA.SendAsync(proxVoice, ep);
            var rxNear = await pNear.ReceiveAsync();
            Assert.Equal("VOICE:pA|1|0|AAAA", System.Text.Encoding.UTF8.GetString(rxNear.Buffer));
            await Task.Delay(80);
            Assert.Equal(0, pFar.Available);

            // 2. Radio (channel 1): both pNear and pFar receive.
            byte[] radioVoice = System.Text.Encoding.UTF8.GetBytes("VOICE:pA|2|1|BBBB");
            await pA.SendAsync(radioVoice, ep);
            Assert.Equal("VOICE:pA|2|1|BBBB", System.Text.Encoding.UTF8.GetString((await pNear.ReceiveAsync()).Buffer));
            Assert.Equal("VOICE:pA|2|1|BBBB", System.Text.Encoding.UTF8.GetString((await pFar.ReceiveAsync()).Buffer));

            // 3. Server /mute pA blocks relay & notifies VOICEMUTE:1, then /voice off disables voice in WORLD:.
            Assert.True(ConsoleCommandProcessor.TryExecute("/mute pA", host, cfg, cfgPath));
            Assert.Equal("VOICEMUTE:1", System.Text.Encoding.UTF8.GetString((await pA.ReceiveAsync()).Buffer));
            await pA.SendAsync(proxVoice, ep);
            await Task.Delay(80);
            Assert.Equal(0, pNear.Available);

            Assert.True(ConsoleCommandProcessor.TryExecute("/unmute pA", host, cfg, cfgPath));
            Assert.Equal("VOICEMUTE:0", System.Text.Encoding.UTF8.GetString((await pA.ReceiveAsync()).Buffer));

            Assert.True(ConsoleCommandProcessor.TryExecute("/voice off", host, cfg, cfgPath));
            Assert.False(host.WorldSync.VoiceEnabled);
            Assert.Contains("\"voiceEnabled\":false", host.WorldSync.SerializeCompactState());
        }
        finally
        {
            relay.Stop();
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ServerApiHost_CharacterAppearanceAndOutfitReplay_PersistsAndBroadcasts()
    {
        int port = GetFreeUdpPort();
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-char-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        var cfg = new ServerConfig
        {
            ServerName = "Creator Test",
            InfoPort = GetFreeTcpPort(),
            RelayPort = port,
            RequireInitialCharacterCreator = true,
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
            BaseResources = "-character",  // with the page, the game is not asked for its own menu: CharacterResourceTests
            AllowLegacyTextProtocol = true,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        using var relay = new ScarlettUdpRelay();
        host.AttachUdpRelay(relay);
        host.Start(cfg);
        relay.Start(port, host.WorldSync);

        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{cfg.InfoPort}") };
            HttpResponseMessage joinRes = await http.JoinAsync(new { playerId = "char-p1", playerName = "CreatorOne", password = "" });
            joinRes.EnsureSuccessStatusCode();
            string tok = JsonDocument.Parse(await joinRes.Content.ReadAsStringAsync()).RootElement.GetProperty("sessionToken").GetString()!;

            // First profile read reports characterCreated = false and requireCreator = true
            using JsonDocument profBefore = JsonDocument.Parse(await http.GetStringAsync($"/api/player/profile?token={Uri.EscapeDataString(tok)}"));
            Assert.False(profBefore.RootElement.GetProperty("characterCreated").GetBoolean());
            Assert.True(profBefore.RootElement.GetProperty("requireCreator").GetBoolean());
            Assert.Equal(ServerApiHost.CurrentServerVersion, profBefore.RootElement.GetProperty("serverVersion").GetString());
            Assert.Equal(ServerApiHost.CurrentProtocolVersion, profBefore.RootElement.GetProperty("protocolVersion").GetInt32());
            Assert.True(profBefore.RootElement.TryGetProperty("creatorSpawn", out JsonElement csEl));
            Assert.Equal(-822.0, csEl.GetProperty("x").GetDouble(), 1);
            Assert.Equal(-676.0, csEl.GetProperty("y").GetDouble(), 1);
            Assert.Equal(82.26, csEl.GetProperty("z").GetDouble(), 2);
            Assert.True(profBefore.RootElement.TryGetProperty("worldSpawn", out _));

            using JsonDocument infoDoc = JsonDocument.Parse(await http.GetStringAsync("/api/info"));
            Assert.Equal(ServerApiHost.CurrentServerVersion, infoDoc.RootElement.GetProperty("serverVersion").GetString());
            Assert.Equal(ServerApiHost.CurrentProtocolVersion, infoDoc.RootElement.GetProperty("protocolVersion").GetInt32());

            // Save full custom appearance with sanitization
            HttpResponseMessage saveRes = await http.PostAsJsonAsync("/api/player/appearance", new
            {
                sessionToken = tok,
                baseType = "lucia",
                modelHash = "0xD058819F",
                items = new[] { "0xA14F843D", "0xA14F843D", "invalid-hex", "0x614A7A58" },
                dirt = 1.8f,
                wetness = 0.35f,
                completed = true,
            });
            saveRes.EnsureSuccessStatusCode();

            using JsonDocument profAfter = JsonDocument.Parse(await http.GetStringAsync($"/api/player/profile?token={Uri.EscapeDataString(tok)}"));
            Assert.True(profAfter.RootElement.GetProperty("characterCreated").GetBoolean());
            JsonElement app = profAfter.RootElement.GetProperty("appearance");
            Assert.Equal("lucia", app.GetProperty("baseType").GetString());
            Assert.Equal(2, app.GetProperty("items").GetArrayLength());
            Assert.Equal(1.0, app.GetProperty("dirt").GetDouble(), 2);

            // Late-joining UDP peer receives cached multi-item OUTFIT packet on HELLO
            using var pLate = new System.Net.Sockets.UdpClient(0);
            pLate.Client.ReceiveTimeout = 1500;
            var ep = new IPEndPoint(IPAddress.Loopback, port);
            await pLate.SendAsync(System.Text.Encoding.UTF8.GetBytes("HELLO:" + host.RegisterInternalSession("late-p", "Late")), ep);
            Assert.StartsWith("WELCOME:", System.Text.Encoding.UTF8.GetString((await pLate.ReceiveAsync()).Buffer));
            string cachedOutfit = System.Text.Encoding.UTF8.GetString((await pLate.ReceiveAsync()).Buffer);
            Assert.StartsWith("OUTFIT:char-p1|0xA14F843D,0x614A7A58", cachedOutfit);

            // Admin /creator command resets & enqueues studio open
            Assert.True(ConsoleCommandProcessor.TryExecute("/creator char-p1", host, cfg, cfgPath));
            var cmds = host.Commands.PollForPlayer("char-p1");
            Assert.Contains(cmds, c => c.Type == "creator");
            Assert.False(host.Players.GetById("char-p1")!.Appearance.Completed);
        }
        finally
        {
            relay.Stop();
            host.Stop();
            await Task.Delay(50);
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LegacyCreatorSpawnAutoMigratesToScenicRooftop()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"scarlett-cfg-mig-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            string cfgPath = Path.Combine(tmp, "server-config.json");
            var legacy = new ServerConfig
            {
                CreatorSpawnX = 1752.0,
                CreatorSpawnY = -199.9,
                CreatorSpawnZ = 52.0,
                CreatorSpawnHeading = 2.6,
            };
            ServerConfigStore.Save(legacy, cfgPath);

            ServerConfig loaded = ServerConfigStore.Load(cfgPath);
            Assert.Equal(-822.0, loaded.CreatorSpawnX, 2);
            Assert.Equal(-676.0, loaded.CreatorSpawnY, 2);
            Assert.Equal(82.26, loaded.CreatorSpawnZ, 2);
            Assert.Equal(3.14159, loaded.CreatorSpawnHeading, 4);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ServerLogService_WritesMillisecondTimestampsToDiskLog()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"scarlett-log-ms-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var logSvc = new ServerLogService(tmp);
            LogEntry entry = logSvc.WriteLog("INFO", "sync", "probe-ms");
            string logPath = Path.Combine(tmp, "logs", $"server-{entry.Timestamp:yyyy-MM-dd}.log");
            Assert.True(File.Exists(logPath));
            string content = File.ReadAllText(logPath);
            Assert.Matches(@"\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}\] \[INFO\] \[sync\] probe-ms", content);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Snet2NodeCodecs_VehicleDamageRoundTripsAllEightTyresAndDeformZones()
    {
        byte[] zones = [10, 20, 30, 145, 210, 88, 255, 0];
        var src = new ScarlettServer.Services.Net.Snet2VehicleDamageNode(
            0x5EED1234u, 740, 615, 0xFF, 0x2A, 0x1F, zones);
        byte[] encoded = ScarlettServer.Services.Net.Snet2NodeCodecs.EncodeVehicleDamage(src);
        Assert.True(ScarlettServer.Services.Net.Snet2NodeCodecs.TryDecodeVehicleDamage(encoded, out var decoded));
        Assert.Equal(src.VehNetId, decoded!.VehNetId);
        Assert.Equal(src.EngineHp, decoded.EngineHp);
        Assert.Equal(src.BodyHp, decoded.BodyHp);
        Assert.Equal((byte)0xFF, decoded.TyreMask);
        Assert.Equal((byte)0x2A, decoded.DoorMask);
        Assert.Equal((byte)0x1F, decoded.WindowMask);
        Assert.Equal(zones, decoded.DeformZones);
    }

    private static int GetFreeUdpPort()
    {
        using var sock = new System.Net.Sockets.UdpClient(0);
        return ((IPEndPoint)sock.Client.LocalEndPoint!).Port;
    }
}
