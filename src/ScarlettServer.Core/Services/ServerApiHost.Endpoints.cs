using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed partial class ServerApiHost
{
    private async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        string path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
        if (string.IsNullOrEmpty(path)) path = "/";
        string method = ctx.Request.HttpMethod.ToUpperInvariant();

        try
        {
            if (method == "HEAD")
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentLength64 = 0;
                ctx.Response.Close();
                return;
            }
            if (await HandlePlatformPublicRoutesAsync(ctx, method, path))
                return;
            if (path.StartsWith("/api/admin/", StringComparison.Ordinal))
            {
                await HandleAdminApiAsync(ctx, method, path);
                return;
            }
            if (method == "GET" && path == "/api/info")
            {
                await WriteJsonAsync(ctx.Response, 200, BuildInfo(ResolveHostFromRequest(ctx.Request)));
                return;
            }
            if (await HandleWorldRoutesAsync(ctx, method, path))
                return;
            if (await HandleSyncAndResourceRoutesAsync(ctx, method, path))
                return;
            if (await HandleEconomyRoutesAsync(ctx, method, path))
                return;
            if (await HandleSaveTemplateRoutesAsync(ctx, method, path))
                return;
            if (method == "GET" && path == "/api/mods")
            {
                await WriteJsonAsync(ctx.Response, 200, new { enforce = _config.EnforceRequiredMods, mods = _config.RequiredMods });
                return;
            }
            if (method == "GET" && path.StartsWith("/api/mods/download/", StringComparison.Ordinal))
            {
                await HandleModDownloadAsync(ctx, path["/api/mods/download/".Length..]);
                return;
            }
            if (method == "POST" && path == "/api/join")
            {
                await HandleJoinAsync(ctx);
                return;
            }
            if (await HandleCharacterRoutesAsync(ctx, method, path))
                return;
            if (method == "GET" && path == "/api/commands/poll")
            {
                await HandleCommandsPollAsync(ctx);
                return;
            }
            if (_config.EnableMasterDirectory && method == "GET" && path == "/api/directory")
            {
                PruneAndCountDirectory();
                var servers = _directory.Values.Select(d => d.Info).ToList();
                if (string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase)
                    && !servers.Any(s => s.Id == _config.ServerId))
                {
                    servers.Insert(0, BuildInfo(ResolveHostFromRequest(ctx.Request)));
                }
                await WriteJsonAsync(ctx.Response, 200, new { updatedAt = DateTimeOffset.UtcNow, servers });
                return;
            }
            if (_config.EnableMasterDirectory && method == "POST" && path == "/api/heartbeat")
            {
                await HandleHeartbeatAsync(ctx);
                return;
            }

            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Not found" });
        }
        catch (Exception ex)
        {
            EmitLog("ERROR", "http", $"Request error ({path}): {ex.Message}");
            try { await WriteJsonAsync(ctx.Response, 500, new { ok = false, message = ex.Message }); }
            catch { /* response closed */ }
        }
    }

    private async Task HandleJoinAsync(HttpListenerContext ctx)
    {
        string clientIp = ctx.Request.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1";
        (bool allowedRate, int retrySec) = Gate.TryConsumeJoinAttempt(clientIp, _config.RateLimitPerMinute);
        if (!allowedRate)
        {
            EmitLog("WARN", "security", $"Rate limit excedido desde {clientIp}");
            await WriteJsonAsync(ctx.Response, 429, new
            {
                ok = false,
                retryAfterSeconds = retrySec,
                message = $"Demasiados intentos. Reintenta en {retrySec} s.",
            });
            return;
        }

        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        JoinRequestPayload? req = JsonSerializer.Deserialize<JoinRequestPayload>(await reader.ReadToEndAsync(), JsonOptions);

        string player = string.IsNullOrWhiteSpace(req?.PlayerName) ? "Player" : req.PlayerName.Trim();
        string playerId = string.IsNullOrWhiteSpace(req?.PlayerId) ? $"anon-{player.ToLowerInvariant()}" : req.PlayerId.Trim();

        if (_config.HasPassword && !PasswordHasher.Verify(_config.PasswordSalt, _config.PasswordHash, req?.Password ?? ""))
        {
            EmitLog("WARN", "auth", $"Contraseña incorrecta para '{player}' ({clientIp})");
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Contraseña incorrecta." });
            return;
        }

        BanRecord? ban = Moderation.FindActiveBan(playerId, clientIp);
        if (ban is not null)
        {
            string exp = ban.ExpiresUtc.HasValue ? $" (hasta {ban.ExpiresUtc:g} UTC)" : " (permanente)";
            EmitLog("WARN", "auth", $"Acceso denegado a '{player}' por ban {ban.Id}");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = $"Baneado: {ban.Reason}{exp}" });
            return;
        }

        if (_config.UseGlobalBanlist)
        {
            GlobalBanCacheEntry? gban = HubIntegration.FindGlobalBan(playerId, req?.PublicKeyHex);
            if (gban is not null)
            {
                EmitLog("WARN", "auth", $"Global Hub Ban bloqueó a '{player}' ({playerId}): {gban.Reason}");
                await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = $"Global Hub Ban: {gban.Reason}" });
                return;
            }
        }

        if (_config.RequireHubVerifiedIdentity
            && !HubIntegrationService.VerifyHubAttestation(
                playerId, player, req?.PublicKeyHex, req?.HubAttestationIssuedUtc ?? 0,
                req?.HubAttestationSignatureHex, _config.HubPublicKeyHex))
        {
            EmitLog("WARN", "auth", $"Bloqueado '{player}' ({playerId}): identidad global no verificada por el Hub.");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = "Hub-verified Ed25519 identity attestation is required." });
            return;
        }

        if (_config.EnableWhitelist && !Access.IsWhitelisted(playerId))
        {
            EmitLog("WARN", "whitelist", $"Bloqueado '{player}' ({playerId}) por no estar en whitelist.");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = "Servidor en modo Whitelist: tu PlayerId no está autorizado." });
            return;
        }

        if (_config.EnforceRequiredMods)
        {
            var installed = new HashSet<string>(req?.InstalledModIds ?? [], StringComparer.OrdinalIgnoreCase);
            var missing = _config.RequiredMods.Where(m => m.Required && !IsModPresent(m, installed)).ToList();
            if (missing.Count > 0)
            {
                await WriteJsonAsync(ctx.Response, 428, new
                {
                    ok = false,
                    message = $"Faltan {missing.Count} mods obligatorios del servidor.",
                    missingMods = missing,
                });
                return;
            }
        }

        if (_config.RequireRulesAcceptance && !string.IsNullOrWhiteSpace(_config.RulesText))
        {
            string rulesVer = RulesGateService.ComputeRulesVersion(_config.RulesText);
            if (!string.IsNullOrWhiteSpace(req?.RulesAcceptedVersion) &&
                string.Equals(req.RulesAcceptedVersion.Trim(), rulesVer, StringComparison.OrdinalIgnoreCase))
            {
                RulesGate.RecordAcceptance(playerId, rulesVer);
            }
            if (!RulesGate.IsAccepted(playerId, _config.RulesText))
            {
                await WriteJsonAsync(ctx.Response, 428, new
                {
                    ok = false,
                    rulesRequired = true,
                    rulesVersion = rulesVer,
                    rulesText = _config.RulesText,
                    acceptEndpoint = "/api/rules/accept",
                    message = "Accept server rules before joining.",
                });
                return;
            }
        }

        string role = Staff.GetActiveShiftRole(playerId) ?? Access.GetRole(playerId);
        int online = PruneAndCountOnline();
        if (!IsPlayerOnline(playerId) && online >= _config.MaxPlayers)
        {
            if (_config.EnableQueue)
            {
                (int pos, int total) = Gate.EnqueueOrRefresh(playerId, player, role);
                StateChanged?.Invoke();
                await WriteJsonAsync(ctx.Response, 202, new
                {
                    ok = false,
                    queued = true,
                    queuePosition = pos,
                    queueLength = total,
                    role,
                    message = $"Servidor lleno ({online}/{_config.MaxPlayers}). Posición en cola: {pos}/{total} (rol {role}).",
                });
                return;
            }

            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = $"Servidor lleno ({online}/{_config.MaxPlayers})." });
            return;
        }

        Gate.Remove(playerId);
        PlayerRecord rec = Players.UpsertOnJoin(playerId, player, req?.AvatarColor, req?.Bio, clientIp, req?.CharacterModel);
        string sessionToken = Guid.NewGuid().ToString("N");
        _sessions[sessionToken] = new ActiveSession
        {
            SessionToken = sessionToken,
            PlayerId = rec.PlayerId,
            Username = rec.Username,
            Ip = clientIp,
        };
        StateChanged?.Invoke();

        string host = ResolveHostFromRequest(ctx.Request);
        string relayAddress = $"{host}:{_config.RelayPort}";
        EmitLog("INFO", "join", $"'{rec.Username}' ({rec.PlayerId}, {role}) conectado -> {relayAddress}");
        BroadcastEvent("join", rec.Username);
        Webhooks.Enqueue(_config, "join", "Player Joined", $"**{rec.Username}** (`{role}`) joined via `{_config.TransportMode}`.", 0x3B82F6);

        SaveTemplateInfo tpl = SaveTemplate.GetInfo();
        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            message = "Acceso concedido.",
            sessionToken,
            role,
            transportMode = _config.TransportMode,
            relayAddress,
            roomCode = _config.RoomCode,
            motd = _config.Motd,
            serverName = _config.ServerName,
            stats = rec.Stats,
            requiredMods = _config.RequiredMods,
            saveTemplateSha256 = tpl.Sha256,
            saveTemplateSize = tpl.SizeBytes,
            saveTemplateName = tpl.FileName,
            authoritativeEconomy = true,
        });
    }

    private async Task HandlePlayerSyncAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        SyncStatsPayload? body = JsonSerializer.Deserialize<SyncStatsPayload>(await reader.ReadToEndAsync(), JsonOptions);
        string? token = body?.SessionToken ?? ctx.Request.QueryString["token"];

        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out ActiveSession? session))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Sesión inválida o expirada." });
            return;
        }

        session.LastSeenUtc = DateTimeOffset.UtcNow;
        if (body?.Stats is null)
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Faltan stats." });
            return;
        }

        // Server-authoritative economy: accept health and validated world position only;
        // ignore client-reported Money, Bank, Level, Xp, Inventory, or OwnedVehicles.
        PlayerRecord? updated = Players.MergeLiveSync(
            session.PlayerId,
            null,
            body.Stats.Health,
            body.Stats.PosX,
            body.Stats.PosY,
            body.Stats.PosZ);
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, stats = updated?.Stats });
    }

    private async Task HandleCommandsPollAsync(HttpListenerContext ctx)
    {
        DateTimeOffset kickCutoff = DateTimeOffset.UtcNow.AddMinutes(-2);
        foreach (var kv in _kickedTokens)
            if (kv.Value.At < kickCutoff) _kickedTokens.TryRemove(kv.Key, out _);

        string? token = ctx.Request.QueryString["token"];
        if (!string.IsNullOrWhiteSpace(token) && _kickedTokens.TryGetValue(token, out var kickInfo))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, kicked = true, reason = kickInfo.Reason });
            return;
        }

        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out ActiveSession? session))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, kicked = false, message = "Sesión expirada." });
            return;
        }

        session.LastSeenUtc = DateTimeOffset.UtcNow;
        bool isLauncher = string.Equals(ctx.Request.QueryString["consumer"], "launcher", StringComparison.OrdinalIgnoreCase);
        var cmds = isLauncher ? Commands.PollForLauncher(session.PlayerId) : Commands.PollForPlayer(session.PlayerId);
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, commands = cmds });
    }

    private async Task HandleModDownloadAsync(HttpListenerContext ctx, string rawFile)
    {
        string? safePath = ServerModsService.ResolveSafeModFile(_modsDir, Uri.UnescapeDataString(rawFile));
        if (safePath is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Mod no encontrado." });
            return;
        }

        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/octet-stream";
        ctx.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{Path.GetFileName(safePath)}\"");
        await using FileStream fs = File.OpenRead(safePath);
        ctx.Response.ContentLength64 = fs.Length;
        await fs.CopyToAsync(ctx.Response.OutputStream);
        ctx.Response.Close();
    }

    private async Task HandleHeartbeatAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        ServerInfoPayload? info = JsonSerializer.Deserialize<ServerInfoPayload>(await reader.ReadToEndAsync(), JsonOptions);
        if (info is null || string.IsNullOrWhiteSpace(info.Id))
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Payload inválido" });
            return;
        }

        string host = string.IsNullOrWhiteSpace(info.Host)
            ? (ctx.Request.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1")
            : info.Host;

        _directory[info.Id] = new DirectoryEntry { Info = info with { Host = host }, LastSeenUtc = DateTimeOffset.UtcNow };
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true });
    }

    private static bool IsModPresent(ServerModEntry mod, HashSet<string> installed)
    {
        if (!string.IsNullOrWhiteSpace(mod.Id) && installed.Contains(mod.Id)) return true;
        if (!string.IsNullOrWhiteSpace(mod.FileName))
        {
            if (installed.Contains(mod.FileName)) return true;
            if (installed.Contains(Path.GetFileNameWithoutExtension(mod.FileName))) return true;
        }
        return false;
    }

    private string ResolveHostFromRequest(HttpListenerRequest req)
    {
        if (!string.IsNullOrWhiteSpace(_config.PublicHost))
            return _config.PublicHost.Trim();

        string? hostHeader = req.UserHostName;
        if (!string.IsNullOrWhiteSpace(hostHeader))
        {
            int colon = hostHeader.LastIndexOf(':');
            return colon > 0 && !hostHeader.EndsWith(']') ? hostHeader[..colon] : hostHeader;
        }

        return "127.0.0.1";
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int status, object payload)
    {
        res.StatusCode = status;
        res.ContentType = "application/json; charset=utf-8";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }
}
