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
        // Only the one of whoever asks: with the id of another one anybody saw their money and when they play.
        string? playerId = TryResolveSession(null, ctx, out ActiveSession? active) ? active.PlayerId : null;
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
            requireCreator = _config.RequireInitialCharacterCreator && !CreatorByPage,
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
        PlayerAppearanceInput? body = JsonSerializer.Deserialize<PlayerAppearanceInput>(await BodyOf(ctx), JsonOptions);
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

        PlayerRecord? updated = KeepCharacter(session.PlayerId, clean, body.Completed, session.Username);
        if (updated is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Player not found." });
            return;
        }
        if (!string.IsNullOrWhiteSpace(body.SaveSlotName))
            updated = Players.SaveCharacterSlot(session.PlayerId, body.SaveSlotName, updated.Appearance) ?? updated;

        if (body.Completed)
            UdpRelay?.ExpectTeleport(session.PlayerId, _config.WorldSpawnX, _config.WorldSpawnY, _config.WorldSpawnZ, "creator_finish");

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

    /// <summary>The resource "character" asks for the character with its page. Without it, or without pages, the game of each player does it alone.</summary>
    private bool CreatorByPage => _world is not null && Resources.IsRunning(Scripting.ScriptWorld.CreatorResource) && NuiOption.Normalize(_config.Nui) != NuiOption.Off;

    private (bool Asks, Scripting.StandPoint Making, Scripting.StandPoint World) CreatorSettings() => (_config.RequireInitialCharacterCreator,
        new(_config.CreatorSpawnX, _config.CreatorSpawnY, _config.CreatorSpawnZ, _config.CreatorSpawnHeading * 180 / Math.PI),
        new(_config.WorldSpawnX, _config.WorldSpawnY, _config.WorldSpawnZ, _config.WorldSpawnHeading * 180 / Math.PI));

    private PlayerRecord? KeepCharacter(string playerId, CharacterAppearance made, bool completed, string by)
    {
        if (Players.SaveAppearance(playerId, made, completed) is not { } updated) return null;
        if (updated.Appearance.Items is { Count: > 0 } items) UdpRelay?.CacheAndBroadcastOutfit(playerId, $"OUTFIT:{playerId}|{string.Join(",", items)}");
        EmitLog("INFO", "character", $"Saved appearance for {updated.Username} ({updated.Appearance.BaseType}, {updated.Appearance.Items.Count} items), from {by}");
        StateChanged?.Invoke();
        return updated;
    }

    /// <summary>Sends somebody to make their character, with the page or with what the game of each one has.</summary>
    public void OpenCreator(string playerId)
    {
        if (CreatorByPage && _world is { } world) { world.AskForCharacter(playerId); return; }
        Commands.Enqueue(playerId, "creator", new Dictionary<string, string>
        {
            ["x"] = _config.CreatorSpawnX.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["y"] = _config.CreatorSpawnY.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["z"] = _config.CreatorSpawnZ.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        UdpRelay?.ExpectTeleport(playerId, _config.CreatorSpawnX, _config.CreatorSpawnY, _config.CreatorSpawnZ, "creator");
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

        OpenCreator(req.PlayerId);
        Logs.WriteAudit(RemoteActor, "open_creator", req.PlayerId, req.ResetCompleted ? "reset" : "open");
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true, playerId = req.PlayerId });
    }
}
