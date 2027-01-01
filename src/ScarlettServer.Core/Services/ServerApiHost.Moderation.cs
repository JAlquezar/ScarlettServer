namespace ScarlettServer.Services;

/// <summary>Kicks and bans. Both end the HTTP session and the UDP one.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>A list that starts empty because its file is damaged lets in who was banned, or leaves out who had a role: it is not done in silence.</summary>
    public void TellDamagedFiles()
    {
        foreach (string notice in DataFile.TakeNotices(BaseDirectory)) EmitLog("ERROR", "data", notice);
    }

    public void KickPlayer(string playerId, string reason = "Expulsado por administración.", string actor = "HostUI")
    {
        foreach (var kv in _sessions)
        {
            if (kv.Value.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                _kickedTokens[kv.Key] = (reason, DateTimeOffset.UtcNow);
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
            KickPlayer(playerId, $"Baneado: {ban.Reason}", actor);

        if (includeIp && !string.IsNullOrWhiteSpace(ip))
        {
            foreach (var kv in _sessions)
            {
                if (kv.Value.Ip.Equals(ip, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                {
                    _kickedTokens[kv.Key] = ($"IP baneada: {ban.Reason}", DateTimeOffset.UtcNow);
                    UdpRelay?.DisconnectPlayer(kv.Value.PlayerId, "address banned");
                }
            }
        }

        string target = username ?? playerId ?? ip ?? "unknown";
        Logs.WriteAudit(actor, includeIp ? "ban_ip" : "ban", target, ban.Reason);
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Ban {ban.Id} -> {target}: {ban.Reason}");
        Webhooks.Enqueue(_config, "ban", "Player Banned", $"`{target}` banned by {actor}: {ban.Reason}", 0xE23B4E);
        StateChanged?.Invoke();
        return ban;
    }

    /// <summary>Forgets a lost identity key and ends the sessions opened with it.</summary>
    public bool ResetPlayerIdentity(string playerId, string actor = "HostUI")
    {
        if (!Players.ResetIdentity(playerId)) return false;
        KickPlayer(playerId, "Identidad restablecida: vuelve a entrar desde el launcher.", actor);
        Logs.WriteAudit(actor, "reset_identity", playerId, "");
        return true;
    }
}
