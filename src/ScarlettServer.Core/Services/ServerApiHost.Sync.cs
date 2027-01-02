using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record WorldSyncInput(
    string? SessionToken,
    double X,
    double Y,
    double Z,
    double Heading,
    string? VehicleModel,
    double Speed);

internal sealed record AdminWorldUpdateInput(
    string? Weather,
    int? GameHour,
    int? GameMinute,
    int? TimeScale,
    string? GameMode = null,
    bool? FriendlyFire = null,
    double? ScopeRadiusMeters = null,
    double? TrafficDensity = null,
    double? PedDensity = null,
    bool? RandomCops = null,
    bool? SharedAmbient = null,
    bool? VoiceEnabled = null,
    double? VoiceProximityMeters = null,
    bool? RequireCreator = null);
internal sealed record AdminBotRequest(string? Action, string? Name);
internal sealed record AdminChatInput(string? Sender, string? Message);

public sealed partial class ServerApiHost
{
    public WorldSyncService WorldSync { get; }
    public ResourcePackService Resources { get; }
    public BotSimulatorService Bot { get; } = new();
    public ScarlettUdpRelay? UdpRelay { get; private set; }
    public bool MasterHeartbeatOk { get; private set; }
    public bool MasterHeartbeatVerified { get; private set; }
    public string MasterHeartbeatSummary { get; private set; } = "";

    public void AttachUdpRelay(ScarlettUdpRelay? relay)
    {
        if (UdpRelay is not null)
        {
            UdpRelay.PlayerLeft -= OnPlayerLeft;
            UdpRelay.RouteEnded -= OnRouteEnded;
            if (!ReferenceEquals(UdpRelay, relay)) UdpRelay.Authority = null;
        }
        UdpRelay = relay;
        if (relay is not null)
        {
            relay.Authority = this;
            relay.PlayerLeft += OnPlayerLeft;
            relay.RouteEnded += OnRouteEnded;
            relay.Suspicious += OnSuspicious;
        }
        ApplyRelayPolicy();
        if (relay is not null && VoiceBlocks is not null)
            relay.VoiceBlocks = VoiceBlocks;
    }

    private void AnnouncePlayerLeft(string playerId, string displayName)
    {
        if (!BotSimulatorService.IsBotId(playerId))
            BroadcastEvent("leave", string.IsNullOrWhiteSpace(displayName) ? playerId : displayName);
    }

    public async Task SendHeartbeatOnceAsync(CancellationToken ct)
    {
        if (!string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase))
        {
            MasterHeartbeatOk = false;
            MasterHeartbeatVerified = false;
            MasterHeartbeatSummary = "private";
            return;
        }

        string masterUrl = await MasterBackendClient.ResolveEffectiveBackendUrlAsync(_config.MasterServerUrl, ct);
        if (string.IsNullOrWhiteSpace(masterUrl))
        {
            MasterHeartbeatOk = false;
            MasterHeartbeatVerified = false;
            MasterHeartbeatSummary = "no-master";
            return;
        }

        using var notice = new HttpRequestMessage(HttpMethod.Post, masterUrl.TrimEnd('/') + "/api/heartbeat")
        {
            Content = JsonContent.Create(HubIntegration.BuildSignedHeartbeatPayload(BuildInfo(_config.PublicHost), udpProbeKeyHex: ProbeKeyHex), options: JsonOptions),
        };
        if (Hosted is { Pass.Length: > 0 } hosted) notice.Headers.TryAddWithoutValidation(Hosting.HostedMode.PassHeader, hosted.Pass);
        using HttpResponseMessage res = await Http.SendAsync(notice, ct);
        if (_config.UseGlobalBanlist)
            _ = await HubIntegration.RefreshGlobalBanlistAsync(masterUrl, Http, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            MasterHeartbeatOk = false;
            MasterHeartbeatVerified = false;
            MasterHeartbeatSummary = $"HTTP {(int)res.StatusCode}";
            EmitLog("WARN", "master", $"Master heartbeat rejected (HTTP {(int)res.StatusCode}): {body}");
            StateChanged?.Invoke();
            return;
        }

        bool verified = false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            verified = doc.RootElement.TryGetProperty("verifiedReachable", out JsonElement vr) && vr.GetBoolean();
            OutsideSaid(doc.RootElement);
        }
        catch { /* ignore malformed response */ }

        bool changed = !MasterHeartbeatOk || MasterHeartbeatVerified != verified;
        MasterHeartbeatOk = true;
        MasterHeartbeatVerified = verified;
        MasterHeartbeatSummary = verified ? "verified" : "listed";
        if (changed) StateChanged?.Invoke();
    }

    public void BroadcastEvent(string kind, string text)
    {
        string cleanKind = SanitizePipeField(kind);
        string cleanText = SanitizePipeField(text);
        if (string.IsNullOrWhiteSpace(cleanKind) || string.IsNullOrWhiteSpace(cleanText))
            return;

        UdpRelay?.BroadcastRaw($"EVENT:{cleanKind}|{cleanText}");
        EmitLog("INFO", "event", $"[{cleanKind}] {cleanText}");
    }

    public void SendHostChat(string sender, string message)
    {
        string cleanSender = SanitizePipeField(string.IsNullOrWhiteSpace(sender) ? "[Server]" : sender);
        string cleanMsg = SanitizePipeField(message);
        if (string.IsNullOrWhiteSpace(cleanMsg))
            return;

        if (cleanMsg.Length > 180)
            cleanMsg = cleanMsg[..180];

        UdpRelay?.BroadcastRaw($"CHAT:{cleanSender}|{cleanMsg}");
        EmitLog("INFO", "chat", $"{cleanSender}: {cleanMsg}");
    }

    private static string SanitizePipeField(string value)
        => value.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    public string RegisterInternalSession(string playerId, string username, byte[]? sessionPublicKey = null)
    {
        PlayerRecord rec = Players.UpsertOnJoin(playerId, username, "#3FBF7F", "Scarlett 3D Test Bot", "127.0.0.1");
        return OpenSession(rec, "127.0.0.1", sessionPublicKey ?? [], provenIdentity: true);
    }

    public void UnregisterInternalSession(string playerId)
    {
        bool removed = false;
        foreach (var kv in _sessions)
        {
            if (kv.Value.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase))
            {
                if (_sessions.TryRemove(kv.Key, out _)) removed = true;
            }
        }
        UdpRelay?.DisconnectPlayer(playerId, "session closed");
        if (removed) StateChanged?.Invoke();
    }

    private async Task<bool> HandleSyncAndResourceRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && path == "/api/world/state")
        {
            // Where each one is, only for who is inside.
            WorldStateSnapshot world = WorldSync.GetSnapshot();
            await WriteJsonAsync(ctx.Response, 200, TryResolveSession(null, ctx, out _) ? world : world with { Entities = [] });
            return true;
        }

        if (method == "POST" && path == "/api/world/sync")
        {
            WorldSyncInput? input = JsonSerializer.Deserialize<WorldSyncInput>(await BodyOf(ctx), JsonOptions);
            string? token = input?.SessionToken ?? ctx.Request.QueryString["token"];
            if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out ActiveSession? session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }

            session.LastSeenUtc = DateTimeOffset.UtcNow;
            if (input is not null)
                WorldSync.UpsertEntityState(session.PlayerId, input.X, input.Y, input.Z, input.Heading, input.VehicleModel, input.Speed);

            await WriteJsonAsync(ctx.Response, 200, new { ok = true, world = WorldSync.GetSnapshot() });
            return true;
        }

        if (method == "GET" && path == "/api/resources")
        {
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, resources = Resources.GetAll() });
            return true;
        }

        if (method == "GET" && path.StartsWith("/api/resources/download/", StringComparison.Ordinal))
        {
            string rest = path["/api/resources/download/".Length..];
            int slash = rest.IndexOf('/');
            if (slash <= 0 || slash >= rest.Length - 1)
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Expected /api/resources/download/{id}/{file}" });
                return true;
            }

            string id = Uri.UnescapeDataString(rest[..slash]);
            string relFile = Uri.UnescapeDataString(rest[(slash + 1)..]);
            string? fullPath = Resources.ResolveDownloadPath(id, relFile);
            if (fullPath is null)
            {
                await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Resource file not found." });
                return true;
            }

            await SendFileAsync(ctx, fullPath);
            return true;
        }

        return false;
    }

    private async Task<bool> HandleAdminWorldOrResourceAsync(HttpListenerContext ctx, string method, string path, string body)
    {
        if (method == "POST" && path == "/api/admin/world")
        {
            AdminWorldUpdateInput? req = JsonSerializer.Deserialize<AdminWorldUpdateInput>(body, JsonOptions);
            WorldStateSnapshot cur = WorldSync.GetSnapshot();
            string weather = req?.Weather ?? cur.WeatherSetting;
            int hour = req?.GameHour ?? cur.GameHour;
            int minute = req?.GameMinute ?? cur.GameMinute;
            int scale = req?.TimeScale ?? cur.TimeScale;

            if (req?.Weather is not null) WorldSync.SetWeather(weather);
            WorldSync.SetEnvironment(weather, hour, minute, scale);
            if (req?.GameMode is not null || req?.FriendlyFire is not null || req?.ScopeRadiusMeters is not null)
            {
                WorldSync.SetRules(
                    req.GameMode ?? cur.GameMode,
                    req.FriendlyFire ?? cur.FriendlyFire,
                    req.ScopeRadiusMeters ?? cur.ScopeRadiusMeters);
            }
            if (req?.GameMode is not null)
            {
                _config.GameMode = WorldSync.GameMode;
                ServerConfigStore.Save(_config, ConfigFilePath);
                FollowGameMode();
            }
            if (req?.TrafficDensity is not null || req?.PedDensity is not null || req?.RandomCops is not null || req?.SharedAmbient is not null || req?.VoiceEnabled is not null || req?.VoiceProximityMeters is not null)
            {
                WorldSync.SetPopulation(
                    req.TrafficDensity ?? cur.TrafficDensity,
                    req.PedDensity ?? cur.PedDensity,
                    req.RandomCops ?? cur.RandomCops,
                    req.SharedAmbient ?? cur.SharedAmbient);
                WorldSync.SetVoice(
                    req.VoiceEnabled ?? cur.VoiceEnabled,
                    req.VoiceProximityMeters ?? cur.VoiceProximityMeters);
                _config.TrafficDensity = WorldSync.TrafficDensity;
                _config.PedDensity = WorldSync.PedDensity;
                _config.RandomCopsEnabled = WorldSync.RandomCops;
                _config.SharedAmbientSync = WorldSync.SharedAmbient;
                _config.VoiceEnabled = WorldSync.VoiceEnabled;
                _config.VoiceProximityMeters = WorldSync.VoiceProximityMeters;
                ServerConfigStore.Save(_config, ConfigFilePath);
            }
            if (req?.RequireCreator is not null)
            {
                _config.RequireInitialCharacterCreator = req.RequireCreator.Value;
                ServerConfigStore.Save(_config, ConfigFilePath);
            }
            UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");
            Logs.WriteAudit(RemoteActor, "set_world", "*", $"{weather} {hour:00}:{minute:00} x{scale} mode={WorldSync.GameMode} ff={WorldSync.FriendlyFire} trf={WorldSync.TrafficDensity:0.00} peds={WorldSync.PedDensity:0.00} cops={WorldSync.RandomCops} amb={WorldSync.SharedAmbient}");
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, world = WorldSync.GetSnapshot(), areaHostSummary = UdpRelay?.AreaHost.FormatSummary() ?? "" });
            return true;
        }

        if (method == "POST" && path == "/api/admin/resources/reload")
        {
            IReadOnlyList<ResourceInfo> reloaded = Resources.ScanAndReload();
            CoreEconomy.ReloadFromResources(Resources);
            Logs.WriteAudit(RemoteActor, "resources_reload", "*", $"count={reloaded.Count}");
            EmitLog("INFO", "resources", $"Hot-reloaded {reloaded.Count} modular resources.");
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, count = reloaded.Count, resources = reloaded });
            return true;
        }

        if (method == "POST" && path == "/api/admin/bot")
        {
            AdminBotRequest? req = JsonSerializer.Deserialize<AdminBotRequest>(body, JsonOptions);
            string action = (req?.Action ?? "toggle").Trim().ToLowerInvariant();
            bool shouldRun = action switch
            {
                "start" => true,
                "stop" => false,
                _ => !Bot.IsRunning,
            };

            if (shouldRun) Bot.Start(this, _config, req?.Name);
            else Bot.Stop(this);

            Logs.WriteAudit(RemoteActor, "test_bot", Bot.BotPlayerId, shouldRun ? "started" : "stopped");
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                running = Bot.IsRunning,
                botName = Bot.BotName,
                packetsSent = Bot.PacketsSent,
                following = Bot.FollowingPlayerId,
            });
            return true;
        }

        if (method == "POST" && path == "/api/admin/chat")
        {
            AdminChatInput? req = JsonSerializer.Deserialize<AdminChatInput>(body, JsonOptions);
            string msg = req?.Message?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(msg))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Empty chat message." });
                return true;
            }
            string sender = string.IsNullOrWhiteSpace(req?.Sender) ? "[Admin]" : req.Sender.Trim();
            SendHostChat(sender, msg);
            Logs.WriteAudit(RemoteActor, "chat", sender, msg);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return true;
        }

        return false;
    }
}
