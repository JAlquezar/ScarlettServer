using System.Globalization;

namespace ScarlettServer.Services;

internal sealed record AdminStatsInput(string? PlayerId, long? Money, long? Bank, int? Level, int? Xp);
internal sealed record AdminActionInput(string? PlayerId, string? Type, Dictionary<string, string>? Payload);
internal sealed record AdminPlayerInput(string? PlayerId);
internal sealed record AdminBotInput(string? Name, string? Behavior, string? VehicleId, string? WeaponId, double OrbitRadius = 4.2, double Speed = 0.022, int Seat = 1, string? BotId = null, string? Event = null);
internal sealed record AdminItemInput(string? Id, string? Name, string? Category, double Weight = 0, int MaxStack = 1);
internal sealed record AdminWaypointInput(string? Id, string? Name, double X, double Y, double Z, string? Category, string? PlayerId = null);

/// <summary>The people of the server, its bots, its objects and its places, from outside.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>What the window does to a player. Kicking, banning and the rest have their own routes.</summary>
    private static readonly HashSet<string> PlayerActions = ["heal", "godmode", "repair_vehicle", "give_item", "set_money", "teleport", "spawn_entity", "wanted", "never_wanted", "clear_vehicles"];

    private AdminReply? AnswerPlayers(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/roles")) return AdminReply.Ok(new { ok = true, roles = Access.GetAllRoles() });
        if (ask.Gets("/api/admin/players")) return ListPlayers(ask);
        if (ask.Gets("/api/admin/players/card")) return PlayerCard(ask.Text("id"));
        if (ask.Posts("/api/admin/players/stats")) return SetStats(ask.Read<AdminStatsInput>());
        if (ask.Posts("/api/admin/players/action"))
        {
            AdminActionInput act = ask.Read<AdminActionInput>();
            if (Known(act.PlayerId) is not { } who) return AdminReply.Missing(I18n.T("str.api.player_unknown"));
            string type = (act.Type ?? "").Trim().ToLowerInvariant();
            Dictionary<string, string> with = act.Payload ?? [];
            if (!PlayerActions.Contains(type)) return AdminReply.Wrong(I18n.F("str.api.needs_fmt", string.Join(" / ", PlayerActions)));
            if (with.Count > 16 || with.Any(p => p.Key.Length > 32 || p.Value is null || p.Value.Length > 200)) return AdminReply.Wrong(I18n.T("str.api.payload_wrong"));
            return AdminReply.Ok(new { ok = true, delivered = ExecuteAdminAction(who.PlayerId, type, with, RemoteActor) && IsPlayerOnline(who.PlayerId) });
        }
        if (ask.Posts("/api/admin/players/resetkey"))
            return ResetPlayerIdentity(ask.Read<AdminPlayerInput>().PlayerId ?? "", RemoteActor) ? AdminReply.Done : AdminReply.Missing(I18n.T("str.api.player_unknown"));
        return null;
    }

    private PlayerRecord? Known(string? id) => string.IsNullOrWhiteSpace(id) ? null : Players.GetById(id.Trim());

    private AdminReply ListPlayers(AdminAsk ask)
    {
        string search = ask.Text("search");
        bool onlyOnline = ask.Text("online") == "1";
        HashSet<string> online = GetOnlineSessions().Select(s => s.PlayerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<PlayerRecord> found = [.. Players.GetAll()
            .Where(p => !onlyOnline || online.Contains(p.PlayerId))
            .Where(p => search.Length == 0 || p.Username.Contains(search, StringComparison.OrdinalIgnoreCase) || p.PlayerId.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => online.Contains(p.PlayerId)).ThenByDescending(p => p.LastSeenUtc)];
        int from = ask.Number("offset", 0, 0, int.MaxValue), many = ask.Number("limit", 50, 1, 200);
        return AdminReply.Ok(new
        {
            ok = true,
            total = found.Count,
            players = found.Skip(from).Take(many).Select(p => new { p.PlayerId, p.Username, p.AvatarColor, role = Access.GetRole(p.PlayerId), online = online.Contains(p.PlayerId), p.FirstSeenUtc, p.LastSeenUtc, p.TotalPlaySeconds, p.Stats.Money, p.Stats.Bank, p.Stats.Level }),
        });
    }

    private AdminReply PlayerCard(string id)
    {
        if (Known(id) is not { } p) return AdminReply.Missing(I18n.T("str.api.player_unknown"));
        return AdminReply.Ok(new
        {
            ok = true,
            p.PlayerId,
            p.Username,
            p.AvatarColor,
            p.Bio,
            p.CharacterModel,
            p.FirstSeenUtc,
            p.LastSeenUtc,
            p.TotalPlaySeconds,
            p.ConnectionsCount,
            p.Stats,
            role = Access.GetRole(p.PlayerId),
            online = IsPlayerOnline(p.PlayerId),
            whitelisted = Access.GetWhitelist().Any(w => w.PlayerId.Equals(p.PlayerId, StringComparison.OrdinalIgnoreCase)),
            hasKey = p.IdentityKeyHex.Length > 0,
            muted = UdpRelay?.GetMutedVoicePlayers().Contains(p.PlayerId, StringComparer.OrdinalIgnoreCase) == true,
            characters = p.CharacterSlots.Count,
            // In a hosted server it is not theirs to see, and the made-up one says nothing.
            lastIp = Hosted is null ? p.LastIp : "",
            live = InGame(p.PlayerId) is { } live ? new { live.X, live.Y, live.Z, live.PingMs, live.Health, live.Armour, live.Stars, live.Bucket } : null,
            bans = Moderation.GetActiveBans().Where(b => p.PlayerId.Equals(b.PlayerId, StringComparison.OrdinalIgnoreCase)),
        });
    }

    private AdminReply SetStats(AdminStatsInput want)
    {
        if (Known(want.PlayerId) is not { } p) return AdminReply.Missing(I18n.T("str.api.player_unknown"));
        PlayerStats next = p.Stats;
        next.Money = Math.Max(0, want.Money ?? next.Money);
        next.Bank = Math.Max(0, want.Bank ?? next.Bank);
        next.Level = want.Level ?? next.Level;
        next.Xp = want.Xp ?? next.Xp;
        PlayerRecord? now = Players.UpdateStats(p.PlayerId, next);
        if (IsPlayerOnline(p.PlayerId) && (want.Money ?? want.Bank) is not null)
            ExecuteAdminAction(p.PlayerId, "set_money", new() { ["cash"] = next.Money.ToString(CultureInfo.InvariantCulture), ["bank"] = next.Bank.ToString(CultureInfo.InvariantCulture) }, RemoteActor);
        else Logs.WriteAudit(RemoteActor, "set_stats", p.PlayerId, $"money={next.Money} bank={next.Bank} level={next.Level} xp={next.Xp}");
        StateChanged?.Invoke();
        return AdminReply.Ok(new { ok = true, stats = now?.Stats });
    }

    private AdminReply? AnswerBots(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/bots"))
            return AdminReply.Ok(new
            {
                ok = true,
                most = BotSimulatorService.MaxActiveBots,
                bots = Bot.GetActiveBots().Select(b => new { b.BotId, b.Name, behavior = b.Behavior.ToString(), b.VehicleId, b.WeaponId, b.FollowingPlayerId, b.LastCoordsSummary, b.PacketsSent, b.IsDowned }),
                behaviors = Enum.GetNames<BotBehavior>(),
                weapons = RageHashHelper.WeaponPresets.Select(w => new { id = w.Id, label = w.Label }),
                vehicles = WorldCatalogService.VerifiedVehicles.Select(v => new { id = v.Id, label = v.Label }),
            });
        if (ask.Method != "POST") return null;
        if (InMaintenance) return AdminReply.Conflict(I18n.T("str.hosted.closed"));
        AdminBotInput want = ask.Read<AdminBotInput>();
        switch (ask.Path)
        {
            case "/api/admin/bots":
                if (!Enum.TryParse(want.Behavior ?? nameof(BotBehavior.FootOrbit), ignoreCase: true, out BotBehavior how) || !Enum.IsDefined(how)) return AdminReply.Needs("behavior");
                BotInstanceInfo? made = Bot.SpawnBot(this, _config, new BotSpawnRequest(want.Name, how, want.VehicleId ?? "", want.WeaponId ?? "", want.OrbitRadius, want.Speed, SeatPreference: want.Seat));
                if (made is null) return AdminReply.Conflict(I18n.F("str.api.most_bots_fmt", BotSimulatorService.MaxActiveBots));
                Logs.WriteAudit(RemoteActor, "bot_spawn", made.BotId, how.ToString());
                return AdminReply.Ok(new { ok = true, botId = made.BotId });
            case "/api/admin/bots/stop":
                if (string.IsNullOrWhiteSpace(want.BotId)) Bot.Stop(this);
                else if (!Bot.StopBot(want.BotId, this)) return AdminReply.Missing(I18n.T("str.api.bot_unknown"));
                Logs.WriteAudit(RemoteActor, "bot_stop", want.BotId ?? "*");
                return AdminReply.Done;
            case "/api/admin/bots/event":
                return Bot.TriggerBotEvent(want.BotId ?? "", want.Event ?? "", this) ? AdminReply.Done : AdminReply.Missing(I18n.T("str.api.bot_unknown"));
            default:
                return null;
        }
    }

    private AdminReply? AnswerCatalog(AdminAsk ask)
    {
        switch (ask.Method, ask.Path)
        {
            case ("GET", "/api/admin/items"):
                return AdminReply.Ok(new { ok = true, items = World.GetItems(), presets = WorldCatalogService.GetBuiltInPresets() });
            case ("POST", "/api/admin/items"):
                AdminItemInput item = ask.Read<AdminItemInput>();
                if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 64) return AdminReply.Needs("name");
                ItemDefinition kept = World.UpsertItem(item.Id, item.Name, item.Category ?? "", Math.Clamp(item.Weight, 0, 10_000), Math.Clamp(item.MaxStack, 1, 1_000_000));
                Logs.WriteAudit(RemoteActor, "item_save", kept.Id, kept.Name);
                return AdminReply.Ok(new { ok = true, item = kept });
            case ("POST", "/api/admin/items/remove"):
                return Removed(World.RemoveItem, ask.Read<AdminItemInput>().Id, "item_remove");
            case ("GET", "/api/admin/waypoints"):
                return AdminReply.Ok(new { ok = true, waypoints = World.GetWaypoints() });
            case ("POST", "/api/admin/waypoints"):
                AdminWaypointInput place = ask.Read<AdminWaypointInput>();
                if (string.IsNullOrWhiteSpace(place.Name) || place.Name.Length > 64) return AdminReply.Needs("name");
                if (!double.IsFinite(place.X + place.Y + place.Z)) return AdminReply.Needs("x, y, z");
                WaypointEntry saved = World.UpsertWaypoint(place.Id, place.Name, place.X, place.Y, place.Z, string.IsNullOrWhiteSpace(place.Category) ? "spawn" : place.Category);
                Logs.WriteAudit(RemoteActor, "waypoint_save", saved.Id, saved.Name);
                return AdminReply.Ok(new { ok = true, waypoint = saved });
            case ("POST", "/api/admin/waypoints/remove"):
                return Removed(World.RemoveWaypoint, ask.Read<AdminWaypointInput>().Id, "waypoint_remove");
            case ("POST", "/api/admin/waypoints/teleport"):
                AdminWaypointInput go = ask.Read<AdminWaypointInput>();
                if (World.GetWaypoints().FirstOrDefault(w => w.Id.Equals(go.Id, StringComparison.OrdinalIgnoreCase)) is not { } to) return AdminReply.Missing(I18n.T("str.api.not_there"));
                if (string.IsNullOrWhiteSpace(go.PlayerId)) return AdminReply.Ok(new { ok = true, players = TeleportAllOnline(to, RemoteActor) });
                if (!IsPlayerOnline(go.PlayerId)) return AdminReply.Missing(I18n.T("str.api.player_unknown"));
                string Meters(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
                ExecuteAdminAction(go.PlayerId, "teleport", new() { ["x"] = Meters(to.X), ["y"] = Meters(to.Y), ["z"] = Meters(to.Z), ["waypoint"] = to.Name }, RemoteActor);
                return AdminReply.Ok(new { ok = true, players = 1 });
            default:
                return null;
        }
    }

    private AdminReply Removed(Func<string, bool> remove, string? id, string action)
    {
        if (string.IsNullOrWhiteSpace(id) || !remove(id)) return AdminReply.Missing(I18n.T("str.api.not_there"));
        Logs.WriteAudit(RemoteActor, action, id);
        return AdminReply.Done;
    }
}
