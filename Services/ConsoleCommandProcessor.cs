using System.Globalization;

namespace ScarlettServer.Services;

/// <summary>
/// Slash-command interpreter for the Scarlett Server Host Live Console (/help, /announce, /weather, /time, /mode, /ff, /bot, /kick, /clear).
/// </summary>
public static class ConsoleCommandProcessor
{
    public static bool TryExecute(
        string input,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath = null,
        Action? onUiRefresh = null)
    {
        string trimmed = (input ?? "").Trim();
        if (!trimmed.StartsWith('/'))
            return false;

        string[] tokens = trimmed[1..].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return true;

        string cmd = tokens[0].ToLowerInvariant();
        string arg1 = tokens.Length >= 2 ? tokens[1] : "";
        string arg2 = tokens.Length >= 3 ? tokens[2] : "";

        switch (cmd)
        {
            case "help":
                apiHost.EmitLog("ADMIN", "cmd", "Commands: /announce <msg> | /weather <clear|clouds|rain|thunder|fog|sunset> | /time <h> [m] | /mode <freeroam|deathmatch|race> | /ff <on|off> | /bot <foot|drive|passenger|pickup|combat|squad|clear> [veh] | /kick <name> | /clear");
                return true;

            case "clear":
                apiHost.Logs.ClearBuffer();
                onUiRefresh?.Invoke();
                return true;

            case "announce":
                string msg = trimmed.Length > 9 ? trimmed[9..].Trim() : "";
                if (!string.IsNullOrWhiteSpace(msg))
                {
                    var ids = apiHost.GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase);
                    apiHost.Commands.Broadcast(ids, "announce", new Dictionary<string, string> { ["text"] = msg });
                    apiHost.Logs.WriteAudit("Console", "announce", "*", msg);
                }
                return true;

            case "weather":
                if (WorldSyncService.ValidWeathers.Contains(arg1.ToLowerInvariant()))
                {
                    config.Weather = arg1.ToLowerInvariant();
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"Weather -> {config.Weather}");
                }
                else
                    apiHost.EmitLog("WARN", "cmd", $"Valid weathers: {string.Join(", ", WorldSyncService.ValidWeathers)}");
                return true;

            case "time":
                if (int.TryParse(arg1, out int hour))
                {
                    int min = int.TryParse(arg2, out int m) ? m : 0;
                    config.GameHour = Math.Clamp(hour, 0, 23);
                    config.GameMinute = Math.Clamp(min, 0, 59);
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"Clock -> {config.GameHour:00}:{config.GameMinute:00}");
                }
                return true;

            case "mode":
                if (WorldSyncService.ValidGameModes.Contains(arg1.ToLowerInvariant()))
                {
                    config.GameMode = arg1.ToLowerInvariant();
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"GameMode -> {config.GameMode}");
                }
                return true;

            case "ff":
                bool ff = arg1.Equals("on", StringComparison.OrdinalIgnoreCase) || arg1 == "1" || arg1.Equals("true", StringComparison.OrdinalIgnoreCase);
                config.FriendlyFire = ff;
                ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                apiHost.EmitLog("ADMIN", "cmd", $"FriendlyFire -> {(ff ? "ON" : "OFF")}");
                return true;

            case "kick":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    ActiveSession? target = apiHost.GetOnlineSessions().FirstOrDefault(s =>
                        s.Username.Equals(arg1, StringComparison.OrdinalIgnoreCase)
                        || s.PlayerId.Equals(arg1, StringComparison.OrdinalIgnoreCase));
                    if (target is null)
                    {
                        apiHost.EmitLog("WARN", "cmd", $"Player '{arg1}' not online.");
                        return true;
                    }
                    string reason = string.IsNullOrWhiteSpace(arg2) ? "Kicked from server console." : arg2;
                    apiHost.KickPlayer(target.PlayerId, reason);
                    onUiRefresh?.Invoke();
                }
                return true;

            case "bot":
                ExecuteBotCommand(arg1, arg2, apiHost, config, onUiRefresh);
                return true;

            default:
                apiHost.EmitLog("WARN", "cmd", $"Unknown command '/{cmd}'. Type /help.");
                return true;
        }
    }

    private static void ApplyAndBroadcastWorld(ServerApiHost apiHost, ServerConfig config, string? configPath, Action? onUiRefresh)
    {
        if (!string.IsNullOrWhiteSpace(configPath))
            ServerConfigStore.Save(config, configPath);
        apiHost.UpdateConfig(config);
        apiHost.WorldSync.SetEnvironment(config.Weather, config.GameHour, config.GameMinute, config.TimeScale);
        apiHost.WorldSync.SetRules(config.GameMode, config.FriendlyFire, config.ScopeRadiusMeters);
        apiHost.UdpRelay?.BroadcastRaw($"WORLD:{apiHost.WorldSync.SerializeCompactState()}");
        onUiRefresh?.Invoke();
    }

    private static void ExecuteBotCommand(string sub, string vehicleOrName, ServerApiHost apiHost, ServerConfig config, Action? onUiRefresh)
    {
        if (!apiHost.IsRunning)
        {
            apiHost.EmitLog("WARN", "cmd", "Start the server before spawning bots.");
            return;
        }

        string mode = (sub ?? "foot").Trim().ToLowerInvariant();
        if (mode == "clear")
        {
            apiHost.Bot.Stop(apiHost);
            onUiRefresh?.Invoke();
            return;
        }

        if (mode == "squad")
        {
            for (int i = 0; i < 4; i++)
                apiHost.Bot.SpawnBot(apiHost, config, new BotSpawnRequest($"Squad-{i + 1}", BotBehavior.CombatDuel, "banshee", "WEAPON_RIFLE_CARBINE", 6.5 + i * 1.5, 0.022));
            onUiRefresh?.Invoke();
            return;
        }

        string veh = string.IsNullOrWhiteSpace(vehicleOrName) ? "banshee" : vehicleOrName.Trim();
        BotBehavior behavior = mode switch
        {
            "drive" => BotBehavior.DriveVehicle,
            "passenger" => BotBehavior.RidePlayerVehicle,
            "pickup" => BotBehavior.PickupDriver,
            "combat" => BotBehavior.CombatDuel,
            _ => BotBehavior.FootOrbit,
        };
        apiHost.Bot.SpawnBot(apiHost, config, new BotSpawnRequest(null, behavior, veh, behavior == BotBehavior.CombatDuel ? "WEAPON_RIFLE_CARBINE" : "none", behavior == BotBehavior.DriveVehicle ? 16.0 : 4.2, 0.022));
        onUiRefresh?.Invoke();
    }
}
