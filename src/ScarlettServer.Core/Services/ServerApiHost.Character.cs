using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record PlayerAppearanceInput(
    string? SessionToken,
    string? BaseType,
    string? ModelHash,
    List<string>? Items,
    float Dirt,
    float Wetness,
    string? PresetName,
    bool Completed = true,
    string? SaveSlotName = null);

internal sealed record AdminCreatorRequest(string? PlayerId, bool ResetCompleted = false);

public sealed partial class ServerApiHost
{
    private async Task<bool> HandleCharacterRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && path == "/api/player/profile")
        {
            await HandlePlayerProfileAsync(ctx);
            return true;
        }
        if (method == "POST" && path == "/api/player/sync")
        {
            await HandlePlayerSyncAsync(ctx);
            return true;
        }
        if (method == "POST" && path == "/api/player/appearance")
        {
            await HandleSavePlayerAppearanceAsync(ctx);
            return true;
        }
        return false;
    }

    private async Task HandlePlayerProfileAsync(HttpListenerContext ctx)
    {
        string? playerId = ctx.Request.QueryString["playerId"];
        if (string.IsNullOrWhiteSpace(playerId) &&
            TryResolveSession(null, ctx, out ActiveSession? active))
        {
            playerId = active.PlayerId;
        }
        PlayerRecord? rec = string.IsNullOrWhiteSpace(playerId) ? null : Players.GetById(playerId);
        if (rec is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = I18n.T("str.api.player_unknown") });
            return;
        }

        rec.Appearance ??= new CharacterAppearance();
        UdpRelay?.RememberPlace(rec.PlayerId, rec.Stats.PosX, rec.Stats.PosY, rec.Stats.PosZ, reported: false);
        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            serverVersion = CurrentServerVersion,
            protocolVersion = CurrentProtocolVersion,
            playerId = rec.PlayerId,
            username = rec.Username,
            role = Access.GetRole(rec.PlayerId),
            avatarColor = rec.AvatarColor,
            bio = rec.Bio,
            characterModel = rec.CharacterModel,
            characterCreated = rec.Appearance.Completed,
            requireCreator = _config.RequireInitialCharacterCreator,
            appearance = rec.Appearance,
            creatorSpawn = new
            {
                x = _config.CreatorSpawnX,
                y = _config.CreatorSpawnY,
                z = _config.CreatorSpawnZ,
                heading = _config.CreatorSpawnHeading,
            },
            worldSpawn = new
            {
                x = _config.WorldSpawnX,
                y = _config.WorldSpawnY,
                z = _config.WorldSpawnZ,
                heading = _config.WorldSpawnHeading,
            },
            firstSeenUtc = rec.FirstSeenUtc,
            lastSeenUtc = rec.LastSeenUtc,
            connectionsCount = rec.ConnectionsCount,
            stats = rec.Stats,
        });
    }

    private async Task HandleSavePlayerAppearanceAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        PlayerAppearanceInput? body = JsonSerializer.Deserialize<PlayerAppearanceInput>(await reader.ReadToEndAsync(), JsonOptions);
        string? token = body?.SessionToken ?? ctx.Request.QueryString["token"];

        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryGetValue(token, out ActiveSession? session))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = I18n.T("str.api.session_invalid") });
            return;
        }
        if (body is null)
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing appearance payload." });
            return;
        }

        session.LastSeenUtc = DateTimeOffset.UtcNow;
        var clean = new CharacterAppearance
        {
            Completed = body.Completed,
            BaseType = body.BaseType ?? "jason",
            ModelHash = body.ModelHash ?? "",
            Items = body.Items ?? new List<string>(),
            Dirt = body.Dirt,
            Wetness = body.Wetness,
            PresetName = body.PresetName ?? "",
        };

        PlayerRecord? updated = Players.SaveAppearance(session.PlayerId, clean, body.Completed);
        if (updated is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Player not found." });
            return;
        }
        if (!string.IsNullOrWhiteSpace(body.SaveSlotName))
            updated = Players.SaveCharacterSlot(session.PlayerId, body.SaveSlotName, updated.Appearance) ?? updated;

        string summaryItems = updated.Appearance.Items.Count > 0
            ? string.Join(",", updated.Appearance.Items)
            : "";
        if (!string.IsNullOrWhiteSpace(summaryItems))
        {
            string pkt = $"OUTFIT:{session.PlayerId}|{summaryItems}";
            UdpRelay?.CacheAndBroadcastOutfit(session.PlayerId, pkt);
        }

        if (body.Completed)
            UdpRelay?.ExpectTeleport(session.PlayerId, _config.WorldSpawnX, _config.WorldSpawnY, _config.WorldSpawnZ, "creator_finish");

        EmitLog("INFO", "character", $"Saved appearance for {session.Username} ({updated.Appearance.BaseType}, {updated.Appearance.Items.Count} items)");
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            characterCreated = updated.Appearance.Completed,
            appearance = updated.Appearance,
            worldSpawn = new
            {
                x = _config.WorldSpawnX,
                y = _config.WorldSpawnY,
                z = _config.WorldSpawnZ,
                heading = _config.WorldSpawnHeading,
            },
        });
    }

    private async Task HandleAdminCreatorAsync(HttpListenerContext ctx, string body)
    {
        AdminCreatorRequest? req = JsonSerializer.Deserialize<AdminCreatorRequest>(body, JsonOptions);
        if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = I18n.F("str.api.needs_fmt", "playerId") });
            return;
        }

        if (req.ResetCompleted)
            Players.ResetCharacterCreation(req.PlayerId);

        Commands.Enqueue(req.PlayerId, "creator", new Dictionary<string, string>
        {
            ["x"] = _config.CreatorSpawnX.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["y"] = _config.CreatorSpawnY.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["z"] = _config.CreatorSpawnZ.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        UdpRelay?.ExpectTeleport(req.PlayerId, _config.CreatorSpawnX, _config.CreatorSpawnY, _config.CreatorSpawnZ, "admin_creator");
        Logs.WriteAudit("RemoteAPI", "open_creator", req.PlayerId, req.ResetCompleted ? "reset" : "open");
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = req.PlayerId });
    }
}
