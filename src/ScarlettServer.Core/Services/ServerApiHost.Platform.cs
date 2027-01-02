using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.State;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services;

internal sealed record RulesAcceptInput(string? PlayerId, string? SessionToken, string? RulesVersion);

public sealed partial class ServerApiHost
{
    public StructuredStorageService Storage { get; private set; } = default!;
    public KvpStoreService Kvp { get; private set; } = default!;
    public StateBagService StateBags { get; private set; } = default!;
    public ScarlettCoreEconomyService CoreEconomy { get; private set; } = default!;
    public RulesGateService RulesGate { get; private set; } = default!;
    public DurableWebhookQueue Webhooks { get; private set; } = default!;
    public StaffGovernanceService Staff { get; private set; } = default!;
    public RconService Rcon { get; private set; } = default!;
    public HubIntegrationService HubIntegration { get; private set; } = default!;
    public LanDiscoveryResponder LanDiscovery { get; private set; } = default!;

    private void InitPlatformServices(string dataDir)
    {
        Storage = new StructuredStorageService(dataDir);
        Kvp = new KvpStoreService(Storage);
        StateBags = new StateBagService(Storage);
        CoreEconomy = new ScarlettCoreEconomyService();
        RulesGate = new RulesGateService(Path.Combine(dataDir, "rules_accepted.json"));
        Webhooks = new DurableWebhookQueue(Path.Combine(dataDir, "webhook_queue.json"));
        Staff = new StaffGovernanceService(Path.Combine(dataDir, "staff_governance.json"));
        Rcon = new RconService();
        HubIntegration = new HubIntegrationService(dataDir);
        LanDiscovery = new LanDiscoveryResponder();
        InitVoiceService(dataDir);
        InitWhitelistRequests(dataDir);
        InitResourcesV2(dataDir);
        UseBazaar();
    }

    private void StartPlatformServices()
    {
        Storage.EnsureInitialized();
        StateBags.ReloadFromStorage();
        WorldSync.SetEnvironment(_config.Weather, _config.GameHour, _config.GameMinute, _config.TimeScale);
        WorldSync.StartClock();
        WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        WorldSync.SetPopulation(_config.TrafficDensity, _config.PedDensity, _config.RandomCopsEnabled, _config.SharedAmbientSync);
        WorldSync.SetVoice(_config.VoiceEnabled, _config.VoiceProximityMeters);
        WorldSync.LiveMenus = _config.LiveMenus;
        WriteBaseResources();
        UpdateOfficials();
        Resources.Forget();
        Resources.ScanAndReload();
        TellReplaced();
        CoreEconomy.ReloadFromResources(Resources);
        if (UdpRelay is not null)
        {
            // The rules with strikes stay off: their data was full of false positives. See AntiCheatRecorder.
            UdpRelay.AntiCheat.Enabled = false;
            EmitLog("INFO", "host", $"[anticheat] mode={_config.AntiCheat}");
            UdpRelay.VoiceBlocks = VoiceBlocks;
            UdpRelay.Pvp = Pvp;
        }
        Webhooks.StartWorker();
        Rcon.StartTcp(this, _config, ConfigFilePath);
        StartResourcesV2();
        if (_config.EnableLanDiscovery)
            LanDiscovery.Start(_config.LanDiscoveryPort, () => BuildInfo(_config.PublicHost));
    }

    private void StopPlatformServices()
    {
        LanDiscovery.Stop();
        StopResourcesV2();
        Rcon.StopTcp();
        Webhooks.StopWorker();
        Storage.Close();
    }

    private void DisposePlatformServices()
    {
        LanDiscovery.Dispose();
        Watcher.Dispose();
        Scripts.Dispose();
        Rcon.Dispose();
        Webhooks.Dispose();
        Storage.Dispose();
    }

    private void EmitHttpBindWarning(string lanPrefix, string localPrefix)
    {
        if (ByOnePort)
        {
            EmitLog("INFO", "http", $"The web of the server is only open for this PC, and that is enough: people enter by the UDP port {_config.RelayPort}. To open it too, run as administrator: netsh http add urlacl url={lanPrefix} \"sddl=D:(A;;GX;;;WD)\"");
            return;
        }
        EmitLog("WARN", "http", $"Listening on {localPrefix} only (bind to {lanPrefix} refused).");
        if (OperatingSystem.IsWindows())
            EmitLog("WARN", "http", $"For LAN/Internet on Windows (Admin): netsh http add urlacl url={lanPrefix} \"sddl=D:(A;;GX;;;WD)\"");
        else
            EmitLog("WARN", "http", "Ensure port is >= 1024 or CAP_NET_BIND_SERVICE is granted on Linux/macOS.");
    }

    private void RegisterAntiCheatAdminEffect(string playerId, string type, Dictionary<string, string> payload)
    {
        if (UdpRelay is null) return;

        if (type == "teleport"
            && double.TryParse(payload.GetValueOrDefault("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            && double.TryParse(payload.GetValueOrDefault("y"), NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            && double.TryParse(payload.GetValueOrDefault("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            UdpRelay.ExpectTeleport(playerId, x, y, z, "teleport");
        }
        else if (type == "creator")
        {
            UdpRelay.ExpectTeleport(playerId, _config.CreatorSpawnX, _config.CreatorSpawnY, _config.CreatorSpawnZ, "creator");
        }
        else if (type == "godmode")
        {
            bool gm = payload.GetValueOrDefault("enabled")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true
                || payload.GetValueOrDefault("value") == "1";
            UdpRelay.AntiCheat.SetServerGodmode(playerId, gm);
            UdpRelay.Recorder.SetUntouchable(playerId, gm);
        }
    }

    private async Task<bool> HandlePlatformPublicRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && Hosted is null && (path == "/admin" || path == "/admin/app.css" || path == "/admin/app.js" || path == "/admin/icon.svg"))
        {
            (string content, string contentType) = path switch
            {
                "/admin/app.css" => (WebAdminAssets.RenderCss(), "text/css; charset=utf-8"),
                "/admin/app.js" => (WebAdminAssets.RenderJs(), "application/javascript; charset=utf-8"),
                "/admin/icon.svg" => (WebAdminAssets.RenderIconSvg(), "image/svg+xml; charset=utf-8"),
                _ => (WebAdminPanel.RenderHtml(), "text/html; charset=utf-8"),
            };

            byte[] bytes = Encoding.UTF8.GetBytes(content);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = contentType;
            ctx.Response.Headers["Content-Security-Policy"] = WebAdminPanel.ContentSecurityPolicy;
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
            return true;
        }

        if (method == "POST" && path == "/api/rules/accept")
        {
            RulesAcceptInput? req = JsonSerializer.Deserialize<RulesAcceptInput>(await BodyOf(ctx), JsonOptions);
            string? playerId = req?.PlayerId?.Trim();
            if (string.IsNullOrWhiteSpace(playerId) && TryResolveSession(req?.SessionToken, ctx, out ActiveSession active))
                playerId = active.PlayerId;

            if (string.IsNullOrWhiteSpace(playerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing playerId." });
                return true;
            }

            string currentVer = RulesGateService.ComputeRulesVersion(_config.RulesText);
            if (!string.IsNullOrWhiteSpace(req?.RulesVersion) &&
                !string.Equals(req.RulesVersion.Trim(), currentVer, StringComparison.OrdinalIgnoreCase))
            {
                await WriteJsonAsync(ctx.Response, 409, new { ok = false, rulesVersion = currentVer, message = "Rules version changed; refresh rules before accepting." });
                return true;
            }

            RulesAcceptanceRecord rec = RulesGate.RecordAcceptance(playerId, currentVer);
            Logs.WriteAudit("RulesGate", "accept_rules", rec.PlayerId, rec.RulesVersion);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = rec.PlayerId, rulesVersion = rec.RulesVersion, acceptedUtc = rec.AcceptedUtc });
            return true;
        }

        if (method == "GET" && path == "/api/statebags")
        {
            if (!TryResolveSession(null, ctx, out _) && !(_config.AdminApiKey is { Length: > 0 } key && ConstantTimeMatch(key, ctx.Request.Headers["X-Admin-Key"] ?? "")))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = I18n.T("str.api.session_invalid") });
                return true;
            }
            string bag = ctx.Request.QueryString["bag"] ?? "global";
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                bag,
                entries = StateBags.GetBag(bag, replicatedOnly: true),
            });
            return true;
        }

        if (await HandleVoicePublicRoutesAsync(ctx, method, path))
            return true;

        if (await HandleWhitelistPublicRoutesAsync(ctx, method, path))
            return true;

        return await HandleResourceV2PublicRoutesAsync(ctx, method, path);
    }
}
