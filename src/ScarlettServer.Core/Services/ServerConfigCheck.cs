using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>
/// What is wrong in server-config.json. The server starts anyway, with the nearest value that it can use, so without this a setting
/// with a letter wrong looks like one that does nothing.
/// </summary>
public static class ServerConfigCheck
{
    /// <summary>They were settings once. Who has them from then did nothing wrong, and the next save leaves them out.</summary>
    private static readonly HashSet<string> Retired = new(StringComparer.OrdinalIgnoreCase)
    {
        "AmbientMaxPedsPerArea", "AmbientMaxVehiclesPerArea", "AntiCheatEnabled", "AntiCheatStrikeKickThreshold", "EnableStaffGovernance", "EntitySpawnPedRequestsPerSecondPerPeer",
        "EntitySpawnRequestsPerSecondPerPeer", "EntitySpawnVehicleRequestsPerSecondPerPeer", "MaxEntityCoordinateMeters", "MaxOrphanPlayerVehiclesPerPeer",
        "OwnerHysteresisSeconds", "PlayerVehicleOrphanTimeoutSeconds", "RequireApprovalForPermBans", "ScopeEnterMeters", "ScopeExitMeters",
    };

    public static IReadOnlyDictionary<string, PropertyInfo> Settings { get; } = typeof(ServerConfig).GetProperties()
        .Where(p => p.GetCustomAttribute<JsonExtensionDataAttribute>() is null).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

    public static readonly IReadOnlyDictionary<string, (double Least, double Most)> Ranges = new Dictionary<string, (double, double)>
    {
        [nameof(ServerConfig.InfoPort)] = (1, 65535),
        [nameof(ServerConfig.RelayPort)] = (1, 65535),
        [nameof(ServerConfig.RconPort)] = (1024, 65535),
        [nameof(ServerConfig.DownloadTotalMbps)] = (0, 10000),
        [nameof(ServerConfig.DownloadClientMbps)] = (0, 10000),
        [nameof(ServerConfig.DownloadPlayingPercent)] = (5, 100),
        [nameof(ServerConfig.LanDiscoveryPort)] = (1, 65535),
        [nameof(ServerConfig.MaxPlayers)] = (1, int.MaxValue),
        [nameof(ServerConfig.RateLimitPerMinute)] = (0, int.MaxValue),
        [nameof(ServerConfig.ScheduledRestartMinutes)] = (0, int.MaxValue),
        [nameof(ServerConfig.BackupRetentionCount)] = (1, int.MaxValue),
        [nameof(ServerConfig.AutoBackupIntervalMinutes)] = (5, 1440),
        [nameof(ServerConfig.AutoAnnounceIntervalMinutes)] = (1, 240),
        [nameof(ServerConfig.GameHour)] = (0, 23),
        [nameof(ServerConfig.GameMinute)] = (0, 59),
        [nameof(ServerConfig.TimeScale)] = (0, 60),
        [nameof(ServerConfig.TrafficDensity)] = (0, 1.5),
        [nameof(ServerConfig.PedDensity)] = (0, 1.5),
        [nameof(ServerConfig.TrafficLimit)] = (16, 110),
        [nameof(ServerConfig.KeepCarsMinutes)] = (0, EntityRegistryOptions.MostKeepMinutes),
        [nameof(ServerConfig.ScopeRadiusMeters)] = (50, 5000),
        [nameof(ServerConfig.VoiceProximityMeters)] = (10, 120),
        [nameof(ServerConfig.SyncHzFoot)] = (SyncRates.Least, SyncRates.Most),
        [nameof(ServerConfig.SyncHzCars)] = (SyncRates.Least, SyncRates.Most),
        [nameof(ServerConfig.SyncHzTraffic)] = (SyncRates.Least, SyncRates.MostTraffic),
    };

    /// <summary>In these, zero has a meaning of its own: everybody, or the usual ones.</summary>
    internal static readonly string[] MayBeZero = [nameof(ServerConfig.ScopeRadiusMeters), nameof(ServerConfig.SyncHzFoot), nameof(ServerConfig.SyncHzCars), nameof(ServerConfig.SyncHzTraffic)];

    public static readonly IReadOnlyDictionary<string, string[]> Words = new Dictionary<string, string[]>
    {
        [nameof(ServerConfig.Visibility)] = ["public", "private"],
        [nameof(ServerConfig.TransportMode)] = ["native-udp", "external-relay"],
        [nameof(ServerConfig.Weather)] = WorldSyncService.WeatherSettings,
        [nameof(ServerConfig.GameMode)] = WorldSyncService.ValidGameModes,
        [nameof(ServerConfig.EntityAuthority)] = Enum.GetValues<EntityAuthorityMode>().Select(EntityAuthorityOption.Format).ToArray(),
        [nameof(ServerConfig.Cipher)] = [CipherOption.ChaCha, CipherOption.Aes],
        [nameof(ServerConfig.Nui)] = [NuiOption.On, NuiOption.Window, NuiOption.Off],
        [nameof(ServerConfig.Natives)] = [GameFunctionOption.All, GameFunctionOption.Checked],
        [nameof(ServerConfig.AntiCheat)] = [AntiCheatOption.Record, AntiCheatOption.Off],
        [nameof(ServerConfig.Pvp)] = Enum.GetValues<PvpRule>().Select(PvpService.NameOf).ToArray(),
    };

    public static void ForgetRetired(ServerConfig config)
    {
        foreach (string key in config.Unknown?.Keys.Where(Retired.Contains).ToList() ?? []) config.Unknown!.Remove(key);
        if (config.Unknown?.Count == 0) config.Unknown = null;
    }

    public static IEnumerable<string> UnknownKeys(ServerConfig config) => config.Unknown?.Keys.Select(NotASetting) ?? [];

    private static string NotASetting(string key) =>
        $"'{key}' is not a setting, and does nothing.{(ConsoleCatalog.Matching(key, Settings.Keys.Select(k => new ConsoleOption(k))).FirstOrDefault()?.Value is { } like ? $" Did you mean '{like}'?" : "")}";

    /// <summary>It only reads: a file that is damaged stays as it is, and nothing is written. Without problems, the server starts with exactly what it says.</summary>
    public static (List<string> Problems, List<string> Notes) OfFile(string path)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        try
        {
            using JsonDocument file = JsonDocument.Parse(File.ReadAllText(path));
            if (file.RootElement.ValueKind == JsonValueKind.Object) Look(file.RootElement, problems, notes);
            else problems.Add("It must begin with { and have the settings inside.");
        }
        catch (JsonException ex) { problems.Add($"It is damaged in {DataFile.Where(ex)}, and the server would start as a new one. {ex.Message}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add(ex.Message); }
        return (problems, notes);
    }

    private static void Look(JsonElement root, List<string> problems, List<string> notes)
    {
        var config = new ServerConfig();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty line in root.EnumerateObject())
        {
            if (!seen.Add(line.Name)) problems.Add($"'{line.Name}' is there more than once, and only the last one counts.");
            if (Retired.Contains(line.Name)) { notes.Add($"'{line.Name}' is not used any more. It can be taken away."); continue; }
            if (!Settings.TryGetValue(line.Name, out PropertyInfo? setting)) { problems.Add(NotASetting(line.Name)); continue; }
            if (!setting.CanWrite) continue;
            object? value = null;
            try { value = line.Value.Deserialize(setting.PropertyType); }
            catch (JsonException) { /* said below, with the name */ }
            if (value is null) { problems.Add($"'{setting.Name}' must be {Kind(setting.PropertyType)}, and it is {(setting.PropertyType == typeof(string) ? line.Value.ValueKind.ToString().ToLowerInvariant() : Short(line.Value))}."); continue; }  // a text may be a password
            setting.SetValue(config, value);
            if (Wrong(setting.Name, value) is { } wrong) problems.Add(wrong);
        }
        foreach (string place in WebPlace.Words(config.WebAllow).Where(w => WebPlace.Read(w) is null)) problems.Add($"'WebAllow' has \"{place}\", that is not a name, an address or a range.");
        foreach (string one in config.AntiCheatPenalties.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => Security.AntiCheatPenalty.Read(p).Count == 0)) problems.Add($"'AntiCheatPenalties' has \"{one}\". Each one is a rule and what is done, such as teleport=kick or speed=ban:1d.");
        if (config.RconEnabled && config.RconPort == config.InfoPort) problems.Add($"'RconPort' and 'InfoPort' are both {config.InfoPort}.");
        if (config.EnableLanDiscovery && config.LanDiscoveryPort == config.RelayPort) problems.Add($"'LanDiscoveryPort' and 'RelayPort' are both {config.RelayPort}.");
        if (config.RconEnabled && config.RconPassword.Length == 0) problems.Add("'RconEnabled' is true, and 'RconPassword' is empty.");
    }

    private const int MostLetters = 20_000, MostLines = 200;

    /// <summary>One setting that somebody sends from outside. Null in the second is that it may be that.</summary>
    internal static (object? Value, string? Wrong) Read(PropertyInfo setting, JsonElement sent)
    {
        object? value = null;
        try { value = sent.Deserialize(setting.PropertyType); }
        catch (JsonException) { /* said below */ }
        if (value is null) return (null, $"'{setting.Name}' must be {Kind(setting.PropertyType)}.");
        if (value is double number && !double.IsFinite(number)) return (null, $"'{setting.Name}' must be a number.");
        if (value is string text)
        {
            if (text.Length > MostLetters) return (null, $"'{setting.Name}' is too long.");
            value = new string([.. text.Replace("\r\n", "\n").Where(l => l is '\n' or '\t' || !char.IsControl(l))]).Trim();
            if (Words.TryGetValue(setting.Name, out string[]? words) && words.FirstOrDefault(w => w.Equals((string)value, StringComparison.OrdinalIgnoreCase)) is { } exact) value = exact;
        }
        if (value is List<string> lines)
        {
            if (lines.Count > MostLines || lines.Any(l => l is null || l.Length > 1000)) return (null, $"'{setting.Name}' is too long.");
            value = lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        }
        string? wrong = Wrong(setting.Name, value);
        if (setting.Name == nameof(ServerConfig.WebAllow) && WebPlace.Words((string)value).FirstOrDefault(w => WebPlace.Read(w) is null) is { } place) wrong = $"'WebAllow' has \"{place}\", that is not a name, an address or a range.";
        if (setting.Name == nameof(ServerConfig.AntiCheatPenalties) && ((string)value).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault(p => Security.AntiCheatPenalty.Read(p).Count == 0) is { } one) wrong = $"'AntiCheatPenalties' has \"{one}\". Each one is a rule and what is done, such as teleport=kick or speed=ban:1d.";
        return (value, wrong);
    }

    private static string? Wrong(string name, object value)
    {
        if (name == nameof(ServerConfig.Weather) && WorldSyncService.WeatherSettingOf((string)value) is not null) return null;  // also by the names of GTA V
        if (Words.TryGetValue(name, out string[]? words))
            return words.Contains(((string)value).Trim(), StringComparer.OrdinalIgnoreCase) ? null : $"'{name}' is \"{value}\", and it can be: {string.Join(", ", words)}.";
        if (!Ranges.TryGetValue(name, out (double Least, double Most) range)) return null;
        double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if ((number >= range.Least && number <= range.Most) || (number == 0 && MayBeZero.Contains(name))) return null;
        string limits = range.Most == int.MaxValue ? $"{range.Least} or more" : string.Create(CultureInfo.InvariantCulture, $"from {range.Least} to {range.Most}");
        return string.Create(CultureInfo.InvariantCulture, $"'{name}' is {number}, and it must be {limits}{(MayBeZero.Contains(name) ? ", or 0" : "")}.");
    }

    private static string Kind(Type type) =>
        type == typeof(bool) ? "true or false" : type == typeof(string) ? "a text between quotes" : type == typeof(int) ? "a whole number" : type == typeof(double) ? "a number" : "a list";

    private static string Short(JsonElement value) => value.GetRawText() is { Length: > 40 } text ? text[..40] + "..." : value.GetRawText();
}
