using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services;

/// <summary>Systems that are on from the start and that somebody can turn off. All of them change with players inside; without a value they show their state.</summary>
public static partial class ConsoleCommandProcessor
{
    private static bool TryExecuteOption(
        string cmd, string arg, string value, ServerApiHost apiHost, ServerConfig config, string? configPath, Action? onUiRefresh)
    {
        switch (cmd)
        {
            case "cipher":
                if (arg.Length > 0) Change(() => config.Cipher = CipherOption.Normalize(arg));
                Report($"Cipher -> {config.Cipher}");
                return true;

            case "netbatch":
                if (arg.Length > 0) Change(() => config.NetBatching = IsOn(arg));
                Report($"NetBatching -> {(config.NetBatching ? "ON" : "OFF")}");
                return true;

            case "netsave":
                if (arg.Length > 0) Change(() => config.NetSaving = IsOn(arg));
                Report($"NetSaving -> {(config.NetSaving ? "ON" : "OFF")} {apiHost.UdpRelay?.FormatSaving()}");
                return true;

            case "synchz":
                var hz = new SyncRates(config.SyncHzFoot, config.SyncHzCars, config.SyncHzTraffic).Valid;
                if (arg.Length > 0)
                {
                    SyncRates? wantedHz = SyncRates.Preset(arg) ?? (int.TryParse(value, out int times) ? hz.With(arg, times) : null);
                    if (wantedHz is not { } chosen) { apiHost.EmitLog("WARN", "cmd", "Usage: /synchz [low|normal|high|max]  or  /synchz <foot|cars|traffic> <times per second>"); return true; }
                    hz = chosen;
                    Change(() => (config.SyncHzFoot, config.SyncHzCars, config.SyncHzTraffic) = (hz.Foot, hz.Cars, hz.Traffic));
                }
                Report($"SyncHz -> {hz}");
                if (config.EntityAuthority.Equals("off", StringComparison.OrdinalIgnoreCase)) Report("SyncHz: the games only hear about it with /entities all");
                return true;

            case "ports":
                if (arg.Equals("check", StringComparison.OrdinalIgnoreCase)) { _ = CheckPortsAsync(apiHost); return true; }
                if (arg.ToLowerInvariant() is not ("" or "on" or "off")) { apiHost.EmitLog("WARN", "cmd", "Usage: /ports [on|off|check]"); return true; }
                if (arg.Length > 0) { Change(() => config.OpenPorts = IsOn(arg)); apiHost.ApplyOpenPorts(); }
                Report($"Ports -> {(config.OpenPorts ? "ON" : "OFF")}, TCP {config.InfoPort}, UDP {config.RelayPort}");
                if (apiHost.IsRunning) { Report(apiHost.PortVerdict.Title); Report(apiHost.PortAdvice); }
                return true;

            case "invite":
                if (arg.ToLowerInvariant() is not ("" or "on" or "off")) { apiHost.EmitLog("WARN", "cmd", "Usage: /invite [on|off]"); return true; }
                if (arg.Length > 0) { Change(() => config.InviteCode = IsOn(arg)); apiHost.ApplyInvite(); }
                Report($"Invite -> {(config.InviteCode ? apiHost.InviteText : "OFF")} | {apiHost.InviteAdvice}");
                return true;

            case "oneport":
                if (arg.ToLowerInvariant() is not ("" or "on" or "off")) { apiHost.EmitLog("WARN", "cmd", "Usage: /oneport [on|off]"); return true; }
                if (arg.Length > 0) Change(() => config.OnePort = IsOn(arg));
                Report($"OnePort -> {(config.OnePort ? "ON" : "OFF")}, UDP {config.RelayPort} | {apiHost.OnePortStatus}");
                return true;

            case "downloads":
                var usual = new ServerConfig();
                if (arg.Equals("off", StringComparison.OrdinalIgnoreCase)) Change(() => (config.DownloadTotalMbps, config.DownloadClientMbps) = (0, 0));
                else if (arg.Equals("on", StringComparison.OrdinalIgnoreCase)) Change(() => (config.DownloadTotalMbps, config.DownloadClientMbps) = (usual.DownloadTotalMbps, usual.DownloadClientMbps));
                else if (int.TryParse(arg, out int all) && all > 0)
                    Change(() => (config.DownloadTotalMbps, config.DownloadClientMbps) = (Math.Min(all, 10000), int.TryParse(value, out int each) && each > 0 ? Math.Min(each, 10000) : Math.Min(all, config.DownloadClientMbps is > 0 and var had ? had : usual.DownloadClientMbps)));
                else if (arg.Length > 0) { apiHost.EmitLog("WARN", "cmd", "Usage: /downloads [on|off]  or  /downloads <Mbps in all> [Mbps each]"); return true; }
                Report($"Downloads -> {apiHost.DownloadStatus}");
                return true;

            case "trafficlimit":
                if (int.TryParse(arg, out int cars)) Change(() => config.TrafficLimit = Math.Clamp(cars, 16, 110));
                Report($"TrafficLimit -> {config.TrafficLimit} shared cars for each game");
                return true;

            case "keepcars":
                if (arg.Length > 0) Change(() => config.KeepCarsMinutes = int.TryParse(arg, out int minutes) ? Math.Clamp(minutes, 0, EntityRegistryOptions.MostKeepMinutes) : IsOn(arg) ? EntityRegistryOptions.NormalKeepMinutes : 0);
                Report($"KeepCars -> {(config.KeepCarsMinutes == 0 ? "OFF" : $"{config.KeepCarsMinutes} minutes")} {apiHost.UdpRelay?.ParkedCars().Count ?? 0} cars");
                return true;

            case "carsteal":
                if (arg.Length > 0) Change(() => config.CarTheft = IsOn(arg));
                Report($"CarTheft -> {(config.CarTheft ? "ON" : "OFF")}");
                return true;

            case "oldlaunchers":
                if (arg.Length > 0) Change(() => config.AllowOldLaunchers = IsOn(arg));
                Report($"AllowOldLaunchers -> {(config.AllowOldLaunchers ? "ON" : "OFF")}");
                return true;

            case "names":
                bool block = arg.Equals("block", StringComparison.OrdinalIgnoreCase), allow = arg.Equals("allow", StringComparison.OrdinalIgnoreCase);
                if (arg.Length > 0 && !(block || allow) && arg.ToLowerInvariant() is not ("on" or "off") || (block || allow) && value.Trim().Length < 2)
                {
                    apiHost.EmitLog("WARN", "cmd", "Usage: /names [on|off]  or  /names <block|allow> <word>");
                    return true;
                }
                if (block || allow) Change(() => config.BlockedNameWords = PlayerNames.With(config.BlockedNameWords, value, block));
                else if (arg.Length > 0) Change(() => config.UniqueNames = IsOn(arg));
                Report($"UniqueNames -> {(config.UniqueNames ? "ON" : "OFF")} | words that no name may have: {(config.BlockedNameWords.Count > 0 ? string.Join(", ", config.BlockedNameWords) : "none")}");
                return true;

            case "worldlog":
                if (arg.Length > 0) Change(() => config.WorldLog = IsOn(arg));
                Report($"WorldLog -> {apiHost.WorldLog.Format()}");
                return true;

            case "clientscripts":
                if (arg.Length > 0) Change(() => config.ClientScripts = IsOn(arg));
                Report($"ClientScripts -> {(config.ClientScripts ? "ON" : "OFF")} {apiHost.FormatScripts()}");
                return true;

            case "nui":
                if (arg.Length > 0) Change(() => config.Nui = NuiOption.Normalize(arg));
                Report($"Nui -> {config.Nui.ToUpperInvariant()}");
                if (!config.ClientScripts) Report("Nui: the pages belong to the resources, that also need /clientscripts on");
                return true;

            case "pvp":
                if (PvpService.Parse(arg) is { } rule) Change(() => apiHost.SetPvpRule(rule));
                Report($"Pvp -> {PvpService.NameOf(apiHost.Pvp.Rule).ToUpperInvariant()}");
                return true;

            case "natives":
                if (value.Length > 0 && arg.ToLowerInvariant() is "on" or "off") Change(() => config.NativesOff = GameFunctionOption.With(config.NativesOff, value, arg.Equals("on", StringComparison.OrdinalIgnoreCase)));
                else if (arg.ToLowerInvariant() is GameFunctionOption.All or GameFunctionOption.Checked) Change(() => config.Natives = GameFunctionOption.Normalize(arg));
                else if (arg.Length > 0) { apiHost.EmitLog("WARN", "cmd", "Usage: /natives [all|checked]  or  /natives <on|off> <name of the function>  or  /natives <on|off> fivem, for the ones of FiveM"); return true; }
                if (arg.Length > 0) apiHost.ApplyGameFunctions();
                Report($"Natives -> {GameFunctionOption.Normalize(config.Natives).ToUpperInvariant()}{(config.NativesOff.Length > 0 ? $", without {config.NativesOff}" : "")}");
                return true;

            case "dialect":
                string of = arg.Length == 0 || value.Length == 0 ? "*" : arg, wanted = value.Length > 0 ? value : arg;
                if (wanted.Length > 0 && ResourceDialect.Parse(wanted) is null && !wanted.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    apiHost.EmitLog("WARN", "cmd", "Usage: /dialect [resource] <fivem|gta6|auto>");
                    return true;
                }
                if (wanted.Length > 0) { Change(() => config.Dialects = ResourceDialect.With(config.Dialects, of, wanted)); apiHost.RestartForDialect(of); }
                Report($"Dialect -> {ResourceDialect.NameOf(ResourceDialect.Chosen(config.Dialects).GetValueOrDefault("*"))} for the resources that do not say theirs");
                foreach (string line in apiHost.FormatDialects()) Report(line);
                return true;

            case "base" when value.Equals("copy", StringComparison.OrdinalIgnoreCase):
                if (apiHost.CopyBaseResource(arg, Change) is { } copy)
                {
                    string folder = apiHost.Resources.DirectoryPath;
                    if (copy.Copied.Count > 0) Report($"Copied to {folder}: {string.Join(", ", copy.Copied)}. Change it there: it is the one that runs now.");
                    if (copy.Already.Count > 0) Report($"Not copied, because your folder already has it: {string.Join(", ", copy.Already)}. It stays as it is.");
                }
                else apiHost.EmitLog("WARN", "cmd", $"There is no '{arg}' among the resources of the server");
                return true;

            // A name alone, or a word that is neither: it says how they are. It never turns everything off by mistake.
            case "base" when arg.Length > 0 && (value.Length > 0 ? value : arg).ToLowerInvariant() is not ("on" or "off"):
                apiHost.EmitLog("WARN", "cmd", "Usage: /base <on|off>  or  /base <name> <on|off|copy>");
                foreach (string line in apiHost.FormatBaseResources()) Report(line);
                return true;

            case "base":
                if (arg.Length > 0 && !apiHost.SetBaseResource(value.Length > 0 ? arg : null, IsOn(value.Length > 0 ? value : arg), Change))
                {
                    apiHost.EmitLog("WARN", "cmd", $"There is no '{arg}' among the resources of the server");
                    return true;
                }
                foreach (string line in apiHost.FormatBaseResources()) Report(line);
                return true;

            case "web" when arg.ToLowerInvariant() is "allow" or "forget":
                if (WebPlace.Read(value) is not { } place) { apiHost.EmitLog("WARN", "cmd", $"Usage: /web {arg} <name, address or range, with a port or without it>, such as nas.lan:8080 or 192.168.1.0/24"); return true; }
                Change(() => config.WebAllow = Resources.StoppedResources.With(config.WebAllow, place.Text, arg.Equals("allow", StringComparison.OrdinalIgnoreCase)));
                goto case "web";

            case "web":
                if (arg.ToLowerInvariant() is not ("" or "allow" or "forget")) Change(() => config.ResourceWeb = IsOn(arg));
                Report($"Web -> {(config.ResourceWeb ? "ON" : "OFF")}. Inside this network the resources may ask: {(config.WebAllow.Length == 0 ? "only this server" : config.WebAllow)}");
                return true;

            case "import":
                if (arg.Length == 0) apiHost.EmitLog("WARN", "cmd", "Usage: /import \"<folder of a FiveM or VI-MP server>\"");
                else if (apiHost.MayRead(value.Length > 0 ? $"{arg} {value}" : arg) is { } other) apiHost.AnalyzeServer(other);
                else apiHost.EmitLog("WARN", "cmd", I18n.T("str.files.not_here"));
                return true;

            case "db":
                if (arg.Equals("import", StringComparison.OrdinalIgnoreCase)) { apiHost.ImportSql(value); return true; }
                if (arg.Equals("tables", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.Length > 0) Change(() => config.DatabaseTables = IsOn(value));
                    Report($"Database tables of the resources -> {(config.DatabaseTables ? "ON" : "OFF")}");
                    return true;
                }
                if (arg.Length > 0) { Change(() => config.Database = IsOn(arg)); apiHost.Database.Enabled = config.Database; }
                Report($"Database -> {apiHost.Database.Status}");
                return true;

            case "set" or "setr":
                if (value.Length > 0 && !apiHost.ChangeSetting(arg, value.Trim().Trim('"'), cmd == "setr"))
                    apiHost.EmitLog("WARN", "cmd", $"{arg} has a password inside, and /setr sends it to every player. Write it with /set.");
                else if (arg.Length == 0) apiHost.EmitLog("WARN", "cmd", $"Usage: /{cmd} <setting> <value>");
                else Report($"{arg} -> {apiHost.SettingShown(arg) ?? "without a value"}{(value.Length > 0 ? ". To keep it after closing the server, write it in server.cfg" : "")}");
                return true;

            case "js":
                if (arg.Length > 0 && config.JavaScript != IsOn(arg)) { Change(() => config.JavaScript = IsOn(arg)); apiHost.RestartForJavaScript(); }
                Report($"JavaScript in the resources -> {(config.JavaScript ? "ON" : "OFF")}");
                return true;

            case "frameworks":
                if (arg.Length > 0) Change(() => apiHost.SetFrameworks(IsOn(arg)));
                Report($"Frameworks -> {(config.Frameworks ? "ON" : "OFF")}{(apiHost.FrameworksRunning is { Count: > 0 } running ? $", running: {string.Join(", ", running)}" : "")}");
                return true;

            case "fullsync":
                if (value.Length > 0 && FullSyncParts.Names.Contains(arg, StringComparer.OrdinalIgnoreCase))
                    Change(() => config.FullSyncWithout = FullSyncParts.With(config.FullSyncWithout, arg, IsOn(value)));
                else if (arg.Length > 0) Change(() => config.FullSync = IsOn(arg));
                Report($"FullSync -> {(config.FullSync ? "ON" : "OFF")} {apiHost.UdpRelay?.FormatLive()}");
                // Characters and vehicles are the ones of the registry: without it only the players are covered.
                if (config.FullSync && !config.EntityAuthority.Equals("all", StringComparison.OrdinalIgnoreCase)) Report("FullSync: police, NPCs and vehicles also need /entities all");
                return true;

            case "anticheat":
                string? penalties = value.Length > 0 ? AntiCheatPenalty.With(config.AntiCheatPenalties, arg, value.Split(' ')[0], value.Split(' ').ElementAtOrDefault(1) ?? "") : null;
                if (penalties is null && (value.Length > 0 || arg.Length > 0 && arg.ToLowerInvariant() is not (AntiCheatOption.Off or AntiCheatOption.Record)))
                {
                    apiHost.EmitLog("WARN", "cmd", $"Usage: /anticheat [record|off]  or  /anticheat <{string.Join('|', AntiCheatPenalty.Rules)}> <off|kick|ban> [30m|2h|7d|perm]");
                    return true;
                }
                if (penalties is not null) Change(() => config.AntiCheatPenalties = penalties);
                else if (arg.Length > 0) Change(() => config.AntiCheat = AntiCheatOption.Normalize(arg));
                Report($"AntiCheat -> {config.AntiCheat} {apiHost.UdpRelay?.Recorder.Format()} | {(config.AntiCheatPenalties.Length == 0 ? "nobody is punished" : $"three times in ten minutes: {config.AntiCheatPenalties.Replace(",", ", ")}")}");
                if (config.AntiCheatPenalties.Length > 0 && !AntiCheatOption.IsRecording(config.AntiCheat)) Report("AntiCheat: it looks at nothing while it is off. To look: /anticheat record");
                if (arg.Length > 0) return true;
                foreach (AntiCheatRecord r in apiHost.UdpRelay?.Recorder.Recent(10) ?? []) Report($"{r.Utc.ToLocalTime():HH:mm:ss} {r}");
                return true;
        }
        return false;

        void Change(Action apply)
        {
            apply();
            if (configPath is not null) ServerConfigStore.Save(config, configPath);
            apiHost.UpdateConfig(config);
            apiHost.Logs.WriteAudit("Console", cmd, "*", arg.ToLowerInvariant());
            onUiRefresh?.Invoke();
        }

        void Report(string text) => apiHost.EmitLog("ADMIN", "cmd", text);
    }

    private static bool IsOn(string text) => text.Equals("on", StringComparison.OrdinalIgnoreCase);
}
