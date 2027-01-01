using System.Globalization;

namespace ScarlettServer.Services;

public static partial class ConsoleCommandProcessor
{
    private static bool TryExecuteExtended(
        string cmd,
        string arg1,
        string arg2,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath,
        Action? onUiRefresh)
    {
        if (TryExecuteOption(cmd, arg1, arg2, apiHost, config, configPath, onUiRefresh)) return true;
        switch (cmd)
        {
            case "players":
                // The number is the one that the commands of the resources ask for: /setjob 1 police 1.
                var online = apiHost.GetOnlineSessions().Select(s => (Number: apiHost.ScriptWorld?.NumberOf(s.PlayerId) ?? 0, s.Username, s.PlayerId)).OrderBy(p => p.Number).ToList();
                apiHost.EmitLog("ADMIN", "cmd", $"Players -> {online.Count}");
                foreach (var (number, name, id) in online)
                {
                    // Where it stands, as it is written in the configuration of a resource.
                    string at = apiHost.UdpRelay?.FindPlayer(id) is { } p ? FormattableString.Invariant($"  at {p.X:0.0}, {p.Y:0.0}, {p.Z:0.0}") : "";
                    apiHost.EmitLog("ADMIN", "cmd", $"  {(number > 0 ? number.ToString(CultureInfo.InvariantCulture) : "-")}  {name}  ({id}){at}");
                }
                return true;

            case "preset":
                if (WorldPresetService.TryApply(arg1, config, apiHost.WorldSync, configPath, out WorldPresetInfo? preset) && preset is not null)
                {
                    apiHost.UpdateConfig(config);
                    apiHost.FollowGameMode();
                    apiHost.UdpRelay?.BroadcastRaw($"WORLD:{apiHost.WorldSync.SerializeCompactState()}");
                    apiHost.Logs.WriteAudit("Console", "apply_preset", preset.Id, preset.Name);
                    apiHost.EmitLog("ADMIN", "cmd", $"Preset '{preset.Id}' applied ({preset.Name}).");
                    onUiRefresh?.Invoke();
                }
                else
                {
                    apiHost.EmitLog("WARN", "cmd", $"Usage: /preset <{string.Join("|", WorldPresetService.Presets.Select(p => p.Id))}>");
                }
                return true;

            case "warn":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    ActiveSession? target = FindOnline(apiHost, arg1);
                    string targetId = target?.PlayerId ?? arg1.Trim();
                    string reason = string.IsNullOrWhiteSpace(arg2) ? "Staff warning" : arg2.Trim();
                    apiHost.Commands.Enqueue(targetId, "announce", new Dictionary<string, string> { ["text"] = $"[WARN] {reason}" });
                    apiHost.Logs.WriteAudit("Console", "warn", targetId, reason);
                    apiHost.Webhooks.Enqueue(config, "admin", "Player Warned", $"`{target?.Username ?? targetId}` warned: {reason}", 0xE6A23C);
                    apiHost.EmitLog("ADMIN", "cmd", $"Warned '{target?.Username ?? targetId}': {reason}");
                }
                return true;

            case "entities":
                HandleEntitiesCommand(arg1, apiHost, config, configPath, onUiRefresh);
                return true;

            case "livemenus":
                if (arg1.Length > 0)
                {
                    config.LiveMenus = arg1.Equals("on", StringComparison.OrdinalIgnoreCase);
                    ApplyAndBroadcastWorld(apiHost, config, configPath, onUiRefresh);
                    apiHost.Logs.WriteAudit("Console", "livemenus", "*", config.LiveMenus ? "on" : "off");
                }
                apiHost.EmitLog("ADMIN", "cmd", $"LiveMenus -> {(config.LiveMenus ? "ON" : "OFF")}");
                return true;

            case "netcut":
                int seconds = int.TryParse(arg1, NumberStyles.Integer, CultureInfo.InvariantCulture, out int asked)
                    ? Math.Clamp(asked, 1, ScarlettUdpRelay.MaxNetCutSeconds) : 20;
                if (apiHost.UdpRelay is not { } relay)
                {
                    apiHost.EmitLog("WARN", "cmd", "Start the server first.");
                    return true;
                }
                relay.CutNetwork(TimeSpan.FromSeconds(seconds));
                apiHost.Logs.WriteAudit("Console", "netcut", "*", $"{seconds}s");
                apiHost.EmitLog("ADMIN", "cmd", $"Simulated network cut: {seconds} s without players.");
                return true;

            case "restart":
                Restart(arg1, arg2, apiHost, config, configPath, onUiRefresh);
                return true;

            case "resetkey":
                if (string.IsNullOrWhiteSpace(arg1))
                    apiHost.EmitLog("WARN", "cmd", "Usage: /resetkey <playerId>");
                else if (apiHost.ResetPlayerIdentity(arg1.Trim(), "Console"))
                    apiHost.EmitLog("ADMIN", "cmd", $"Identity key of '{arg1.Trim()}' cleared: the next join binds a new one.");
                else
                    apiHost.EmitLog("WARN", "cmd", $"No identity key stored for '{arg1.Trim()}'.");
                return true;

            case "tp":
            case "bring":
                HandleTpCommand(cmd, arg1, arg2, apiHost, config);
                return true;

            case "god" or "heal" or "fix" or "car" or "give" or "nopolice" or "wanted":
                OrderPlayer(cmd, arg1, arg2, apiHost);
                return true;

            case "resource":
                if (string.IsNullOrWhiteSpace(arg1) || arg1.Equals("reload", StringComparison.OrdinalIgnoreCase))
                {
                    var reloaded = apiHost.Resources.ScanAndReload();
                    apiHost.CoreEconomy.ReloadFromResources(apiHost.Resources);
                    apiHost.EmitLog("ADMIN", "cmd", $"Resources reloaded: {reloaded.Count}");
                    onUiRefresh?.Invoke();
                }
                else if (arg1.ToLowerInvariant() is "start" or "restart" && !string.IsNullOrWhiteSpace(arg2))
                {
                    bool ok = apiHost.SetResourceWanted(arg2.Trim(), true);  // one that is running starts again
                    apiHost.EmitLog(ok ? "ADMIN" : "WARN", "cmd", ok ? $"{(arg1.Length > 5 ? "Restarted" : "Started")} resource '{arg2.Trim()}'" : $"Unknown resource '{arg2.Trim()}'");
                    onUiRefresh?.Invoke();
                }
                else if (arg1.Equals("stop", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(arg2))
                {
                    bool ok = apiHost.SetResourceWanted(arg2.Trim(), false);
                    apiHost.EmitLog(ok ? "ADMIN" : "WARN", "cmd", ok ? $"Stopped resource '{arg2.Trim()}'" : $"Unknown resource '{arg2.Trim()}'");
                    onUiRefresh?.Invoke();
                }
                else if (arg1.Equals("new", StringComparison.OrdinalIgnoreCase)) NewResource(arg2, apiHost, onUiRefresh);
                else if (arg1.Equals("usage", StringComparison.OrdinalIgnoreCase)) SayUsage(apiHost);
                else if (arg1.Equals("test", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(arg2)) TestResource(arg2.Trim(), apiHost);
                else
                {
                    apiHost.EmitLog("WARN", "cmd", "Usage: /resource <reload|start <id>|restart <id>|stop <id>|test <id>|usage|new <empty|page|phone> <name> [js]>");
                }
                return true;

            case "bazaar":
                Bazaar(arg1, arg2.Trim(), apiHost, onUiRefresh);
                return true;

            case "model":
                Model(arg1, arg2.Trim(), apiHost, onUiRefresh);
                return true;

            case "webhooks":
                apiHost.EmitLog("ADMIN", "cmd", $"Webhooks: pending={apiHost.Webhooks.PendingCount} delivered={apiHost.Webhooks.DeliveredCount} failed={apiHost.Webhooks.FailedAttemptCount} dead={apiHost.Webhooks.DeadLetterCount}");
                return true;

            case "staffshift":
                if (arg1.Equals("end", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(arg2))
                {
                    bool ok = apiHost.Staff.EndShift(arg2.Trim());
                    apiHost.EmitLog("ADMIN", "cmd", ok ? $"Ended shift for '{arg2.Trim()}'" : $"No active shift for '{arg2.Trim()}'");
                }
                else if (!string.IsNullOrWhiteSpace(arg1))
                {
                    string[] sub = arg2.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    string role = sub.Length >= 1 ? sub[0] : "mod";
                    int mins = sub.Length >= 2 && int.TryParse(sub[1], out int m) ? m : 120;
                    StaffShiftEntry sh = apiHost.Staff.StartShift(arg1.Trim(), role, mins, "Console");
                    apiHost.EmitLog("ADMIN", "cmd", $"Shift started: {sh.PlayerId} ({sh.Role}) until {sh.ExpiresUtc:HH:mm} UTC");
                }
                else
                {
                    apiHost.EmitLog("ADMIN", "cmd", $"Active shifts: {apiHost.Staff.GetActiveShifts().Count}");
                }
                return true;

            case "approve":
                if (!string.IsNullOrWhiteSpace(arg1))
                {
                    bool approve = !arg2.StartsWith("reject", StringComparison.OrdinalIgnoreCase);
                    var res = apiHost.Staff.ResolveApproval(arg1.Trim(), approve, "Console", arg2, enforceDistinctReviewer: false);
                    apiHost.EmitLog("ADMIN", "cmd", $"Approval {arg1.Trim()} -> {res.Code}");
                }
                return true;

            case "kvp":
                if (!string.IsNullOrWhiteSpace(arg1) && !string.IsNullOrWhiteSpace(arg2))
                {
                    string[] parts = arg2.Split('=', 2);
                    if (parts.Length == 2)
                    {
                        apiHost.Kvp.SetString(arg1.Trim(), parts[0].Trim(), parts[1]);
                        apiHost.EmitLog("ADMIN", "cmd", $"KVP [{arg1.Trim()}] {parts[0].Trim()} saved.");
                    }
                    else
                    {
                        string? v = apiHost.Kvp.GetString(arg1.Trim(), arg2.Trim());
                        apiHost.EmitLog("ADMIN", "cmd", $"KVP [{arg1.Trim()}] {arg2.Trim()} = {v ?? "<null>"}");
                    }
                }
                return true;

            case "statebag":
                if (!string.IsNullOrWhiteSpace(arg1) && !string.IsNullOrWhiteSpace(arg2))
                {
                    string[] parts = arg2.Split('=', 2);
                    if (parts.Length == 2)
                    {
                        var entry = apiHost.StateBags.Set(arg1.Trim(), parts[0].Trim(), parts[1]);
                        apiHost.EmitLog("ADMIN", "cmd", $"StateBag {entry.BagName}:{entry.Key} v{entry.Version} saved.");
                    }
                    else
                    {
                        var vals = apiHost.StateBags.GetBag(arg1.Trim());
                        apiHost.EmitLog("ADMIN", "cmd", $"StateBag {arg1.Trim()}: {vals.Count} keys");
                    }
                }
                return true;

            default:
                return false;
        }
    }

    private static void HandleTpCommand(string cmd, string arg1, string arg2, ServerApiHost apiHost, ServerConfig config)
    {
        ActiveSession? target = FindOnline(apiHost, arg1);
        if (target is null)
        {
            apiHost.EmitLog("WARN", "cmd", $"Player '{arg1}' is not online.");
            return;
        }

        if (cmd == "bring")
        {
            apiHost.ExecuteAdminAction(target.PlayerId, "teleport", new Dictionary<string, string>
            {
                ["x"] = config.WorldSpawnX.ToString("0.##", CultureInfo.InvariantCulture),
                ["y"] = config.WorldSpawnY.ToString("0.##", CultureInfo.InvariantCulture),
                ["z"] = config.WorldSpawnZ.ToString("0.##", CultureInfo.InvariantCulture),
            }, "Console");
            return;
        }

        string[] coords = arg2.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (coords.Length >= 3
            && double.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            && double.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            && double.TryParse(coords[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            apiHost.ExecuteAdminAction(target.PlayerId, "teleport", new Dictionary<string, string>
            {
                ["x"] = x.ToString("0.##", CultureInfo.InvariantCulture),
                ["y"] = y.ToString("0.##", CultureInfo.InvariantCulture),
                ["z"] = z.ToString("0.##", CultureInfo.InvariantCulture),
            }, "Console");
        }
        else
        {
            apiHost.EmitLog("WARN", "cmd", "Usage: /tp <player> <x> <y> <z>");
        }
    }

    /// <summary>First by the id, that nobody chooses, and only then by the name.</summary>
    private static ActiveSession? FindOnline(ServerApiHost apiHost, string query)
    {
        IReadOnlyList<ActiveSession> here = apiHost.GetOnlineSessions();
        return here.FirstOrDefault(s => s.PlayerId.Equals(query, StringComparison.OrdinalIgnoreCase))
            ?? here.FirstOrDefault(s => s.Username.Equals(query, StringComparison.OrdinalIgnoreCase));
    }

    private static Net.EntityAuthorityMode RegistryMode(ServerConfig config) =>
        EntityAuthorityOption.TryParse(config.EntityAuthority, out Net.EntityAuthorityMode mode) ? mode : Net.EntityAuthorityMode.Off;

    private static void HandleEntitiesCommand(
        string arg, ServerApiHost apiHost, ServerConfig config, string? configPath, Action? onUiRefresh)
    {
        if (string.IsNullOrWhiteSpace(arg))
        {
            apiHost.EmitLog("INFO", "cmd", apiHost.UdpRelay?.Entities.FormatSummary() ?? "entities: relay not running");
            return;
        }
        if (!EntityAuthorityOption.TryParse(arg, out Net.EntityAuthorityMode mode))
        {
            apiHost.EmitLog("WARN", "cmd", $"Usage: /entities <{EntityAuthorityOption.Usage}>");
            return;
        }
        config.EntityAuthority = EntityAuthorityOption.Format(mode);
        if (configPath is not null) ServerConfigStore.Save(config, configPath);
        apiHost.UpdateConfig(config);
        apiHost.Logs.WriteAudit("Console", "entities", "*", config.EntityAuthority);
        apiHost.EmitLog("ADMIN", "cmd", $"EntityAuthority -> {config.EntityAuthority}");
        onUiRefresh?.Invoke();
    }
}
