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
    private const int MostAdminBytes = 8 << 20;
    private static readonly AsyncLocal<string?> _remoteActor = new();
    private readonly Security.FailedTries _adminTries = new();

    /// <summary>Who gives this order from outside, for the audit: a panel with several people says which one in X-Admin-Actor.</summary>
    private static string RemoteActor => _remoteActor.Value ?? "RemoteAPI";

    private static string? ActorFrom(string? header)
    {
        string name = new([.. (header ?? "").Trim().Take(48).Select(l => char.IsLetterOrDigit(l) || l is '.' or '-' or '_' or ':' or '#' ? l : '_')]);
        return name.Length == 0 ? null : name;
    }

    private async Task HandleAdminApiAsync(HttpListenerContext ctx, string method, string path)
    {
        // In a hosted server only the computer that runs it gives orders: the ones who come by the port of the game are players.
        if (Hosted is not null && CameByThePortOfTheGame(ctx))
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Not found" });
            return;
        }
        if (string.IsNullOrWhiteSpace(_config.AdminApiKey))
        {
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, message = I18n.T("str.api.no_admin_key") });
            return;
        }

        string who = WhoAsks(ctx).Address.ToString();
        if (_adminTries.IsLocked(who))
        {
            ctx.Response.Headers["Retry-After"] = _adminTries.WaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await WriteJsonAsync(ctx.Response, 429, new { ok = false, message = I18n.F("str.api.admin_wait_fmt", _adminTries.WaitSeconds) });
            return;
        }
        if (!ConstantTimeMatch(_config.AdminApiKey, ctx.Request.Headers["X-Admin-Key"] ?? ""))
        {
            _adminTries.Failed(who);
            EmitLog("WARN", "security", I18n.F("str.log.admin_denied_fmt", path, who));
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = I18n.T("str.api.admin_key_wrong") });
            return;
        }
        _adminTries.Passed(who);
        _remoteActor.Value = ActorFrom(ctx.Request.Headers["X-Admin-Actor"]);

        if (method == "GET" && path == "/api/admin/status")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                serverId = _config.ServerId,
                serverName = _config.ServerName,
                serverVersion = CurrentServerVersion,
                maintenance = InMaintenance,
                uptimeSeconds = (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds,
                restart = _restart.At,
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
                // Without the token: with it anybody would be that player.
                sessions = GetOnlineSessions().Select(s => new { s.PlayerId, s.Username, ip = Hosted is null ? s.Ip : "", s.ConnectedUtc, s.LastSeenUtc }),
                queue = Gate.Snapshot(),
            });
            return;
        }

        if (await HandleAdminStreamsAsync(ctx, method, path)) return;
        string body = await BodyOf(ctx, MostAdminBytes);
        if (await AnswerAdminAsync(new AdminAsk(method, path, body, ctx.Request.QueryString)) is { } reply)
        {
            await WriteJsonAsync(ctx.Response, reply.Code, reply.Body);
            return;
        }

        if (method == "POST" && path == "/api/admin/role")
        {
            AdminRoleRequest? req = JsonSerializer.Deserialize<AdminRoleRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId") });
                return;
            }
            string role = Access.SetRole(req.PlayerId, req.Role);
            Logs.WriteAudit(RemoteActor, "set_role", req.PlayerId, role);
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = req.PlayerId, role });
            return;
        }

        if (method == "POST" && path == "/api/admin/whitelist")
        {
            AdminWhitelistRequest? req = JsonSerializer.Deserialize<AdminWhitelistRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId") });
                return;
            }

            if (string.Equals(req.Action, "remove", StringComparison.OrdinalIgnoreCase))
            {
                Access.RemoveFromWhitelist(req.PlayerId);
                Logs.WriteAudit(RemoteActor, "whitelist_remove", req.PlayerId);
            }
            else
            {
                Access.AddToWhitelist(req.PlayerId, req.Note);
                Logs.WriteAudit(RemoteActor, "whitelist_add", req.PlayerId, req.Note ?? "");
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
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId") });
                return;
            }
            KickPlayer(req.PlayerId, req.Reason, RemoteActor);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return;
        }

        if (method == "POST" && path == "/api/admin/mute")
        {
            AdminMuteRequest? req = JsonSerializer.Deserialize<AdminMuteRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId") });
                return;
            }
            if (req.Muted) UdpRelay?.MuteVoice(req.PlayerId);
            else UdpRelay?.UnmuteVoice(req.PlayerId);
            Logs.WriteAudit(RemoteActor, req.Muted ? "mute_voice" : "unmute_voice", req.PlayerId, req.Muted ? "muted" : "unmuted");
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
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId / ip") });
                return;
            }
            TimeSpan? dur = req.Hours is > 0 ? TimeSpan.FromHours(req.Hours.Value) : null;
            BanRecord rec = BanPlayer(req.PlayerId, req.Username, req.Ip, req.Reason ?? I18n.T("str.ban.remote"), dur, req.IncludeIp, RemoteActor);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, banId = rec.Id });
            return;
        }

        if (method == "POST" && path == "/api/admin/announce")
        {
            AdminAnnounceRequest? req = JsonSerializer.Deserialize<AdminAnnounceRequest>(body, JsonOptions);
            string msg = (req?.Text ?? req?.Message ?? "").Trim();
            if (string.IsNullOrWhiteSpace(msg))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "text") });
                return;
            }
            BroadcastAnnouncement(msg);
            Logs.WriteAudit(RemoteActor, "announce", "*", msg);
            EmitLog("INFO", "announce", msg);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, message = msg });
            return;
        }

        if (method == "POST" && path == "/api/admin/backup")
        {
            AdminBackupRequest? req = JsonSerializer.Deserialize<AdminBackupRequest>(body, JsonOptions);
            ServerBackupEntry bk = MakeBackup(req?.Note ?? I18n.T("str.backup.note_remote"), RemoteActor);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, fileName = bk.FileName, sizeBytes = bk.SizeBytes, problems = bk.Problems });
            return;
        }

        if (await HandleAdminBansAsync(ctx, method, path, body))
            return;
        if (await HandleAdminWorldOrResourceAsync(ctx, method, path, body))
            return;
        if (await HandleAdminPlatformOpsAsync(ctx, method, path, body))
            return;

        await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = I18n.T("str.api.admin_unknown") });
    }

    private static bool ConstantTimeMatch(string expected, string supplied) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(supplied));
}
