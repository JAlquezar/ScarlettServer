using System.Globalization;
using System.Net;

namespace ScarlettServer.Services;

public sealed partial class ServerApiHost
{
    public WorldCatalogService World { get; }

    private async Task<bool> HandleWorldRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method != "GET")
            return false;

        if (path == "/api/rules")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                serverName = _config.ServerName,
                rulesText = _config.RulesText,
                requireAcceptance = _config.RequireRulesAcceptance,
                rulesVersion = RulesGateService.ComputeRulesVersion(_config.RulesText),
                discordUrl = _config.DiscordUrl,
                websiteUrl = _config.WebsiteUrl,
            });
            return true;
        }

        if (path == "/api/items")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                items = World.GetItems(),
            });
            return true;
        }

        if (path == "/api/waypoints")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                waypoints = World.GetWaypoints(),
            });
            return true;
        }

        return false;
    }

    /// <summary>Puts the settings of the world in the game of everybody. The clock goes on unless it is the one that changed.</summary>
    public void ShowWorld(bool setClock)
    {
        WorldStateSnapshot running = WorldSync.GetSnapshot();
        WorldSync.SetEnvironment(_config.Weather, setClock ? _config.GameHour : running.GameHour, setClock ? _config.GameMinute : running.GameMinute, _config.TimeScale);
        WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        FollowGameMode();
        WorldSync.SetPopulation(_config.TrafficDensity, _config.PedDensity, _config.RandomCopsEnabled, _config.SharedAmbientSync);
        WorldSync.SetVoice(_config.VoiceEnabled, _config.VoiceProximityMeters);
        WorldSync.LiveMenus = _config.LiveMenus;
        UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");
    }

    private Scripting.WorldWish WorldNow()
    {
        WorldStateSnapshot w = WorldSync.GetSnapshot();
        return new(w.GameHour, w.GameMinute, w.Weather, w.TrafficDensity, w.PedDensity, w.RandomCops);
    }

    /// <summary>
    /// What a resource asks for. It lasts until the server closes, or until the owner gives the order: the settings that they saved are not touched,
    /// and that is why it goes straight to the world.
    /// </summary>
    private bool ChangeWorld(Scripting.WorldWish wish)
    {
        WorldStateSnapshot now = WorldSync.GetSnapshot();
        if (wish.Hour is not null || wish.Weather is not null)
            WorldSync.SetEnvironment(wish.Weather ?? now.Weather, wish.Hour ?? now.GameHour, wish.Hour is null ? now.GameMinute : wish.Minute ?? 0, now.TimeScale);
        if (wish.Traffic is not null || wish.Peds is not null || wish.Cops is not null)
            WorldSync.SetPopulation(wish.Traffic ?? now.TrafficDensity, wish.Peds ?? now.PedDensity, wish.Cops ?? now.RandomCops);
        UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");
        return true;
    }

    public int TeleportAllOnline(WaypointEntry wp, string actor = "HostUI")
    {
        List<string> ids = GetOnlineSessions()
            .Select(s => s.PlayerId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (int i = 0; i < ids.Count; i++)
        {
            double tx = wp.X;
            double ty = wp.Y;
            if (ids.Count > 1)
            {
                double angle = (2.0 * Math.PI * i) / ids.Count;
                tx += Math.Cos(angle) * 2.0;
                ty += Math.Sin(angle) * 2.0;
            }
            ExecuteAdminAction(ids[i], "teleport", new Dictionary<string, string>
            {
                ["x"] = tx.ToString("0.##", CultureInfo.InvariantCulture),
                ["y"] = ty.ToString("0.##", CultureInfo.InvariantCulture),
                ["z"] = wp.Z.ToString("0.##", CultureInfo.InvariantCulture),
                ["waypoint"] = wp.Name,
            }, actor);
        }
        return ids.Count;
    }

    public void BroadcastAnnouncement(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var ids = GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase);
        Commands.Broadcast(ids, "announce", new Dictionary<string, string> { ["text"] = text.Trim() });
    }

    private async Task AutoAnnounceLoopAsync(CancellationToken ct)
    {
        int msgIndex = 0;
        DateTimeOffset nextAnnounce = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_config.AutoAnnounceIntervalMinutes, 1, 240));
        int lastWarnBucket = int.MaxValue;

        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(15), ct); }
            catch (OperationCanceledException) { break; }

            DateTimeOffset now = DateTimeOffset.UtcNow;

            if (_config.AutoAnnounceEnabled && _config.AutoAnnounceMessages.Count > 0 && now >= nextAnnounce)
            {
                string msg = _config.AutoAnnounceMessages[msgIndex % _config.AutoAnnounceMessages.Count];
                msgIndex++;
                if (!string.IsNullOrWhiteSpace(msg))
                {
                    BroadcastAnnouncement(msg);
                    EmitLog("INFO", "announce", msg.Trim());
                }
                nextAnnounce = now.AddMinutes(Math.Clamp(_config.AutoAnnounceIntervalMinutes, 1, 240));
            }

            if (_config.ScheduledRestartMinutes > 0)
            {
                double elapsedMin = (now - _startedAt).TotalMinutes;
                int remaining = (int)Math.Ceiling(_config.ScheduledRestartMinutes - elapsedMin);
                if (remaining is 10 or 5 or 1 && remaining < lastWarnBucket)
                {
                    lastWarnBucket = remaining;
                    string warn = $"[Server] Scheduled maintenance / restart notice in {remaining} min.";
                    BroadcastAnnouncement(warn);
                    EmitLog("WARN", "schedule", warn);
                }
            }
        }
    }
}
