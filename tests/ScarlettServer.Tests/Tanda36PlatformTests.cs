using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;
using ScarlettServer.Services.State;
using ScarlettServer.Services.Storage;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Tanda36PlatformTests
{
    [Fact]
    public void CoreAndHeadless_HaveZeroWpfOrWinFormsAssemblyReferences()
    {
        Assembly coreAsm = typeof(ServerApiHost).Assembly;
        Assembly headlessAsm = typeof(ScarlettServer.Headless.Program).Assembly;

        foreach (Assembly asm in new[] { coreAsm, headlessAsm })
        {
            string[] refs = asm.GetReferencedAssemblies().Select(a => a.Name ?? "").ToArray();
            Assert.DoesNotContain(refs, r => r.Contains("PresentationFramework", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("PresentationCore", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("WindowsBase", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("System.Windows.Forms", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(refs, r => r.Contains("Microsoft.Win32.Registry", StringComparison.OrdinalIgnoreCase));
        }

        Assert.True(Version.Parse(ServerApiHost.CurrentServerVersion) >= new Version(2, 1, 0));
    }

    [Fact]
    public void AntiCheatV2_EnforcesEnvelopesExitGraceSnapBackPerVehAndParkedProtect()
    {
        var ac = new AntiCheatService();
        DateTimeOffset t0 = DateTimeOffset.UtcNow;

        // Initial position with "0" placeholder vehicle model still counts as OnFoot
        Assert.True(ac.EvaluateMovement("p1", 0, 0, 10, 0, -1, "0", nowUtc: t0).Accepted);
        Assert.False(ac.GetPlayerSnapshot("p1")!.InVehicle);

        // OnFoot supersonic spike (500 m in 1s) -> strike
        MovementCheckResult footBad = ac.EvaluateMovement("p1", 500, 0, 10, 0, -1, "", nowUtc: t0.AddSeconds(1));
        Assert.False(footBad.Accepted);
        Assert.Equal("speed_exceeded", footBad.Reason);
        Assert.Contains(ac.GetRecentViolations(), v => v.Kind == "onfoot_speed");
        Assert.Equal(1, footBad.Strikes);

        // Server TP registers PendingSnapBack -> in-flight old coords do NOT consume snapback prematurely
        ac.RegisterServerTeleport("p1", 2500, 0, 20, "tp", t0.AddSeconds(2));
        MovementCheckResult inFlightRes = ac.EvaluateMovement("p1", 502, 0, 10, 0, -1, "", nowUtc: t0.AddSeconds(2.1));
        Assert.True(inFlightRes.Accepted);
        Assert.Equal("awaiting_snapback", inFlightRes.Reason);
        Assert.False(inFlightRes.ConsumedSnapBack);
        Assert.True(ac.GetPlayerSnapshot("p1")!.PendingSnapBack);

        MovementCheckResult snapRes = ac.EvaluateMovement("p1", 2500, 0, 20, 0, -1, "", nowUtc: t0.AddSeconds(2.5));
        Assert.True(snapRes.Accepted);
        Assert.True(snapRes.ConsumedSnapBack);
        Assert.Equal(1, snapRes.Strikes);

        // Fast ground car within GroundVehicle envelope -> accepted
        Assert.True(ac.EvaluateMovement("p1", 2505, 0, 20, 0x101u, 0, "cheetah2", nowUtc: t0.AddSeconds(3)).Accepted);
        Assert.True(ac.EvaluateMovement("p1", 2575, 0, 20, 0x101u, 0, "cheetah2", nowUtc: t0.AddSeconds(4)).Accepted);

        // Exit-only grace (<=2s after exiting car) tolerates high residual momentum without strike
        MovementCheckResult exitGrace = ac.EvaluateMovement("p1", 2635, 0, 20, 0, -1, "", nowUtc: t0.AddSeconds(4.8));
        Assert.True(exitGrace.Accepted);
        Assert.True(exitGrace.UsedGrace);

        // After exit grace expires (>2s), sustained on-foot speedhack fails
        MovementCheckResult afterGrace = ac.EvaluateMovement("p1", 2800, 0, 20, 0, -1, "", nowUtc: t0.AddSeconds(7.2));
        Assert.False(afterGrace.Accepted);
        Assert.Equal(2, afterGrace.Strikes);

        // Air vehicle envelope allows 190 m/s
        Assert.True(ac.EvaluateMovement("p1", 2802, 0, 100, 0x202u, 0, "lazer", true, t0.AddSeconds(8)).Accepted);
        Assert.True(ac.EvaluateMovement("p1", 2990, 0, 150, 0x202u, 0, "lazer", true, t0.AddSeconds(9)).Accepted);
        // And who goes with them, whose game does not say it. Of a car, neither.
        Assert.True(ac.EvaluateMovement("p2", 2988, 0, 150, 0x202u, 1, "1234", nowUtc: t0.AddSeconds(9)).Accepted);
        Assert.True(ac.EvaluateMovement("p1", 3178, 0, 150, 0x202u, 0, "1234", true, t0.AddSeconds(10)).Accepted);
        Assert.True(ac.EvaluateMovement("p2", 3366, 0, 150, 0x202u, 1, "1234", nowUtc: t0.AddSeconds(11)).Accepted);
        Assert.False(ac.EvaluateMovement("p1", 3560, 0, 150, 0x202u, 0, "1234", false, t0.AddSeconds(12)).Accepted);

        // Parked vehicle protection <=160m observer in same bucket
        var observers = new List<(string, double, double, double, int)>
        {
            ("obs1", 100, 0, 10, 0),
        };
        Assert.True(ac.IsParkedVehicleProtected(0x777u, 150, 0, 10, 0, observers, out int count));
        Assert.Equal(1, count);
        Assert.False(ac.IsParkedVehicleProtected(0x777u, 500, 0, 10, 0, observers, out int farCount));
        Assert.Equal(0, farCount);

        // Anti-godmode triggers after 5 absorbed hits with zero HP drop
        ac.ObserveHealth("victim1", 100, 0);
        for (int i = 0; i < 4; i++)
            Assert.False(ac.RecordValidatedHit("victim1", 25, t0.AddSeconds(10 + i * 0.2)));
        Assert.True(ac.RecordValidatedHit("victim1", 25, t0.AddSeconds(11)));
    }

    [Fact]
    public void LagCompensation_InterpolatesRewindPoseAndRespectsMaxRewindAndBuckets()
    {
        var lag = new LagCompensationService();
        lag.RecordPose("victim", 0, 0, 0, 0, 1000);
        lag.RecordPose("victim", 100, 0, 0, 0, 1200);
        lag.RecordPose("attacker", 5, 0, 0, 0, 1200);

        Assert.True(lag.TryRewindPose("victim", 1100, out PoseSample rewound));
        Assert.InRange(rewound.X, 49.9, 50.1);

        // Victim is now at x=100, attacker has 200ms RTT (one-way 100ms rewind -> victim at x=50)
        Assert.True(lag.ValidateHitRange("attacker", "victim", 1200, 200, 60.0, out double dist));
        Assert.InRange(dist, 44.0, 46.0);

        // Different bucket fails hit validation
        lag.RecordPose("victim-studio", 5, 0, 0, 42, 1200);
        Assert.False(lag.ValidateHitRange("attacker", "victim-studio", 1200, 50, 100.0, out _));
    }

    [Fact]
    public async Task StrictCspWebAdmin_WorldPresets_RulesGate_And_ScarlettCoreResource()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t36-http-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        int httpPort = GetFreeTcpPort();
        var cfg = new ServerConfig
        {
            InfoPort = httpPort,
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "t36-secret-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };

            // 1. Strict CSP /admin + external CSS/JS/SVG assets
            using HttpResponseMessage adminRes = await http.GetAsync("/admin");
            Assert.Equal(HttpStatusCode.OK, adminRes.StatusCode);
            string csp = adminRes.Headers.GetValues("Content-Security-Policy").First();
            Assert.Contains("default-src 'self'", csp);
            string html = await adminRes.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<style>", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onclick=", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("style=", html, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/admin/app.css")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/admin/app.js")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/admin/icon.svg")).StatusCode);

            // 2. World Preset rp-starter enables Rules Gate and FriendlyFire=false
            using var presetReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/preset")
            {
                Content = JsonContent.Create(new { preset = "rp-starter" }),
            };
            presetReq.Headers.Add("X-Admin-Key", "t36-secret-key");
            using HttpResponseMessage presetRes = await http.SendAsync(presetReq);
            Assert.Equal(HttpStatusCode.OK, presetRes.StatusCode);
            Assert.False(host.WorldSync.FriendlyFire);
            Assert.True(cfg.RequireRulesAcceptance);

            // 3. Interactive Rules Gate: /api/join returns 428 until /api/rules/accept succeeds
            using HttpResponseMessage deniedJoin = await http.JoinAsync(new
            {
                playerId = "p-rp-1",
                playerName = "Alice",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal((HttpStatusCode)428, deniedJoin.StatusCode);
            using JsonDocument gateDoc = JsonDocument.Parse(await deniedJoin.Content.ReadAsStringAsync());
            string rulesVer = gateDoc.RootElement.GetProperty("rulesVersion").GetString()!;
            Assert.True(gateDoc.RootElement.GetProperty("rulesRequired").GetBoolean());

            using HttpResponseMessage acceptRes = await http.PostAsJsonAsync("/api/rules/accept", new { playerId = "p-rp-1", rulesVersion = rulesVer });
            Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);

            using HttpResponseMessage okJoin = await http.JoinAsync(new
            {
                playerId = "p-rp-1",
                playerName = "Alice",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.OK, okJoin.StatusCode);

            // 4. Economy extracted to scarlett-core: stopping resource returns 503, starting restores 200
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/economy/catalog")).StatusCode);
            using var stopResReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/resources/state")
            {
                Content = JsonContent.Create(new { id = "scarlett-core", running = false }),
            };
            stopResReq.Headers.Add("X-Admin-Key", "t36-secret-key");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(stopResReq)).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/economy/catalog")).StatusCode);

            using var startResReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/resources/state")
            {
                Content = JsonContent.Create(new { id = "scarlett-core", running = true }),
            };
            startResReq.Headers.Add("X-Admin-Key", "t36-secret-key");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(startResReq)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/economy/catalog")).StatusCode);
        }
        finally
        {
            host.Stop();
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Rcon_TcpAuthLockoutAndHttpExecution_WorksEndToEnd()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t36-rcon-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        int rconPort = GetFreeTcpPort();
        var cfg = new ServerConfig
        {
            InfoPort = GetFreeTcpPort(),
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "rcon-admin",
            RconEnabled = true,
            RconBindAddress = "127.0.0.1",
            RconPort = rconPort,
            RconPassword = "rcon-secret-password",
            BaseResources = "off",  // what they say when they start would come between the answers
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, rconPort);
            using var reader = new StreamReader(tcp.GetStream(), Encoding.UTF8);
            await using var writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };

            string? banner = await reader.ReadLineAsync();
            Assert.Contains("SCARLETT RCON", banner);

            await writer.WriteLineAsync("AUTH wrong");
            Assert.StartsWith("ERR AUTH_FAILED", await reader.ReadLineAsync());

            await writer.WriteLineAsync("AUTH rcon-secret-password");
            Assert.StartsWith("OK AUTHENTICATED", await reader.ReadLineAsync());

            await writer.WriteLineAsync("/weather thunder");
            string line1 = await reader.ReadLineAsync() ?? "";
            string line2 = await reader.ReadLineAsync() ?? "";
            Assert.Contains("thunder", line1, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("OK END", line2);
            Assert.Equal("thunder", host.WorldSync.GetSnapshot().Weather);

            await writer.WriteLineAsync("QUIT");
            Assert.Equal("BYE", await reader.ReadLineAsync());
        }
        finally
        {
            host.Stop();
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task DurableWebhookQueue_PersistsAcrossRestartAndRetriesOnFailure()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t36-wh-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string queueFile = Path.Combine(tmp, "webhook_queue.json");
        var cfg = new ServerConfig { ServerName = "WebhookSrv", DiscordWebhookUrl = "https://discord.example/hook", WebhookOnModeration = true };

        try
        {
            var q1 = new DurableWebhookQueue(queueFile, (_, _) => Task.FromResult(new WebhookDeliveryResult(false, 429, 1, "rate limited")));
            Assert.True(q1.Enqueue(cfg, "ban", "Ban", "Player banned", 0xE23B4E));
            await q1.DrainDueOnceAsync(CancellationToken.None, DateTimeOffset.UtcNow);
            Assert.Equal(1, q1.PendingCount);
            Assert.Equal(1, q1.FailedAttemptCount);

            // Simulate server restart: reload persisted queue with healthy sender after backoff expires
            int calls = 0;
            var q2 = new DurableWebhookQueue(queueFile, (_, _) =>
            {
                calls++;
                return Task.FromResult(new WebhookDeliveryResult(true, 204));
            });
            Assert.Equal(1, q2.PendingCount);
            await q2.DrainDueOnceAsync(CancellationToken.None, DateTimeOffset.UtcNow.AddSeconds(5));
            Assert.Equal(1, calls);
            Assert.Equal(0, q2.PendingCount);
            Assert.Equal(1, q2.DeliveredCount);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void StaffGovernance_ShiftExpiryAndDualApproval_EnforceConstraints()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t36-staff-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var gov = new StaffGovernanceService(Path.Combine(tmp, "staff.json"));
            DateTimeOffset t0 = DateTimeOffset.UtcNow;

            gov.StartShift("mod-1", "mod", 30, "Owner", t0);
            Assert.Equal("mod", gov.GetActiveShiftRole("mod-1", t0.AddMinutes(10)));
            Assert.Null(gov.GetActiveShiftRole("mod-1", t0.AddMinutes(31)));

            StaffApprovalRequest req = gov.CreateApproval("ban", "cheater-9", "Speedhack", "mod-1");
            var selfAttempt = gov.ResolveApproval(req.Id, true, "mod-1");
            Assert.False(selfAttempt.Ok);
            Assert.Equal("self_approval_forbidden", selfAttempt.Code);

            var peerApproval = gov.ResolveApproval(req.Id, true, "admin-2", "Verified evidence");
            Assert.True(peerApproval.Ok);
            Assert.Equal("approved", peerApproval.Request?.Status);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void StructuredStorage_SqliteAndFallback_PersistKvpAndStateBags()
    {
        string tmpSqlite = Path.Combine(Path.GetTempPath(), $"srv-t36-sql-{Guid.NewGuid():N}");
        string tmpFallback = Path.Combine(Path.GetTempPath(), $"srv-t36-fb-{Guid.NewGuid():N}");
        try
        {
            using (var storage = new StructuredStorageService(tmpSqlite, forceFallback: false))
            {
                if (OperatingSystem.IsWindows())
                    Assert.Equal("sqlite3", storage.BackendName);

                var kvp = new KvpStoreService(storage);
                kvp.SetString("scarlett-core", "zone:downtown:tax", "0.08");
                kvp.SetInt("scarlett-core", "zone:downtown:cap", 250);
                Assert.Equal(2, kvp.FindPrefix("scarlett-core", "zone:").Count);
                Assert.Equal(250, kvp.GetInt("scarlett-core", "zone:downtown:cap"));

                var bags = new StateBagService(storage);
                var b1 = bags.Set("global", "weatherLocked", "true");
                var b2 = bags.Set("global", "weatherLocked", "false");
                Assert.Equal(2, b2.Version);
                Assert.Equal("false", bags.Get("global", "weatherLocked")?.ValueJson);
            }

            // Reload from disk verifies SQLite persistence
            using (var reopened = new StructuredStorageService(tmpSqlite, forceFallback: false))
            {
                var kvp2 = new KvpStoreService(reopened);
                Assert.Equal("0.08", kvp2.GetString("scarlett-core", "zone:downtown:tax"));
                Assert.True(kvp2.Delete("scarlett-core", "zone:downtown:tax"));
                Assert.Null(kvp2.GetString("scarlett-core", "zone:downtown:tax"));

                var bags2 = new StateBagService(reopened);
                Assert.Equal(2, bags2.Get("global", "weatherLocked")?.Version);
            }

            // JSON Fallback backend matches the exact same contract
            using (var fb = new StructuredStorageService(tmpFallback, forceFallback: true))
            {
                Assert.Equal("json-fallback", fb.BackendName);
                var kvpFb = new KvpStoreService(fb);
                kvpFb.SetFloat("res1", "ratio", 1.75);
                Assert.Equal(1.75, kvpFb.GetFloat("res1", "ratio")!.Value, 3);
            }
        }
        finally
        {
            try { Directory.Delete(tmpSqlite, recursive: true); } catch { }
            try { Directory.Delete(tmpFallback, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AntiCheatV2_GrantsRespawnGraceOnDeathAndHospitalTeleport()
    {
        var ac = new AntiCheatService();
        DateTimeOffset t0 = DateTimeOffset.UtcNow;

        Assert.True(ac.EvaluateMovement("p1", 100, 100, 10, 0, -1, "", nowUtc: t0).Accepted);
        ac.ObserveHealth("p1", 100, 0, t0);
        ac.ObserveHealth("p1", 0, 0, t0.AddSeconds(1));
        ac.ObserveHealth("p1", 100, 0, t0.AddSeconds(2));

        // Immediate hospital teleport (900 m) right after respawn is accepted cleanly
        MovementCheckResult respawnMove = ac.EvaluateMovement("p1", 1000, 100, 15, 0, -1, "", nowUtc: t0.AddSeconds(2.5));
        Assert.True(respawnMove.Accepted);
        Assert.Equal("respawn_grace", respawnMove.Reason);
        Assert.Equal(0, respawnMove.Strikes);

        // Once 4s post-respawn grace expires, a 900 m instant teleport is flagged
        MovementCheckResult afterGrace = ac.EvaluateMovement("p1", 1900, 100, 15, 0, -1, "", nowUtc: t0.AddSeconds(7.5));
        Assert.False(afterGrace.Accepted);
        Assert.Equal("speed_exceeded", afterGrace.Reason);
        Assert.Equal(1, afterGrace.Strikes);
    }

    [Fact]
    public void Snet2NodeStore_EgressBudgetIs512KiB_AndUpsertAppearanceItemsFeedsJoinSnapshot()
    {
        Assert.Equal(512 * 1024, Snet2NodeStore.DefaultEgressBudgetBytesPerSec);

        var store = new Snet2NodeStore();
        store.UpsertMovement(new Snet2MovementNode(
            "pA", 1, 10, 20, 30, 0, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 0x12345678UL, 0, 100, 0, 0, 0, 0, 0, 0, "PlayerA"));
        Snet2AppearanceNode node = store.UpsertAppearanceItems("pA", [0xAABB0011u, 0xCCDD0022u]);
        Assert.Equal(0x12345678UL, node.PedModel);
        Assert.Equal([0xAABB0011u, 0xCCDD0022u], node.OutfitItems);

        List<(byte Tag, byte[] Payload)> joinSnap = store.QueueJoinSnapshots("pB", 0);
        var apSnap = joinSnap.FirstOrDefault(s => s.Tag == (byte)Snet2Tag.NodeAppearance);
        Assert.NotNull(apSnap.Payload);
        Assert.True(Snet2NodeCodecs.TryDecodeAppearance(apSnap.Payload, out Snet2AppearanceNode decoded));
        Assert.Equal("pA", decoded.PlayerId);
        Assert.Equal(0x12345678UL, decoded.PedModel);
        Assert.Equal([0xAABB0011u, 0xCCDD0022u], decoded.OutfitItems);
    }

    [Fact]
    public void UdpRelay_CacheAndBroadcastOutfit_FeedsSnet2JoinSnapshots()
    {
        int udpPort = GetFreeUdpPort();
        using var relay = new ScarlettUdpRelay();
        string tmpDir = Path.Combine(Path.GetTempPath(), $"scarlett-relay-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tmpDir, "data"));
        try
        {
            relay.Start(udpPort, new WorldSyncService(), tmpDir);
            relay.CacheAndBroadcastOutfit("p1", "OUTFIT:p1|0x00112233,0x44556677");

            Assert.NotNull(relay.Snet2Transport);
            Assert.True(relay.Snet2Transport!.Nodes.HasAppearance("p1"));
            List<(byte Tag, byte[] Payload)> burst = relay.Snet2Transport.Nodes.QueueJoinSnapshots("late", 0);
            Assert.Contains(burst, b => b.Tag == (byte)Snet2Tag.NodeAppearance);
        }
        finally
        {
            relay.Stop();
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }

    private static int GetFreeTcpPort()
    {
        using var sock = new TcpListener(IPAddress.Loopback, 0);
        sock.Start();
        return ((IPEndPoint)sock.LocalEndpoint).Port;
    }

    private static int GetFreeUdpPort()
    {
        using var sock = new UdpClient(0);
        return ((IPEndPoint)sock.Client.LocalEndPoint!).Port;
    }
}
