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
            if (method == "GET" && path == "/api/info")
            {
                await WriteJsonAsync(ctx.Response, 200, BuildInfo(ResolveHostFromRequest(ctx.Request)));
                return;
            }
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
            if (method == "GET" && path == "/api/player/profile")
            {
                await HandlePlayerProfileAsync(ctx);
                return;
            }
            if (method == "POST" && path == "/api/player/sync")
            {
                await HandlePlayerSyncAsync(ctx);
                return;
            }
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
            Log?.Invoke($"[server] request error ({path}): {ex.Message}");
            try { await WriteJsonAsync(ctx.Response, 500, new { ok = false, message = ex.Message }); }
            catch { /* response closed */ }
        }
    }

    private async Task HandleJoinAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        JoinRequestPayload? req = JsonSerializer.Deserialize<JoinRequestPayload>(await reader.ReadToEndAsync(), JsonOptions);

        string player = string.IsNullOrWhiteSpace(req?.PlayerName) ? "Player" : req.PlayerName.Trim();
        string playerId = string.IsNullOrWhiteSpace(req?.PlayerId) ? $"anon-{player.ToLowerInvariant()}" : req.PlayerId.Trim();
        string clientIp = ctx.Request.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1";

        if (_config.HasPassword && !PasswordHasher.Verify(_config.PasswordSalt, _config.PasswordHash, req?.Password ?? ""))
        {
            Log?.Invoke($"[server] acceso denegado a '{player}' (contraseña incorrecta)");
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Contraseña incorrecta." });
            return;
        }

        BanRecord? ban = Moderation.FindActiveBan(playerId, clientIp);
        if (ban is not null)
        {
            string exp = ban.ExpiresUtc.HasValue ? $" (hasta {ban.ExpiresUtc:g} UTC)" : " (permanente)";
            Log?.Invoke($"[server] acceso denegado a '{player}' ({clientIp}) por ban {ban.Id}");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = $"Baneado: {ban.Reason}{exp}" });
            return;
        }

        if (_config.EnforceRequiredMods)
        {
            var installed = new HashSet<string>(req?.InstalledModIds ?? [], StringComparer.OrdinalIgnoreCase);
            var missing = _config.RequiredMods
                .Where(m => m.Required && !IsModPresent(m, installed))
                .ToList();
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

        int online = PruneAndCountOnline();
        if (!IsPlayerOnline(playerId) && online >= _config.MaxPlayers)
        {
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = $"Servidor lleno ({online}/{_config.MaxPlayers})." });
            return;
        }

        PlayerRecord rec = Players.UpsertOnJoin(playerId, player, req?.AvatarColor, req?.Bio, clientIp);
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
        Log?.Invoke($"[server] '{rec.Username}' ({rec.PlayerId}) conectado -> {relayAddress}");

        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            message = "Acceso concedido.",
            sessionToken,
            transportMode = _config.TransportMode,
            relayAddress,
            roomCode = _config.RoomCode,
            motd = _config.Motd,
            serverName = _config.ServerName,
            stats = rec.Stats,
            requiredMods = _config.RequiredMods,
        });
    }

    private async Task HandlePlayerProfileAsync(HttpListenerContext ctx)
    {
        string? playerId = ctx.Request.QueryString["playerId"];
        PlayerRecord? rec = string.IsNullOrWhiteSpace(playerId) ? null : Players.GetById(playerId);
        if (rec is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Jugador no registrado aún." });
            return;
        }

        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            playerId = rec.PlayerId,
            username = rec.Username,
            avatarColor = rec.AvatarColor,
            bio = rec.Bio,
            firstSeenUtc = rec.FirstSeenUtc,
            lastSeenUtc = rec.LastSeenUtc,
            connectionsCount = rec.ConnectionsCount,
            stats = rec.Stats,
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

        PlayerRecord? updated = Players.UpdateStats(session.PlayerId, body.Stats);
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, stats = updated?.Stats });
    }

    private async Task HandleCommandsPollAsync(HttpListenerContext ctx)
    {
        string? token = ctx.Request.QueryString["token"];
        if (!string.IsNullOrWhiteSpace(token) && _kickedTokens.TryRemove(token, out string? kickReason))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, kicked = true, reason = kickReason });
            return;
        }

        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out ActiveSession? session))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, kicked = false, message = "Sesión expirada." });
            return;
        }

        session.LastSeenUtc = DateTimeOffset.UtcNow;
        var cmds = Commands.PollForPlayer(session.PlayerId);
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, commands = cmds });
    }

    private async Task HandleModDownloadAsync(HttpListenerContext ctx, string rawFile)
    {
        string decoded = Uri.UnescapeDataString(rawFile);
        string? safePath = ServerModsService.ResolveSafeModFile(_modsDir, decoded);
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
        if (!string.IsNullOrWhiteSpace(mod.Id) && installed.Contains(mod.Id))
            return true;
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
