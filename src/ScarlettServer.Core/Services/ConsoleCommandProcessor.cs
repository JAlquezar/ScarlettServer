using System.Globalization;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

/// <summary>
/// Slash-command interpreter for the Scarlett Server Host Live Console (/help, /announce, /weather, /time, /mode, /ff, /bot, /kick, /clear).
/// </summary>
public static partial class ConsoleCommandProcessor
{
    /// <summary>"setr scarlett_chat native", as in server.cfg and in the guides. The names of the settings have _ or :, so "set up the event" is still a message.</summary>
    [GeneratedRegex(@"^setr?\s+\w*[_:][\w:.-]*(\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SettingLine();

    public static bool TryExecute(
        string input,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath = null,
        Action? onUiRefresh = null)
    {
        string trimmed = (input ?? "").Trim();
        if (!trimmed.StartsWith('/'))
        {
            if (!SettingLine().IsMatch(trimmed)) return false;
            trimmed = "/" + trimmed;
        }

        string[] tokens = trimmed[1..].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return true;

        string cmd = tokens[0].ToLowerInvariant();
        string arg1 = tokens.Length >= 2 ? tokens[1] : "";
        string arg2 = tokens.Length >= 3 ? tokens[2] : "";

        if (ConsoleCatalog.Find(cmd) is null)
        {
            if (apiHost.TryRunScriptCommand(trimmed)) return true;
            string? meant = ConsoleCatalog.Nearest(cmd);
            apiHost.EmitLog("WARN", "cmd", $"Unknown command '/{cmd}'. {(meant is null ? "Type /help." : $"Did you mean /{meant}?")}");
            return true;
        }

        switch (cmd)
        {
            case "help":
                Help(arg1, apiHost);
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
                if (WorldSyncService.WeatherSettingOf(arg1) is { } weather)
                {
                    config.Weather = weather;
                    apiHost.WorldSync.SetWeather(weather, double.TryParse(arg2, NumberStyles.Float, CultureInfo.InvariantCulture, out double over) ? (int)(Math.Clamp(over, 0, 600) * 1000) : LiveWeather.AskedMs);
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"Weather -> {config.Weather}");
                }
                else
                    apiHost.EmitLog("WARN", "cmd", $"Valid weathers: {string.Join(", ", WorldSyncService.WeatherSettings)}");
                return true;

            case "time":
                if (int.TryParse(arg1, out int hour))
                {
                    int min = int.TryParse(arg2, out int m) ? m : 0;
                    config.GameHour = Math.Clamp(hour, 0, 23);
                    config.GameMinute = Math.Clamp(min, 0, 59);
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh, setClock: true);
                    apiHost.EmitLog("ADMIN", "cmd", $"Clock -> {config.GameHour:00}:{config.GameMinute:00}");
                }
                return true;

            case "mode":
                if (WorldSyncService.ValidGameModes.Contains(arg1.ToLowerInvariant()))
                {
                    (config.GameMode, config.ModeChosen) = (arg1.ToLowerInvariant(), true);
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

            case "traffic":
                if (TryParseDensityArg(arg1, out double trf))
                {
                    config.TrafficDensity = trf;
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"TrafficDensity -> {config.TrafficDensity:0.00}");
                }
                else
                    apiHost.EmitLog("WARN", "cmd", "Usage: /traffic <0..1.5 | off | low | normal>");
                return true;

            case "peds":
                if (TryParseDensityArg(arg1, out double peds))
                {
                    config.PedDensity = peds;
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.EmitLog("ADMIN", "cmd", $"PedDensity -> {config.PedDensity:0.00}");
                }
                else
                    apiHost.EmitLog("WARN", "cmd", "Usage: /peds <0..1.5 | off | low | normal>");
                return true;

            case "cops":
                bool cops = arg1.Equals("on", StringComparison.OrdinalIgnoreCase) || arg1 == "1" || arg1.Equals("true", StringComparison.OrdinalIgnoreCase);
                config.RandomCopsEnabled = cops;
                ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                apiHost.EmitLog("ADMIN", "cmd", $"RandomCops -> {(cops ? "ON" : "OFF")}");
                return true;

            case "sharedtraffic":
                bool shared = arg1.Equals("on", StringComparison.OrdinalIgnoreCase) || arg1 == "1" || arg1.Equals("true", StringComparison.OrdinalIgnoreCase);
                config.SharedAmbientSync = shared;
                ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                apiHost.EmitLog("ADMIN", "cmd", $"SharedAmbientSync -> {(shared ? "ON" : "OFF")}");
                return true;

            case "areahost":
                apiHost.EmitLog("ADMIN", "cmd", apiHost.UdpRelay?.AreaHost.FormatSummary() ?? "AreaHost: UDP relay stopped");
                return true;

            case "netstats":
                apiHost.EmitLog("ADMIN", "cmd", apiHost.UdpRelay?.FormatSnet2Stats() ?? "SNET2: UDP relay stopped");
                return true;

            case "bucket":
                if (!string.IsNullOrWhiteSpace(arg1) && int.TryParse(arg2, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bucketId))
                {
                    ActiveSession? target = FindOnline(apiHost, arg1);
                    string targetId = target?.PlayerId ?? arg1.Trim();
                    if (target is null && apiHost.UdpRelay?.FindPlayer(targetId) is null) { apiHost.EmitLog("WARN", "cmd", $"Player '{arg1}' not online."); return true; }
                    apiHost.UdpRelay?.SetPlayerRoutingBucket(targetId, bucketId);
                    apiHost.EmitLog("ADMIN", "cmd", $"RoutingBucket -> {target?.Username ?? targetId} = {bucketId}");
                }
                else
                    apiHost.EmitLog("WARN", "cmd", "Usage: /bucket <player> <bucketId>");
                return true;

            case "voice":
                bool voiceOn = arg1.Equals("on", StringComparison.OrdinalIgnoreCase) || arg1 == "1" || arg1.Equals("true", StringComparison.OrdinalIgnoreCase);
                config.VoiceEnabled = voiceOn;
                ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                apiHost.EmitLog("ADMIN", "cmd", $"Voice -> {(voiceOn ? "ON" : "OFF")}");
                return true;

            case "mute":
            case "unmute":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    bool doMute = cmd == "mute";
                    ActiveSession? target = FindOnline(apiHost, arg1);
                    string targetId = target?.PlayerId ?? arg1.Trim();
                    if (doMute) apiHost.UdpRelay?.MuteVoice(targetId);
                    else apiHost.UdpRelay?.UnmuteVoice(targetId);
                    apiHost.Logs.WriteAudit("Console", doMute ? "mute_voice" : "unmute_voice", targetId, target?.Username ?? "");
                    apiHost.EmitLog("ADMIN", "cmd", $"{(doMute ? "Muted" : "Unmuted")} voice for '{target?.Username ?? targetId}'");
                    onUiRefresh?.Invoke();
                }
                return true;

            case "kick":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    ActiveSession? target = FindOnline(apiHost, arg1);
                    if (target is null)
                    {
                        apiHost.EmitLog("WARN", "cmd", $"Player '{arg1}' not online.");
                        return true;
                    }
                    apiHost.KickPlayer(target.PlayerId, arg2, "Console");
                    onUiRefresh?.Invoke();
                }
                return true;

            case "ban":
                Ban(arg1, arg2, apiHost);
                onUiRefresh?.Invoke();
                return true;

            case "unban":
                Unban($"{arg1} {arg2}".Trim(), apiHost);
                onUiRefresh?.Invoke();
                return true;

            case "bans":
                IReadOnlyList<BanRecord> bans = apiHost.Moderation.GetActiveBans();
                apiHost.EmitLog("ADMIN", "cmd", $"Bans -> {bans.Count}");
                foreach (BanRecord b in bans)
                    apiHost.EmitLog("ADMIN", "cmd", $"  {b.Id}  {b.Username ?? "-"}  ({b.PlayerId ?? b.IpAddress})  {(b.ExpiresUtc is { } end ? $"until {end:yyyy-MM-dd HH:mm} UTC" : "for good")}  {b.Reason}");
                return true;

            case "test_ace":
                TestAce(arg1, arg2, apiHost);
                return true;

            case "creator":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    if (arg1.Equals("on", StringComparison.OrdinalIgnoreCase) || arg1.Equals("off", StringComparison.OrdinalIgnoreCase))
                    {
                        config.RequireInitialCharacterCreator = arg1.Equals("on", StringComparison.OrdinalIgnoreCase);
                        ServerConfigStore.Save(config, configPath);
                        apiHost.UpdateConfig(config);
                        apiHost.EmitLog("ADMIN", "cmd", $"RequireInitialCharacterCreator -> {(config.RequireInitialCharacterCreator ? "ON" : "OFF")}");
                        onUiRefresh?.Invoke();
                        return true;
                    }
                    ActiveSession? target = FindOnline(apiHost, arg1);
                    string targetId = target?.PlayerId ?? arg1.Trim();
                    apiHost.Players.ResetCharacterCreation(targetId);
                    apiHost.Commands.Enqueue(targetId, "creator", new Dictionary<string, string>
                    {
                        ["x"] = config.CreatorSpawnX.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["y"] = config.CreatorSpawnY.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["z"] = config.CreatorSpawnZ.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    });
                    apiHost.Logs.WriteAudit("Console", "open_creator", targetId, target?.Username ?? "");
                    apiHost.EmitLog("ADMIN", "cmd", $"Sent '{target?.Username ?? targetId}' to Character Creator Studio.");
                    onUiRefresh?.Invoke();
                }
                return true;

            case "bot":
                ExecuteBotCommand(arg1, arg2, apiHost, config, onUiRefresh);
                return true;

            default:
                if (TryExecuteExtended(cmd, arg1, arg2, apiHost, config, configPath, onUiRefresh))
                    return true;
                apiHost.EmitLog("WARN", "cmd", $"'/{cmd}' does not work here.");
                return true;
        }
    }

    private static void Help(string about, ServerApiHost apiHost)
    {
        ConsoleSources sources = ConsoleSources.From(apiHost);
        if (ConsoleCatalog.Find(about.TrimStart('/')) is { } one)
        {
            foreach (string usage in one.Usages(sources)) apiHost.EmitLog("ADMIN", "cmd", usage);
            apiHost.EmitLog("ADMIN", "cmd", I18n.T(one.HelpKey));
            return;
        }
        const int lineLength = 120;
        string line = "";
        foreach (string usage in ConsoleCatalog.Commands.Where(c => !c.TerminalOnly).SelectMany(c => c.Usages(sources)))
        {
            if (line.Length > 0 && line.Length + usage.Length > lineLength)
            {
                apiHost.EmitLog("ADMIN", "cmd", line);
                line = "";
            }
            line += line.Length == 0 ? usage : "   " + usage;
        }
        apiHost.EmitLog("ADMIN", "cmd", line);
    }

    /// <summary>The hour of the options is the one of the start. Only /time moves the clock that is running.</summary>
    private static void ApplyAndBroadcastWorld(ServerApiHost apiHost, ServerConfig config, string? configPath, Action? onUiRefresh, bool setClock = false)
    {
        if (!string.IsNullOrWhiteSpace(configPath))
            ServerConfigStore.Save(config, configPath);
        apiHost.UpdateConfig(config);
        WorldStateSnapshot running = apiHost.WorldSync.GetSnapshot();
        apiHost.WorldSync.SetEnvironment(config.Weather, setClock ? config.GameHour : running.GameHour,
            setClock ? config.GameMinute : running.GameMinute, config.TimeScale);
        apiHost.WorldSync.SetRules(config.GameMode, config.FriendlyFire, config.ScopeRadiusMeters);
        apiHost.FollowGameMode();
        apiHost.WorldSync.SetPopulation(config.TrafficDensity, config.PedDensity, config.RandomCopsEnabled, config.SharedAmbientSync);
        apiHost.WorldSync.SetVoice(config.VoiceEnabled, config.VoiceProximityMeters);
        apiHost.WorldSync.LiveMenus = config.LiveMenus;
        apiHost.UdpRelay?.BroadcastRaw($"WORLD:{apiHost.WorldSync.SerializeCompactState()}");
        onUiRefresh?.Invoke();
    }

    private static bool TryParseDensityArg(string raw, out double density)
    {
        string s = (raw ?? "").Trim().ToLowerInvariant();
        if (s is "off" or "none" or "zero") { density = 0.0; return true; }
        if (s is "low" or "reduced") { density = 0.4; return true; }
        if (s is "normal" or "default" or "full") { density = 1.0; return true; }
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v))
        {
            density = Math.Clamp(v, 0.0, 1.5);
            return true;
        }
        density = 1.0;
        return false;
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

        if (mode == "double")
        {
            double meters = double.TryParse(vehicleOrName, NumberStyles.Float, CultureInfo.InvariantCulture, out double asked) ? Math.Clamp(asked, 1, 20) : BotDouble.DefaultMeters;
            if (!config.FullSync) apiHost.EmitLog("WARN", "cmd", "/bot double only moves and shoots like you while the full synchronization is off. For the rest: /fullsync on.");
            apiHost.Bot.SpawnBot(apiHost, config, new BotSpawnRequest(null, BotBehavior.Double, OrbitRadius: meters));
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
            "convoy" => BotBehavior.Convoy,
            "handoff" => BotBehavior.Handoff,
            "mirror" => BotBehavior.Mirror,
            "medic" => BotBehavior.Medic,
            "patient" => BotBehavior.Patient,
            _ => BotBehavior.FootOrbit,
        };
        if (behavior == BotBehavior.Handoff && RegistryMode(config) == Net.EntityAuthorityMode.Off)
        {
            apiHost.EmitLog("WARN", "cmd", "/bot handoff needs the entity registry. Turn it on first: /entities vehicles (or traffic, or all).");
            return;
        }
        if (behavior == BotBehavior.Mirror && RegistryMode(config) < Net.EntityAuthorityMode.Traffic)
        {
            apiHost.EmitLog("WARN", "cmd", "/bot mirror repeats the traffic, so the registry must carry it. Turn it on first: /entities traffic (or all).");
            return;
        }
        apiHost.Bot.SpawnBot(apiHost, config, new BotSpawnRequest(null, behavior, veh, behavior == BotBehavior.CombatDuel ? "WEAPON_RIFLE_CARBINE" : "none", behavior == BotBehavior.DriveVehicle ? 16.0 : 4.2, 0.022));
        onUiRefresh?.Invoke();
    }
}
