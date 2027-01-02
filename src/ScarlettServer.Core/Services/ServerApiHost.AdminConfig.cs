using System.Reflection;
using System.Text.Json;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <param name="Password">The one to enter the server. Null leaves it as it is, and empty takes it away.</param>
internal sealed record AdminConfigInput(Dictionary<string, JsonElement>? Changes, string? Password);

/// <summary>The settings of the server from outside: what each one may be, and changing them with players inside.</summary>
public sealed partial class ServerApiHost
{
    private readonly object _settingsGate = new();

    /// <summary>It is said whether they have something, never what.</summary>
    private static readonly HashSet<string> Secret = [nameof(ServerConfig.AdminApiKey), nameof(ServerConfig.RconPassword), nameof(ServerConfig.PasswordSalt), nameof(ServerConfig.PasswordHash), nameof(ServerConfig.DiscordWebhookUrl)];

    /// <summary>They have their own routes, or the server keeps them for itself.</summary>
    private static readonly HashSet<string> NotByHand =
    [
        nameof(ServerConfig.ServerId), nameof(ServerConfig.AdminApiKey), nameof(ServerConfig.PasswordSalt), nameof(ServerConfig.PasswordHash), nameof(ServerConfig.RequiredMods), nameof(ServerConfig.DefaultsVersion),
        nameof(ServerConfig.ModeChosen), nameof(ServerConfig.BaseResources), nameof(ServerConfig.CopiedResources), nameof(ServerConfig.StoppedResources), nameof(ServerConfig.Dialects),
    ];

    /// <summary>They are read when the server opens.</summary>
    private static readonly HashSet<string> NeedRestart =
    [
        nameof(ServerConfig.InfoPort), nameof(ServerConfig.RelayPort), nameof(ServerConfig.TransportMode), nameof(ServerConfig.RelayExePath), nameof(ServerConfig.EnableLanDiscovery), nameof(ServerConfig.LanDiscoveryPort),
        nameof(ServerConfig.RconEnabled), nameof(ServerConfig.RconBindAddress), nameof(ServerConfig.RconPort), nameof(ServerConfig.RconPassword),
    ];

    private static readonly HashSet<string> OfTheWorld =
    [
        nameof(ServerConfig.Weather), nameof(ServerConfig.GameHour), nameof(ServerConfig.GameMinute), nameof(ServerConfig.TimeScale), nameof(ServerConfig.GameMode), nameof(ServerConfig.FriendlyFire),
        nameof(ServerConfig.ScopeRadiusMeters), nameof(ServerConfig.TrafficDensity), nameof(ServerConfig.PedDensity), nameof(ServerConfig.RandomCopsEnabled), nameof(ServerConfig.SharedAmbientSync),
        nameof(ServerConfig.VoiceEnabled), nameof(ServerConfig.VoiceProximityMeters), nameof(ServerConfig.LiveMenus),
    ];

    private AdminReply? AnswerConfig(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/config")) return AdminReply.Ok(new { ok = true, hosted = Hosted is not null, hasPassword = _config.PasswordHash.Length > 0, settings = ServerConfigCheck.Settings.Values.Where(s => s.CanWrite).Select(Describe) });
        return ask.Posts("/api/admin/config") ? ChangeSettings(ask.Read<AdminConfigInput>()) : null;
    }

    private bool IsLocked(string name) => NotByHand.Contains(name) || Hosted?.IsLocked(name) == true;

    private object Describe(PropertyInfo setting)
    {
        object? value = setting.GetValue(_config);
        bool secret = Secret.Contains(setting.Name);
        (double Least, double Most)? range = ServerConfigCheck.Ranges.TryGetValue(setting.Name, out var r) ? r : null;
        double? most = Hosted?.MostOf(setting.Name) ?? (range?.Most is { } top && top < int.MaxValue ? top : null);
        return new
        {
            name = setting.Name,
            type = TypeOf(setting.PropertyType),
            value = secret ? null : value,
            isSet = value is string text ? text.Length > 0 : value is not null,
            usual = secret ? null : setting.GetValue(Usual),
            least = range?.Least,
            most,
            zero = ServerConfigCheck.MayBeZero.Contains(setting.Name),
            words = ServerConfigCheck.Words.GetValueOrDefault(setting.Name),
            locked = IsLocked(setting.Name),
            secret,
            restart = NeedRestart.Contains(setting.Name),
        };
    }

    private static readonly ServerConfig Usual = new() { ServerId = "" };

    private static string TypeOf(Type type) =>
        type == typeof(bool) ? "switch" : type == typeof(int) ? "whole" : type == typeof(double) ? "number" : type == typeof(string) ? "text" : type == typeof(List<string>) ? "lines" : "other";

    /// <summary>All of them or none: half of what somebody wrote is worse than an error.</summary>
    private AdminReply ChangeSettings(AdminConfigInput want)
    {
        var changes = new Dictionary<string, object>();
        var problems = new Dictionary<string, string>();
        foreach ((string name, JsonElement sent) in want.Changes ?? [])
        {
            if (!ServerConfigCheck.Settings.TryGetValue(name, out PropertyInfo? setting) || !setting.CanWrite) { problems[name] = I18n.T("str.api.setting_unknown"); continue; }
            if (IsLocked(setting.Name)) { problems[setting.Name] = I18n.T("str.api.setting_locked"); continue; }
            (object? value, string? wrong) = ServerConfigCheck.Read(setting, sent);
            if (wrong is null && setting.Name == nameof(ServerConfig.DiscordWebhookUrl) && Hosted is not null && value is string { Length: > 0 } url && !Hosting.HostedMode.IsDiscord(url)) wrong = I18n.T("str.hosted.only_discord");
            if (wrong is null && Hosted?.MostOf(setting.Name) is { } top && Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) > top) wrong = I18n.F("str.hosted.most_fmt", top);
            if (wrong is not null) problems[setting.Name] = wrong;
            else changes[setting.Name] = value!;
        }
        if (want.Password is { Length: > 128 }) problems["Password"] = I18n.T("str.api.too_big");
        if (problems.Count > 0) return new AdminReply(400, new { ok = false, message = string.Join(" ", problems.Select(p => $"{p.Key}: {p.Value}")), problems });

        HashSet<string> changed = [.. changes.Where(c => !Same(ServerConfigCheck.Settings[c.Key].GetValue(_config), c.Value)).Select(c => c.Key)];
        if (want.Password is not null) changed.Add(nameof(ServerConfig.PasswordHash));
        if (changed.Count > 0)
        {
            ChangeFromOutside(() =>
            {
                foreach (string name in changed) if (changes.TryGetValue(name, out object? value)) ServerConfigCheck.Settings[name].SetValue(_config, value);
                if (want.Password is { } password) (_config.PasswordSalt, _config.PasswordHash) = password.Length == 0 ? ("", "") : PasswordHasher.CreateHash(password);
            });
            FollowSettings(changed);
            Logs.WriteAudit(RemoteActor, "config", "*", string.Join(", ", changed.Order(StringComparer.Ordinal)));
        }
        return AdminReply.Ok(new { ok = true, changed = changed.Order(StringComparer.Ordinal), restart = !InMaintenance && changed.Overlaps(NeedRestart) });
    }

    private static bool Same(object? a, object? b) => a is List<string> one && b is List<string> other ? one.SequenceEqual(other) : Equals(a, b);

    /// <summary>What does not follow the setting by itself. The orders of the console do the same after each one.</summary>
    private void FollowSettings(IReadOnlySet<string> changed)
    {
        bool Any(params string[] names) => names.Any(changed.Contains);
        if (Any(nameof(ServerConfig.Language))) I18n.Apply(_config.Language);
        if (Any(nameof(ServerConfig.Weather))) WorldSync.SetWeather(_config.Weather);
        if (changed.Overlaps(OfTheWorld)) ShowWorld(setClock: Any(nameof(ServerConfig.GameHour), nameof(ServerConfig.GameMinute)));
        if (InMaintenance) return;
        if (Any(nameof(ServerConfig.OpenPorts))) ApplyOpenPorts();
        if (Any(nameof(ServerConfig.InviteCode))) ApplyInvite();
        if (Any(nameof(ServerConfig.Pvp)) && PvpService.Parse(_config.Pvp) is { } rule) SetPvpRule(rule);
        if (Any(nameof(ServerConfig.Natives), nameof(ServerConfig.NativesOff))) ApplyGameFunctions();
        if (Any(nameof(ServerConfig.Database))) Database.Enabled = _config.Database;
        if (Any(nameof(ServerConfig.JavaScript))) RestartForJavaScript();
        if (Any(nameof(ServerConfig.Frameworks))) SetFrameworks(_config.Frameworks);
    }

    /// <summary>After a backup: what the file says now is what the server has. The key of who asks goes on being the one of before.</summary>
    private void TakeSettingsFromFile()
    {
        ServerConfig read = ServerConfigStore.Load(ConfigFilePath);
        var changed = new HashSet<string>();
        ChangeFromOutside(() =>
        {
            foreach (PropertyInfo setting in ServerConfigCheck.Settings.Values.Where(s => s.CanWrite && s.Name != nameof(ServerConfig.AdminApiKey) && !(Hosted is not null && s.Name == nameof(ServerConfig.RequiredMods))))
            {
                if (Same(setting.GetValue(_config), setting.GetValue(read))) continue;
                setting.SetValue(_config, setting.GetValue(read));
                changed.Add(setting.Name);
            }
        });
        FollowSettings(changed);
    }
}
