using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record AdminRoleRequest(string? PlayerId, string? Role);
internal sealed record AdminWhitelistRequest(string? PlayerId, string? Action, string? Note);
internal sealed record AdminKickRequest(string? PlayerId, string? Reason);
internal sealed record AdminBanRequest(string? PlayerId, string? Username, string? Ip, string? Reason, int? Hours, bool IncludeIp);
internal sealed record AdminBackupRequest(string? Note);
internal sealed record AdminAnnounceRequest(string? Text, string? Message);
internal sealed record AdminMuteRequest(string? PlayerId, bool Muted);

public sealed partial class ServerApiHost
{
    private async Task HandleAdminApiAsync(HttpListenerContext ctx, string method, string path)
    {
        if (string.IsNullOrWhiteSpace(_config.AdminApiKey))
        {
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = "API remota desactivada (sin AdminApiKey)." });
            return;
        }

        string supplied = ctx.Request.Headers["X-Admin-Key"] ?? "";
        if (!ConstantTimeMatch(_config.AdminApiKey, supplied))
        {
            EmitLog("WARN", "security", $"Intento fallido en API Admin ({path}) desde {ctx.Request.RemoteEndPoint?.Address}");
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "X-Admin-Key inválida." });
            return;
        }

        if (method == "GET" && path == "/api/admin/status")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                serverId = _config.ServerId,
                serverName = _config.ServerName,
                playersOnline = PlayersOnline,
                maxPlayers = _config.MaxPlayers,
                queueLength = Gate.QueueCount,
                whitelistEnabled = _config.EnableWhitelist,
                uniquePlayers = Players.Count,
                activeBans = Moderation.ActiveCount,
                botRunning = Bot.IsRunning,
                botPacketsSent = Bot.PacketsSent,
                botFollowing = Bot.FollowingPlayerId,
                mutedVoice = UdpRelay?.GetMutedVoicePlayers() ?? Array.Empty<string>(),
                sessions = GetOnlineSessions(),
                queue = Gate.Snapshot(),
            });
            return;
        }

        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        string body = await reader.ReadToEndAsync();

        if (method == "POST" && path == "/api/admin/role")
        {
            AdminRoleRequest? req = JsonSerializer.Deserialize<AdminRoleRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta playerId." });
                return;
            }
            string role = Access.SetRole(req.PlayerId, req.Role);
            Logs.WriteAudit("RemoteAPI", "set_role", req.PlayerId, role);
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = req.PlayerId, role });
            return;
        }

        if (method == "POST" && path == "/api/admin/whitelist")
        {
            AdminWhitelistRequest? req = JsonSerializer.Deserialize<AdminWhitelistRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta playerId." });
                return;
            }

            if (string.Equals(req.Action, "remove", StringComparison.OrdinalIgnoreCase))
            {
                Access.RemoveFromWhitelist(req.PlayerId);
                Logs.WriteAudit("RemoteAPI", "whitelist_remove", req.PlayerId);
            }
            else
            {
                Access.AddToWhitelist(req.PlayerId, req.Note);
                Logs.WriteAudit("RemoteAPI", "whitelist_add", req.PlayerId, req.Note ?? "");
            }
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, whitelistCount = Access.GetWhitelist().Count });
            return;
        }

        if (method == "POST" && path == "/api/admin/kick")
        {
            AdminKickRequest? req = JsonSerializer.Deserialize<AdminKickRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta playerId." });
                return;
            }
            KickPlayer(req.PlayerId, req.Reason ?? "Expulsado remotamente.", "RemoteAPI");
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return;
        }

        if (method == "POST" && path == "/api/admin/mute")
        {
            AdminMuteRequest? req = JsonSerializer.Deserialize<AdminMuteRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta playerId." });
                return;
            }
            if (req.Muted) UdpRelay?.MuteVoice(req.PlayerId);
            else UdpRelay?.UnmuteVoice(req.PlayerId);
            Logs.WriteAudit("RemoteAPI", req.Muted ? "mute_voice" : "unmute_voice", req.PlayerId, req.Muted ? "muted" : "unmuted");
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = req.PlayerId, muted = req.Muted });
            return;
        }

        if (method == "POST" && path == "/api/admin/creator")
        {
            await HandleAdminCreatorAsync(ctx, body);
            return;
        }

        if (method == "POST" && path == "/api/admin/ban")
        {
            AdminBanRequest? req = JsonSerializer.Deserialize<AdminBanRequest>(body, JsonOptions);
            if (req is null || (string.IsNullOrWhiteSpace(req.PlayerId) && string.IsNullOrWhiteSpace(req.Ip)))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta playerId o ip." });
                return;
            }
            TimeSpan? dur = req.Hours is > 0 ? TimeSpan.FromHours(req.Hours.Value) : null;
            BanRecord rec = BanPlayer(req.PlayerId, req.Username, req.Ip, req.Reason ?? "Baneado remotamente.", dur, req.IncludeIp, "RemoteAPI");
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, banId = rec.Id });
            return;
        }

        if (method == "POST" && path == "/api/admin/announce")
        {
            AdminAnnounceRequest? req = JsonSerializer.Deserialize<AdminAnnounceRequest>(body, JsonOptions);
            string msg = (req?.Text ?? req?.Message ?? "").Trim();
            if (string.IsNullOrWhiteSpace(msg))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Falta text." });
                return;
            }
            BroadcastAnnouncement(msg);
            Logs.WriteAudit("RemoteAPI", "announce", "*", msg);
            EmitLog("INFO", "announce", msg);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, message = msg });
            return;
        }

        if (method == "POST" && path == "/api/admin/backup")
        {
            AdminBackupRequest? req = JsonSerializer.Deserialize<AdminBackupRequest>(body, JsonOptions);
            ServerBackupEntry bk = ServerBackupService.CreateBackup(
                BaseDirectory, ConfigFilePath, req?.Note ?? "Backup vía API remota", _config.BackupRetentionCount);
            Logs.WriteAudit("RemoteAPI", "backup", bk.FileName, bk.Note);
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, fileName = bk.FileName, sizeBytes = bk.SizeBytes });
            return;
        }

        if (await HandleAdminBansAsync(ctx, method, path, body))
            return;
        if (await HandleAdminWorldOrResourceAsync(ctx, method, path, body))
            return;
        if (await HandleAdminPlatformOpsAsync(ctx, method, path, body))
            return;

        await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Endpoint admin no encontrado." });
    }

    private static bool ConstantTimeMatch(string expected, string supplied) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(supplied));
}
