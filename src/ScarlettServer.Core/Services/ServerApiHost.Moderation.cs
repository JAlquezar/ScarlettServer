using System.Net;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record AdminUnbanRequest(string? BanId, string? PlayerId, string? Ip);

/// <summary>Why a session is over. The launcher says the code in the language of the player, and then what somebody wrote, if anybody did.</summary>
internal sealed record SessionEnd(string Code, string Reason, string Said, DateTimeOffset At)
{
    public const string Kicked = "kicked", Banned = "banned", IdentityReset = "identity_reset", Elsewhere = "elsewhere", Unknown = "unknown";
    public bool IsKick => Code != Elsewhere;
}

/// <summary>Kicks and bans. Both end the HTTP session and the UDP one.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>A list that starts empty because its file is damaged lets in who was banned, or leaves out who had a role: it is not done in silence.</summary>
    public void TellDamagedFiles()
    {
        foreach (string notice in DataFile.TakeNotices(BaseDirectory)) EmitLog("ERROR", "data", notice);
    }

    public void KickPlayer(string playerId, string? said = null, string actor = "HostUI") => EndSessions(playerId, SessionEnd.Kicked, said, actor);

    private void EndSessions(string playerId, string code, string? said, string actor)
    {
        string reason = string.IsNullOrWhiteSpace(said) ? "Expulsado por administración." : said;
        foreach (var kv in _sessions)
        {
            if (kv.Value.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                _kickedTokens[kv.Key] = new(code, reason, said ?? "", DateTimeOffset.UtcNow);
        }
        if (_world is not null) _whyGone[playerId] = reason;
        UdpRelay?.DisconnectPlayer(playerId, "kicked");
        Logs.WriteAudit(actor, "kick", playerId, reason);
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Kick -> {playerId}: {reason}");
        Webhooks.Enqueue(_config, "kick", "Player Kicked", $"`{playerId}` kicked by {actor}: {reason}", 0xE6A23C);
        StateChanged?.Invoke();
    }

    public BanRecord BanPlayer(
        string? playerId,
        string? username,
        string? ip,
        string reason,
        TimeSpan? duration,
        bool includeIp,
        string actor = "HostUI")
    {
        BanRecord ban = Moderation.BanPlayer(playerId, username, ip, reason, duration, includeIp, actor);
        if (!string.IsNullOrWhiteSpace(playerId))
            EndSessions(playerId, SessionEnd.Banned, ban.ForThePlayer(), actor);

        if (includeIp && !string.IsNullOrWhiteSpace(ip))
        {
            foreach (var kv in _sessions)
            {
                if (kv.Value.Ip.Equals(ip, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                {
                    _kickedTokens[kv.Key] = new(SessionEnd.Banned, $"IP baneada: {ban.Reason}", ban.ForThePlayer(), DateTimeOffset.UtcNow);
                    UdpRelay?.DisconnectPlayer(kv.Value.PlayerId, "address banned");
                }
            }
        }

        string target = username ?? playerId ?? ip ?? "unknown";
        Logs.WriteAudit(actor, includeIp ? "ban_ip" : "ban", target, ban.Reason);
        string until = ban.ExpiresUtc is { } end ? $" until {end:yyyy-MM-dd HH:mm} UTC" : "";
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Ban {ban.Id} -> {target}{until}: {ban.Reason}");
        Webhooks.Enqueue(_config, "ban", "Player Banned", $"`{target}` banned by {actor}: {ban.Reason}", 0xE23B4E);
        StateChanged?.Invoke();
        return ban;
    }

    /// <summary>The bans that were taken away. None, and "several", when that name is of more than one.</summary>
    public (IReadOnlyList<BanRecord> Lifted, bool Several) Unban(string who, string actor = "HostUI")
    {
        var done = Moderation.Lift(who);
        foreach (BanRecord ban in done.Lifted)
        {
            string target = ban.Username ?? ban.PlayerId ?? ban.IpAddress ?? "unknown";
            Logs.WriteAudit(actor, "unban", target, ban.Id);
            Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Unban {ban.Id} -> {target}");
            Webhooks.Enqueue(_config, "ban", "Player Unbanned", $"`{target}` may come back, by {actor}", 0x2EA043);
        }
        if (done.Lifted.Count > 0) StateChanged?.Invoke();
        return done;
    }

    private async Task<bool> HandleAdminBansAsync(HttpListenerContext ctx, string method, string path, string body)
    {
        if (method == "GET" && path == "/api/admin/bans")
        {
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, bans = Moderation.GetActiveBans() });
            return true;
        }
        if (method != "POST" || path != "/api/admin/unban") return false;

        AdminUnbanRequest? req = JsonSerializer.Deserialize<AdminUnbanRequest>(body, JsonOptions);
        string? who = new[] { req?.BanId, req?.PlayerId, req?.Ip }.FirstOrDefault(w => !string.IsNullOrWhiteSpace(w));
        if (who is null)
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing banId, playerId or ip." });
            return true;
        }
        (IReadOnlyList<BanRecord> lifted, bool several) = Unban(who, "RemoteAPI");
        int status = lifted.Count > 0 ? 200 : several ? 409 : 404;
        await WriteJsonAsync(ctx.Response, status, new { ok = status == 200, removed = lifted.Select(b => b.Id).ToArray(), message = status == 200 ? "" : several ? "Several bans have that name: use the banId." : "There is no such ban." });
        return true;
    }

    /// <summary>Forgets a lost identity key and ends the sessions opened with it.</summary>
    public bool ResetPlayerIdentity(string playerId, string actor = "HostUI")
    {
        if (!Players.ResetIdentity(playerId)) return false;
        EndSessions(playerId, SessionEnd.IdentityReset, "Identidad restablecida: vuelve a entrar desde el launcher.", actor);
        Logs.WriteAudit(actor, "reset_identity", playerId, "");
        return true;
    }
}
