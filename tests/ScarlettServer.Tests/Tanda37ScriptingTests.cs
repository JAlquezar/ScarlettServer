using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using ScarlettServer.Services.State;
using ScarlettServer.Services.Storage;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Tanda37ScriptingTests
{
    private static string LocateServerRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ScarlettServer.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ScarlettServer repository root.");
    }

    [Fact]
    public void AcePermissionService_InheritanceWildcardsDenyAndPersistence_WorkSafely()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t37-ace-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string acePath = Path.Combine(tmp, "ace.json");

        try
        {
            var ace = new AcePermissionService(acePath);
            ace.AddPrincipal("identifier.alice", "group.mod");
            ace.AddPrincipal("group.admin", "group.superadmin");
            ace.AddPrincipal("group.superadmin", "group.admin"); // intentional cycle!
            ace.AddAce("group.mod", "command.*", allow: true);
            ace.AddAce("identifier.alice", "command.ban", allow: false); // more specific deny wins

            Assert.True(ace.IsAllowed("identifier.alice", "command.kick"));
            Assert.False(ace.IsAllowed("identifier.alice", "command.ban")); // cycle-safe + deny-wins
            Assert.True(ace.IsPlayerAllowed("alice", "player", "command.warn"));

            var reloaded = new AcePermissionService(acePath);
            Assert.True(reloaded.IsAllowed("identifier.alice", "command.kick"));
            Assert.False(reloaded.IsAllowed("identifier.alice", "command.ban"));
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void EventRateLimiter_EnforcesBurstRefillAndPayloadLimit()
    {
        var limiter = new EventRateLimiter();
        limiter.ConfigureEvent("chat:say", new EventRatePolicy(MaxPerSecond: 2.0, BurstCapacity: 3, MaxPayloadBytes: 128));

        long t0 = 1_000_000;
        Assert.True(limiter.TryConsume("p1", "chat:say", 32, t0).Allowed);
        Assert.True(limiter.TryConsume("p1", "chat:say", 32, t0).Allowed);
        Assert.True(limiter.TryConsume("p1", "chat:say", 32, t0).Allowed);

        EventRateDecision denied = limiter.TryConsume("p1", "chat:say", 32, t0);
        Assert.False(denied.Allowed);
        Assert.Equal("rate_limit_exceeded", denied.Reason);
        Assert.True(denied.RetryAfterMs > 0);

        // Advance 1000ms -> refills 2 tokens
        Assert.True(limiter.TryConsume("p1", "chat:say", 32, t0 + 1000).Allowed);
        Assert.True(limiter.TryConsume("p1", "chat:say", 32, t0 + 1000).Allowed);

        EventRateDecision big = limiter.TryConsume("p1", "chat:say", 512, t0 + 2000);
        Assert.False(big.Allowed);
        Assert.Equal("payload_too_large", big.Reason);
    }

    [Fact]
    public void ManifestParserAndServerCfgParser_ParseWithoutExecutionAndRejectTraversal()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t37-man-{Guid.NewGuid():N}");
        string resDir = Path.Combine(tmp, "legacy-fx");
        Directory.CreateDirectory(Path.Combine(resDir, "server"));
        Directory.CreateDirectory(Path.Combine(resDir, "stream"));

        try
        {
            File.WriteAllText(Path.Combine(resDir, "server", "init.lua"), "print('hi')");
            File.WriteAllBytes(Path.Combine(resDir, "stream", "car.zdr"), new byte[] { 1, 2, 3, 4 });
            File.WriteAllText(Path.Combine(resDir, "fxmanifest.lua"), """
                fx_version 'cerulean'
                game 'gta6'
                -- Ensure os.execute is NOT executed during static parsing
                os.execute("exit 99")
                author 'CleanRoom'
                version '1.4.2'
                server_scripts { 'server/*.lua', '../../secret.lua' }
                export 'DoThing'
                dependency 'scarlett-core'
                """);

            ParsedResourceManifest? parsed = ManifestParser.LoadFromFolder(resDir);
            Assert.NotNull(parsed);
            Assert.Equal("fxmanifest.lua", parsed!.SourceKind);
            Assert.Equal("1.4.2", parsed.Version);
            Assert.Single(parsed.ServerScripts);
            Assert.Equal("server/init.lua", parsed.ServerScripts[0]);
            Assert.Contains("DoThing", parsed.Exports);
            Assert.Contains("scarlett-core", parsed.Dependencies);
            Assert.Single(parsed.StreamAssets);
            Assert.Equal("stream/car.zdr", parsed.StreamAssets[0].RelativePath);

            ParsedServerCfg cfg = ServerCfgParser.Parse("""
                # comment
                sv_hostname "Scarlett Test City"
                sv_maxclients 64
                ensure scarlett-core
                ensure my-mod
                stop legacy-fx
                setr voice_range 35
                add_ace group.admin command.ban allow
                add_principal identifier.bob group.admin
                """);
            Assert.Equal("Scarlett Test City", cfg.Hostname);
            Assert.Equal(64, cfg.MaxClients);
            Assert.Equal(["scarlett-core", "my-mod"], cfg.EnsureResources);
            Assert.Equal(["legacy-fx"], cfg.StopResources);
            Assert.Equal("35", cfg.Convars["voice_range"]);
            Assert.Single(cfg.AceRules);
            Assert.Single(cfg.PrincipalLinks);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ResourceGraphAndConflicts_DetectOrderCyclesMissingAndStreamCollisions()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t37-graph-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tmp, "res-a", "stream"));
        Directory.CreateDirectory(Path.Combine(tmp, "res-b", "stream"));

        try
        {
            File.WriteAllText(Path.Combine(tmp, "res-a", "scarlett.toml"), """
                id = "res-a"
                provides = ["virtual-db"]
                exports = ["Ping"]
                server_exports = ["Ping"]
                """);
            File.WriteAllText(Path.Combine(tmp, "res-b", "scarlett.toml"), """
                id = "res-b"
                dependencies = ["virtual-db", "missing-mod"]
                """);
            File.WriteAllBytes(Path.Combine(tmp, "res-a", "stream", "shared_prop.zdr"), new byte[] { 10, 20 });
            File.WriteAllBytes(Path.Combine(tmp, "res-b", "stream", "shared_prop.zdr"), new byte[] { 30, 40 });

            ResourceValidationReport rep = ResourceConflictDetector.ValidateDirectory(tmp);
            Assert.False(rep.Ok);
            Assert.Contains(rep.Issues, i => i.Code == "missing_dependency" && i.ResourceId == "res-b");
            Assert.Contains(rep.Issues, i => i.Code == "stream_collision");
            Assert.Contains(rep.Issues, i => i.Code == "duplicate_export" && i.ResourceId == "res-a");

            var m1 = new ParsedResourceManifest { Id = "base", Provides = ["db"] };
            var m2 = new ParsedResourceManifest { Id = "jobs", Dependencies = ["db"] };
            var m3 = new ParsedResourceManifest { Id = "cyc1", Dependencies = ["cyc2"] };
            var m4 = new ParsedResourceManifest { Id = "cyc2", Dependencies = ["cyc1"] };
            DependencyResolutionResult graph = ResourceGraphResolver.ResolveStartOrder([m2, m1, m3, m4]);

            Assert.Equal(["base", "jobs"], graph.StartOrder.Select(x => x.Id).ToArray());
            Assert.Equal(["cyc1", "cyc2"], graph.CyclicResources);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void MessagePackCodec_RoundTripsVectorsJsonElementAndCollections()
    {
        using JsonDocument jdoc = JsonDocument.Parse("""{"name":"Scarlett","count":42,"ratio":1.5,"tags":["rp","ai"]}""");
        var payload = new object?[]
        {
            "hello",
            -17L,
            new ScarlettVec2(1.5f, -2.5f),
            new ScarlettVec3(1124.5f, -1480.2f, 4.2f),
            new ScarlettVec4(1f, 2f, 3f, 4f),
            new ScarlettQuat(0f, 0f, 0.707f, 0.707f),
            jdoc.RootElement.Clone(),
        };

        byte[] encoded = MessagePackCodec.Encode(payload);
        var decoded = Assert.IsType<List<object?>>(MessagePackCodec.Decode(encoded));
        Assert.Equal("hello", decoded[0]);
        Assert.Equal(-17L, decoded[1]);
        Assert.Equal(new ScarlettVec2(1.5f, -2.5f), Assert.IsType<ScarlettVec2>(decoded[2]));
        Assert.Equal(new ScarlettVec3(1124.5f, -1480.2f, 4.2f), Assert.IsType<ScarlettVec3>(decoded[3]));
        Assert.Equal(new ScarlettVec4(1f, 2f, 3f, 4f), Assert.IsType<ScarlettVec4>(decoded[4]));
        Assert.Equal(new ScarlettQuat(0f, 0f, 0.707f, 0.707f), Assert.IsType<ScarlettQuat>(decoded[5]));

        var obj = Assert.IsType<Dictionary<string, object?>>(decoded[6]);
        Assert.Equal("Scarlett", obj["name"]);
        Assert.Equal(42L, obj["count"]);
        Assert.Equal(1.5, Convert.ToDouble(obj["ratio"]), 3);
    }

    [Fact]
    public void NativeScriptRuntime_CfxLuaAndQuickJsInteropAndWatchdogs_WorkLive()
    {
        string repoRoot = LocateServerRepoRoot();
        var runtime = new NativeScriptRuntime();
        Assert.True(runtime.IsAvailable, $"scarlett_script native library must be built for Tanda 37 ({runtime.RuntimeVersion}).");

        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t37-vm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string jsResDir = Path.Combine(tmp, "js-shop");
        Directory.CreateDirectory(jsResDir);

        try
        {
            using var storage = new StructuredStorageService(tmp, forceFallback: true);
            var kvp = new KvpStoreService(storage);
            var bags = new StateBagService(storage);
            var ace = new AcePermissionService(Path.Combine(tmp, "ace.json"));
            ace.AddAce("identifier.staff1", "command.heal", allow: true);

            var logs = new List<string>();
            using var mgr = new ScriptHostManager(ace, bags, kvp, (lvl, cat, msg) =>
            {
                lock (logs) logs.Add($"{lvl}|{cat}|{msg}");
            }, runtime: runtime);

            // 1. Real CfxLua 5.4 resources/scarlett-core
            string coreDir = Path.Combine(repoRoot, "resources", "scarlett-core");
            ParsedResourceManifest coreMan = ManifestParser.LoadFromFolder(coreDir)!;
            Assert.True(mgr.StartResource(coreMan, coreDir));

            // Wait(50) coroutine should emit startup log on tick >= 60ms
            mgr.TickAll(0);
            mgr.TickAll(100);
            Assert.Contains(logs, l => l.Contains("CfxLua runtime active", StringComparison.Ordinal));
            Assert.Equal("0.08", bags.Get("global", "coreTaxRate")?.ValueJson);
            Assert.False(string.IsNullOrWhiteSpace(kvp.GetString("scarlett-core", "core:boot_hash")));

            Assert.True(mgr.TryCallExport("scarlett-core", "GetDefaultSpawn", MessagePackCodec.Encode(Array.Empty<object?>()), out byte[] spawnMp));
            var spawnVec = Assert.IsType<ScarlettVec3>(MessagePackCodec.Decode(spawnMp));
            Assert.Equal(1124.5f, spawnVec.X, 1);

            Assert.True(mgr.TryCallExport("scarlett-core", "ComputeTaxedPrice", MessagePackCodec.Encode(new object?[] { 1000 }), out byte[] priceMp));
            Assert.Equal(1080L, Convert.ToInt64(MessagePackCodec.Decode(priceMp)));

            // 2. Real CfxLua 5.4 resources/scarlett-compat
            string compatDir = Path.Combine(repoRoot, "resources", "scarlett-compat");
            ParsedResourceManifest compatMan = ManifestParser.LoadFromFolder(compatDir)!;
            Assert.True(mgr.StartResource(compatMan, compatDir));
            Assert.True(mgr.TryCallExport("scarlett-compat", "GetCompatVersion", MessagePackCodec.Encode(Array.Empty<object?>()), out byte[] compatVerMp));
            Assert.NotNull(MessagePackCodec.Decode(compatVerMp));

            // 3. QuickJS-ng resource calling CfxLua export across VMs + async Wait + sandbox check
            File.WriteAllText(Path.Combine(jsResDir, "scarlett.toml"), """
                id = "js-shop"
                dependencies = ["scarlett-core"]
                server_scripts = ["server.js"]
                exports = ["QuotePrice", "CheckSandbox"]
                """);
            File.WriteAllText(Path.Combine(jsResDir, "server.js"), """
                exports("QuotePrice", (raw) => {
                    const taxed = callExport("scarlett-core", "ComputeTaxedPrice", raw);
                    const pos = vector3(1, 2, 3);
                    return taxed + Math.round(pos.z);
                });
                exports("CheckSandbox", () => typeof require === "undefined" && typeof process === "undefined");
                (async () => {
                    await Wait(40);
                    console.log("js-shop ready " + IsPrincipalAceAllowed("identifier.staff1", "command.heal"));
                })();
                """);
            ParsedResourceManifest jsMan = ManifestParser.LoadFromFolder(jsResDir)!;
            Assert.True(mgr.StartResource(jsMan, jsResDir));
            mgr.TickAll(200);
            Assert.Contains(logs, l => l.Contains("js-shop ready true", StringComparison.Ordinal));

            Assert.True(mgr.TryCallExport("js-shop", "QuotePrice", MessagePackCodec.Encode(new object?[] { 1000 }), out byte[] quoteMp));
            Assert.Equal(1083L, Convert.ToInt64(MessagePackCodec.Decode(quoteMp)));
            Assert.True(mgr.TryCallExport("js-shop", "CheckSandbox", MessagePackCodec.Encode(Array.Empty<object?>()), out byte[] sbMp));
            Assert.Equal(true, MessagePackCodec.Decode(sbMp));

            // 4. Sandbox & CPU Watchdog trip checks in BOTH CfxLua and QuickJS-ng
            var tightLimits = new ScriptVmLimits(MaxMemoryBytes: 2UL * 1024 * 1024, MaxTickMs: 25, MaxInstructionsPerTick: 20_000, SandboxStrict: true);

            using (IScriptVm luaBad = runtime.CreateVm(ScriptEngineKind.CfxLua, "bad-lua", tightLimits, mgr))
            {
                Assert.True(luaBad.Eval("sandbox.lua", "assert(os == nil and io == nil and require == nil)", out string sbErr), sbErr);
                Assert.False(luaBad.Eval("loop.lua", "while true do end", out string loopErr));
                Assert.NotEmpty(loopErr);
                Assert.True(luaBad.GetStats().WatchdogTrips >= 1);
            }

            using (IScriptVm jsBad = runtime.CreateVm(ScriptEngineKind.QuickJs, "bad-js", tightLimits, mgr))
            {
                Assert.False(jsBad.Eval("loop.js", "while(true){}", out string jsLoopErr));
                Assert.NotEmpty(jsLoopErr);
                Assert.True(jsBad.GetStats().WatchdogTrips >= 1);
            }
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ResourceV2HttpEndpoints_ServeManifestFilesRateLimitAndAdminRoutes()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t37-http-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string demoRes = Path.Combine(tmp, "resources", "demo-pack");
        Directory.CreateDirectory(Path.Combine(demoRes, "stream"));

        byte[] zdrBytes = Encoding.UTF8.GetBytes("RAGE9_STREAM_TEST_PAYLOAD");
        string expectedSha = Convert.ToHexString(SHA256.HashData(zdrBytes)).ToLowerInvariant();
        File.WriteAllBytes(Path.Combine(demoRes, "stream", "prop_demo.zdr"), zdrBytes);
        File.WriteAllText(Path.Combine(demoRes, "server.lua"), """
            AddEventHandler("demo:ping", function(msg)
                SetStateBagValue("global", "lastDemoPing", tostring(source) .. ":" .. tostring(msg), true)
            end)
            """);
        File.WriteAllText(Path.Combine(demoRes, "scarlett.toml"), """
            id = "demo-pack"
            name = "Demo Pack"
            version = "1.0.0"
            auto_start = true
            client_distribute = true
            server_scripts = ["server.lua"]
            """);

        string cfgPath = Path.Combine(tmp, "server-config.json");
        int httpPort = GetFreeTcpPort();
        var cfg = new ServerConfig
        {
            InfoPort = httpPort,
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "t37-admin-key",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
            ClientScripts = false, // the previous engine and its limits
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.EventLimiter.ConfigureEvent("demo:ping", new EventRatePolicy(MaxPerSecond: 1.0, BurstCapacity: 1, MaxPayloadBytes: 1024));
        host.Start(cfg);

        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };

            // 1. /api/resources/manifest lists stream/.zdr + SHA-256
            using JsonDocument manDoc = JsonDocument.Parse(await http.GetStringAsync("/api/resources/manifest"));
            Assert.True(manDoc.RootElement.GetProperty("ok").GetBoolean());
            JsonElement demoEl = manDoc.RootElement.GetProperty("resources").EnumerateArray()
                .First(r => r.GetProperty("id").GetString() == "demo-pack");
            JsonElement assetEl = demoEl.GetProperty("assets").EnumerateArray()
                .First(a => a.GetProperty("path").GetString() == "stream/prop_demo.zdr");
            Assert.Equal(expectedSha, assetEl.GetProperty("sha256").GetString());

            // 2. /api/resources/file returns body + X-Sha256 and blocks traversal
            using HttpResponseMessage fileRes = await http.GetAsync("/api/resources/file/demo-pack/stream/prop_demo.zdr");
            Assert.Equal(HttpStatusCode.OK, fileRes.StatusCode);
            Assert.Equal(expectedSha, fileRes.Headers.GetValues("X-Sha256").Single());
            Assert.Equal(zdrBytes, await fileRes.Content.ReadAsByteArrayAsync());

            using HttpResponseMessage travRes = await http.GetAsync("/api/resources/file/demo-pack/..%2F..%2Fserver-config.json");
            Assert.Equal(HttpStatusCode.NotFound, travRes.StatusCode);

            // 3. Join -> trigger script event -> rate limit 429
            using HttpResponseMessage joinRes = await http.JoinAsync(new
            {
                playerId = "p-ev-1",
                playerName = "EvTester",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.OK, joinRes.StatusCode);
            using JsonDocument joinDoc = JsonDocument.Parse(await joinRes.Content.ReadAsStringAsync());
            string token = joinDoc.RootElement.GetProperty("sessionToken").GetString()!;

            using HttpResponseMessage ev1 = await http.PostAsJsonAsync("/api/events/trigger", new
            {
                sessionToken = token,
                eventName = "demo:ping",
                args = new object?[] { "hi" },
            });
            Assert.Equal(HttpStatusCode.OK, ev1.StatusCode);
            Assert.Equal("p-ev-1:hi", host.StateBags.Get("global", "lastDemoPing")?.ValueJson);

            using HttpResponseMessage ev2 = await http.PostAsJsonAsync("/api/events/trigger", new
            {
                sessionToken = token,
                eventName = "demo:ping",
                args = new object?[] { "flood" },
            });
            Assert.Equal((HttpStatusCode)429, ev2.StatusCode);

            // 4. Admin routes: validate, ACE, and scripts stats
            using var valReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/resources/validate");
            valReq.Headers.Add("X-Admin-Key", "t37-admin-key");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(valReq)).StatusCode);

            using var aceReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/ace")
            {
                Content = JsonContent.Create(new { action = "add_ace", principal = "identifier.p-ev-1", @object = "command.tp", allow = true }),
            };
            aceReq.Headers.Add("X-Admin-Key", "t37-admin-key");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(aceReq)).StatusCode);
            Assert.True(host.Ace.IsAllowed("identifier.p-ev-1", "command.tp"));

            using var statsReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/scripts/stats");
            statsReq.Headers.Add("X-Admin-Key", "t37-admin-key");
            using HttpResponseMessage statsRes = await http.SendAsync(statsReq);
            Assert.Equal(HttpStatusCode.OK, statsRes.StatusCode);
            using JsonDocument statsDoc = JsonDocument.Parse(await statsRes.Content.ReadAsStringAsync());
            Assert.True(statsDoc.RootElement.GetProperty("available").GetBoolean());
        }
        finally
        {
            host.Stop();
            try { Directory.Delete(tmp, recursive: true); } catch { }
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
