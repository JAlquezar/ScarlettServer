using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services;

/// <summary>POST /api/join: admission checks and creation of the player session.</summary>
public sealed partial class ServerApiHost
{
    private readonly JoinProofService _joinProofs = new();

    private async Task HandleJoinAsync(HttpListenerContext ctx)
    {
        string clientIp = WhoAsks(ctx).Address.ToString();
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

        string player = string.IsNullOrWhiteSpace(req?.PlayerName) ? "Player" : CleanUsername(req.PlayerName);
        string playerId = string.IsNullOrWhiteSpace(req?.PlayerId) ? $"anon-{player.ToLowerInvariant()}" : req.PlayerId.Trim();
        if (!player.Equals(playerId, StringComparison.OrdinalIgnoreCase) && Players.GetById(player) is not null) player = "Player";  // the id of somebody else is not a name

        if (!IsAcceptablePlayerId(playerId))
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, code = "invalid_player_id", message = "PlayerId no válido." });
            return;
        }

        if (_config.HasPassword && !PasswordHasher.Verify(_config.PasswordSalt, _config.PasswordHash, req?.Password ?? ""))
        {
            EmitLog("WARN", "auth", $"Contraseña incorrecta para '{player}' ({clientIp})");
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, code = "wrong_password", message = "Contraseña incorrecta." });
            return;
        }

        BanRecord? ban = Moderation.FindActiveBan(playerId, clientIp);
        if (ban is not null)
        {
            EmitLog("WARN", "auth", $"Acceso denegado a '{player}' por ban {ban.Id}");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, code = SessionEnd.Banned, message = ban.ForThePlayer() });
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

        (bool proven, bool admitted) = await CheckJoinProofAsync(ctx, req, playerId, player);
        if (!admitted)
            return;

        if (_config.EnableWhitelist && !Access.IsWhitelisted(playerId))
        {
            EmitLog("WARN", "whitelist", $"Bloqueado '{player}' ({playerId}) por no estar en whitelist.");
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, code = "not_whitelisted", message = "Servidor en modo Whitelist: tu PlayerId no está autorizado." });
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

            await WriteJsonAsync(ctx.Response, 403, new { ok = false, code = "server_full", message = $"Servidor lleno ({online}/{_config.MaxPlayers})." });
            return;
        }

        string found = role;
        // Somebody whose game closed by itself, and is back: who they were leaves now and not when the network gives up on it. The
        // resources that keep one character for each person do not let the second one in.
        if (proven && UdpRelay?.FindPlayer(playerId) is { SilentMs: > 2000 }) UdpRelay.DisconnectPlayer(playerId, "came back");
        await AskResourcesAsync(ctx, playerId, player, clientIp, req?.CanWait == true, reply => AdmitAsync(reply, req, playerId, player, clientIp, found, proven));
    }

    /// <summary>Everybody agreed: the session of the player begins.</summary>
    private async Task AdmitAsync(HttpListenerContext ctx, JoinRequestPayload? req, string playerId, string player, string clientIp, string role, bool proven)
    {
        Gate.Remove(playerId);
        PlayerRecord rec = Players.UpsertOnJoin(playerId, player, req?.AvatarColor, req?.Bio, clientIp, req?.CharacterModel);
        if (proven && !Players.TryBindIdentity(rec.PlayerId, req!.PublicKeyHex!))
        {
            await WriteIdentityMismatchAsync(ctx, player, playerId);
            return;
        }
        byte[] sessionKey = proven ? Convert.FromHexString(req!.SessionPublicKeyHex!) : [];
        string sessionToken = OpenSession(rec, clientIp, sessionKey, proven);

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
            roomCode = InviteText is { Length: > 0 } invite ? invite : _config.RoomCode,
            motd = _config.Motd,
            serverName = _config.ServerName,
            stats = rec.Stats,
            requiredMods = _config.RequiredMods,
            saveTemplateSha256 = tpl.Sha256,
            saveTemplateSize = tpl.SizeBytes,
            saveTemplateName = tpl.FileName,
            authoritativeEconomy = true,
            protocolVersion = CurrentProtocolVersion,
        });
    }

    /// <summary>
    /// Checks who is joining. A player id already bound to a key, or already online, is never
    /// handed to someone who does not prove the same identity.
    /// </summary>
    private async Task<(bool Proven, bool Admitted)> CheckJoinProofAsync(
        HttpListenerContext ctx, JoinRequestPayload? req, string playerId, string player)
    {
        string named = req?.ServerKeyHex?.Trim().ToLowerInvariant() ?? "";
        if (named.Length > 0 && named != HubIntegration.ServerPublicKeyHex)
        {
            EmitLog("WARN", "auth", $"'{player}' ({playerId}) pedía entrar en otro servidor.");
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, code = "other_server", message = "Esta petición de entrada es para otro servidor." });
            return (false, false);
        }
        JoinProofResult proof = _joinProofs.Verify(
            playerId, req?.PublicKeyHex, req?.SessionPublicKeyHex, req?.JoinChallenge, req?.IdentitySignatureHex, DateTimeOffset.UtcNow, named);
        if (proof == JoinProofResult.Valid && named.Length == 0)
        {
            if (!_config.AllowOldLaunchers)
            {
                await WriteLauncherTooOldAsync(ctx, player, playerId);
                return (false, false);
            }
            EmitLog("INFO", "auth", $"'{player}' ({playerId}) entra con un launcher anterior, que no dice a qué servidor. Ver /oldlaunchers.");
        }
        switch (proof)
        {
            case JoinProofResult.Valid when Players.IsIdentityAllowed(playerId, req!.PublicKeyHex):
                return (true, true);
            case JoinProofResult.Valid:
                await WriteIdentityMismatchAsync(ctx, player, playerId);
                return (false, false);
            case JoinProofResult.Expired:
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, code = "challenge_expired", message = "La petición de entrada ha caducado. Vuelve a intentarlo." });
                return (false, false);
            case JoinProofResult.Invalid:
                EmitLog("WARN", "auth", $"Prueba de identidad no válida para '{player}' ({playerId}).");
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, code = "identity_invalid", message = "No se ha podido comprobar tu identidad." });
                return (false, false);
        }

        bool nativeUdp = string.IsNullOrWhiteSpace(_config.TransportMode) || _config.TransportMode == "native-udp";
        if (nativeUdp && !_config.AllowLegacyTextProtocol)
        {
            await WriteLauncherTooOldAsync(ctx, player, playerId);
            return (false, false);
        }
        if (!Players.IsIdentityAllowed(playerId, null) || IsPlayerOnline(playerId))
        {
            await WriteIdentityMismatchAsync(ctx, player, playerId);
            return (false, false);
        }
        return (false, true);
    }

    private async Task WriteLauncherTooOldAsync(HttpListenerContext ctx, string player, string playerId)
    {
        EmitLog("WARN", "auth", $"'{player}' ({playerId}) no entra: su launcher es anterior a lo que pide este servidor.");
        await WriteJsonAsync(ctx.Response, 426, new
        {
            ok = false,
            code = "launcher_update_required",
            message = "Este servidor necesita una versión más reciente de Scarlett Launcher. Actualízalo y vuelve a entrar. / This server needs a newer Scarlett Launcher. Update it and join again.",
        });
    }

    private async Task WriteIdentityMismatchAsync(HttpListenerContext ctx, string player, string playerId)
    {
        EmitLog("WARN", "auth", $"'{player}' intentó entrar como {playerId} con otra identidad.");
        await WriteJsonAsync(ctx.Response, 403, new
        {
            ok = false,
            code = "identity_mismatch",
            message = "Ese jugador pertenece a otra identidad. Si has perdido tu clave, pide a la administración que la restablezca.",
        });
    }
}
