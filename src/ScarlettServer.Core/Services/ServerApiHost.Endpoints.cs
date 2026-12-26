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
            if (method == "GET" && path == "/api/join/challenge")
            {
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, challenge = _joinProofs.IssueChallenge(DateTimeOffset.UtcNow), protocolVersion = CurrentProtocolVersion });
                return;
            }
            if (method == "POST" && path == "/api/join")
            {
                await HandleJoinAsync(ctx);
                return;
            }
            if (method == "POST" && path == "/api/join/wait")
            {
                await HandleJoinWaitAsync(ctx);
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

            if (await TryResourceWebAsync(ctx, method))
                return;
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Not found" });
        }
        catch (Exception ex)
        {
            EmitLog("ERROR", "http", $"Request error ({path}): {ex.Message}");
            try { await WriteJsonAsync(ctx.Response, 500, new { ok = false, message = ex.Message }); }
            catch { /* response closed */ }
        }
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
