using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;

namespace ScarlettServer;

public sealed class ServerConfig
{
    public string ServerId { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string ServerName { get; set; } = "Mi Servidor Scarlett";
    public string Description { get; set; } = "Servidor dedicado alojado con Scarlett Server.";
    public string Motd { get; set; } = "¡Bienvenidos! Disfruta del servidor.";
    public string Region { get; set; } = "EU";
    public string Tags { get; set; } = "scarlett,freeroam,coop";
    public string Visibility { get; set; } = "private";
    public int MaxPlayers { get; set; } = 32;
    public string PublicHost { get; set; } = "";
    public int InfoPort { get; set; } = 27020;
    public int RelayPort { get; set; } = 27019;
    public string RoomCode { get; set; } = ServerConfigStore.GenerateRoomCode();
    public string TransportMode { get; set; } = "native-udp";
    public string RelayExePath { get; set; } = "";
    public string PasswordSalt { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool EnableMasterDirectory { get; set; } = true;
    public string MasterServerUrl { get; set; } = "";
    public string Language { get; set; } = "auto";
    public bool EnforceRequiredMods { get; set; }
    public List<ServerModEntry> RequiredMods { get; set; } = new();
    public bool EnableWhitelist { get; set; }
    public bool EnableQueue { get; set; } = true;
    public int RateLimitPerMinute { get; set; } = 15;
    public string AdminApiKey { get; set; } = "";
    public bool AutoBackupEnabled { get; set; } = true;
    public int AutoBackupIntervalMinutes { get; set; } = 60;
    public int BackupRetentionCount { get; set; } = 14;
    public string BannerUrl { get; set; } = "";
    public string RulesText { get; set; } = "";
    public string DiscordUrl { get; set; } = "";
    public string WebsiteUrl { get; set; } = "";
    public string DiscordWebhookUrl { get; set; } = "";
    public bool WebhookOnJoin { get; set; } = true;
    public bool WebhookOnModeration { get; set; } = true;
    public bool AutoAnnounceEnabled { get; set; }
    public int AutoAnnounceIntervalMinutes { get; set; } = 15;
    public List<string> AutoAnnounceMessages { get; set; } = new();
    public int ScheduledRestartMinutes { get; set; }
    public string Weather { get; set; } = "clear";
    public int GameHour { get; set; } = 12;
    public int GameMinute { get; set; }
    public int TimeScale { get; set; } = 1;
    public string GameMode { get; set; } = "freeroam";
    public bool FriendlyFire { get; set; } = true;
    public double ScopeRadiusMeters { get; set; } = 350.0;
    public int AmbientMaxVehiclesPerArea { get; set; } = 24;
    public int AmbientMaxPedsPerArea { get; set; } = 32;
    public double ScopeEnterMeters { get; set; } = 400.0;
    public double ScopeExitMeters { get; set; } = 450.0;
    public double OwnerHysteresisSeconds { get; set; } = 2.0;
    public int PlayerVehicleOrphanTimeoutSeconds { get; set; } = 90;
    public int MaxOrphanPlayerVehiclesPerPeer { get; set; } = 4;
    public int EntitySpawnRequestsPerSecondPerPeer { get; set; } = 12;
    public int EntitySpawnVehicleRequestsPerSecondPerPeer { get; set; } = 3;
    public int EntitySpawnPedRequestsPerSecondPerPeer { get; set; } = 3;
    public double MaxEntityCoordinateMeters { get; set; } = 20000.0;
    public double TrafficDensity { get; set; } = 1.0;
    public double PedDensity { get; set; } = 1.0;
    public bool RandomCopsEnabled { get; set; } = true;
    public bool SharedAmbientSync { get; set; } = true;
    public bool VoiceEnabled { get; set; } = true;
    public double VoiceProximityMeters { get; set; } = 35.0;
    public bool RequireInitialCharacterCreator { get; set; } = true;
    public double CreatorSpawnX { get; set; } = -822.0;
    public double CreatorSpawnY { get; set; } = -676.0;
    public double CreatorSpawnZ { get; set; } = 82.26;
    public double CreatorSpawnHeading { get; set; } = 3.14159;
    public double WorldSpawnX { get; set; } = 1124.5;
    public double WorldSpawnY { get; set; } = -1480.2;
    public double WorldSpawnZ { get; set; } = 4.2;
    public double WorldSpawnHeading { get; set; }

    // Tanda 26-27 (v2.1.0): Essentials UI, Rules Gate, RCON, Staff Governance & Anti-Cheat v2
    public bool UiEssentialsMode { get; set; }
    public bool RequireRulesAcceptance { get; set; }
    public bool RconEnabled { get; set; }
    public string RconBindAddress { get; set; } = "127.0.0.1";
    public int RconPort { get; set; } = 27021;
    public string RconPassword { get; set; } = "";
    public bool EnableStaffGovernance { get; set; }
    public bool RequireApprovalForPermBans { get; set; }
    // Temporarily off while the 2P sync pass is stabilised. Set true to re-enable.
    public bool AntiCheatEnabled { get; set; } = false;
    public int AntiCheatStrikeKickThreshold { get; set; } = 5;

    // Tanda 40 (v2.4.0): Hub v0.4.0 Integration & LAN Discovery
    public bool UseGlobalBanlist { get; set; }
    public bool RequireHubVerifiedIdentity { get; set; }
    public bool EnableLanDiscovery { get; set; } = true;
    public int LanDiscoveryPort { get; set; } = 27029;
    public string HubPublicKeyHex { get; set; } = "";

    // Auto-updates & Interactive Onboarding Tour
    public bool AutoCheckUpdates { get; set; } = true;
    public bool OnboardingTourCompleted { get; set; }
    public int OnboardingTourVersion { get; set; }

    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);
}

public static class PasswordHasher
{
    public static (string Salt, string Hash) CreateHash(string password)
    {
        byte[] saltBytes = RandomNumberGenerator.GetBytes(16);
        string salt = Convert.ToHexString(saltBytes);
        string hash = Compute(salt, password);
        return (salt, hash);
    }

    public static bool Verify(string salt, string expectedHash, string candidate)
    {
        if (string.IsNullOrEmpty(expectedHash))
            return true;

        string actual = Compute(salt, candidate ?? string.Empty);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actual),
            Encoding.UTF8.GetBytes(expectedHash));
    }

    private static string Compute(string salt, string password)
    {
        byte[] data = Encoding.UTF8.GetBytes($"{salt}:{password}");
        return Convert.ToHexString(SHA256.HashData(data));
    }
}

public static class ServerConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string DefaultPath =>
        Path.Combine(AppContext.BaseDirectory, "server-config.json");

    public static string BaseDirectoryOf(string? configPath = null)
    {
        string target = string.IsNullOrWhiteSpace(configPath) ? DefaultPath : configPath;
        return Path.GetDirectoryName(Path.GetFullPath(target)) ?? AppContext.BaseDirectory;
    }

    public static string DataDirectory(string? configPath = null) =>
        Path.Combine(BaseDirectoryOf(configPath), "data");

    public static string ServerModsDirectory(string? configPath = null) =>
        Path.Combine(BaseDirectoryOf(configPath), "server-mods");

    public static string ResourcesDirectory(string? configPath = null) =>
        Path.Combine(BaseDirectoryOf(configPath), "resources");

    public static ServerConfig Load(string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        try
        {
            if (File.Exists(target))
            {
                var cfg = JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(target), JsonOptions) ?? new ServerConfig();
                if (string.IsNullOrWhiteSpace(cfg.ServerId))
                    cfg.ServerId = Guid.NewGuid().ToString("N")[..12];
                if (string.IsNullOrWhiteSpace(cfg.RoomCode))
                    cfg.RoomCode = GenerateRoomCode();
                if (string.IsNullOrWhiteSpace(cfg.TransportMode))
                    cfg.TransportMode = "native-udp";
                if (string.IsNullOrWhiteSpace(cfg.Language))
                    cfg.Language = "auto";
                if (string.IsNullOrWhiteSpace(cfg.GameMode))
                    cfg.GameMode = "freeroam";
                if (string.IsNullOrWhiteSpace(cfg.RconBindAddress))
                    cfg.RconBindAddress = "127.0.0.1";
                cfg.RconPort = cfg.RconPort <= 0 ? 27021 : Math.Clamp(cfg.RconPort, 1024, 65535);
                // Forced off for the current 2P sync pass; remove this line to let the
                // config's AntiCheatEnabled value take effect again.
                cfg.AntiCheatEnabled = false;
                cfg.AntiCheatStrikeKickThreshold = Math.Clamp(cfg.AntiCheatStrikeKickThreshold <= 0 ? 5 : cfg.AntiCheatStrikeKickThreshold, 1, 50);
                cfg.ScopeRadiusMeters = cfg.ScopeRadiusMeters <= 0 ? 0 : Math.Clamp(cfg.ScopeRadiusMeters, 50.0, 5000.0);
                cfg.AmbientMaxVehiclesPerArea = Math.Clamp(cfg.AmbientMaxVehiclesPerArea <= 0 ? 24 : cfg.AmbientMaxVehiclesPerArea, 1, 512);
                cfg.AmbientMaxPedsPerArea = Math.Clamp(cfg.AmbientMaxPedsPerArea <= 0 ? 32 : cfg.AmbientMaxPedsPerArea, 1, 512);
                cfg.ScopeEnterMeters = double.IsFinite(cfg.ScopeEnterMeters) && cfg.ScopeEnterMeters > 0
                    ? Math.Clamp(cfg.ScopeEnterMeters, 50.0, 5000.0) : 400.0;
                cfg.ScopeExitMeters = double.IsFinite(cfg.ScopeExitMeters) && cfg.ScopeExitMeters >= cfg.ScopeEnterMeters
                    ? Math.Clamp(cfg.ScopeExitMeters, cfg.ScopeEnterMeters, 5000.0)
                    : Math.Min(5000.0, cfg.ScopeEnterMeters + 50.0);
                cfg.OwnerHysteresisSeconds = double.IsFinite(cfg.OwnerHysteresisSeconds)
                    ? Math.Clamp(cfg.OwnerHysteresisSeconds, 0.0, 60.0) : 2.0;
                cfg.PlayerVehicleOrphanTimeoutSeconds = Math.Clamp(
                    cfg.PlayerVehicleOrphanTimeoutSeconds <= 0 ? 90 : cfg.PlayerVehicleOrphanTimeoutSeconds, 1, 86400);
                cfg.MaxOrphanPlayerVehiclesPerPeer = Math.Clamp(
                    cfg.MaxOrphanPlayerVehiclesPerPeer <= 0 ? 4 : cfg.MaxOrphanPlayerVehiclesPerPeer, 1, 256);
                cfg.EntitySpawnRequestsPerSecondPerPeer = Math.Clamp(
                    cfg.EntitySpawnRequestsPerSecondPerPeer <= 0 ? 12 : cfg.EntitySpawnRequestsPerSecondPerPeer, 1, 512);
                cfg.EntitySpawnVehicleRequestsPerSecondPerPeer = Math.Clamp(
                    cfg.EntitySpawnVehicleRequestsPerSecondPerPeer <= 0 ? 3 : cfg.EntitySpawnVehicleRequestsPerSecondPerPeer, 1, 512);
                cfg.EntitySpawnPedRequestsPerSecondPerPeer = Math.Clamp(
                    cfg.EntitySpawnPedRequestsPerSecondPerPeer <= 0 ? 3 : cfg.EntitySpawnPedRequestsPerSecondPerPeer, 1, 512);
                cfg.MaxEntityCoordinateMeters = double.IsFinite(cfg.MaxEntityCoordinateMeters) && cfg.MaxEntityCoordinateMeters > 0
                    ? Math.Clamp(cfg.MaxEntityCoordinateMeters, 500.0, 100000.0) : 20000.0;
                cfg.TrafficDensity = Math.Clamp(cfg.TrafficDensity, 0.0, 1.5);
                cfg.PedDensity = Math.Clamp(cfg.PedDensity, 0.0, 1.5);
                cfg.VoiceProximityMeters = Math.Clamp(double.IsFinite(cfg.VoiceProximityMeters) ? cfg.VoiceProximityMeters : 35.0, 10.0, 120.0);
                if (Math.Abs(cfg.CreatorSpawnX - 1752.0) < 0.5 &&
                    Math.Abs(cfg.CreatorSpawnY - (-199.9)) < 0.5 &&
                    Math.Abs(cfg.CreatorSpawnZ - 52.0) < 0.5)
                {
                    cfg.CreatorSpawnX = -822.0;
                    cfg.CreatorSpawnY = -676.0;
                    cfg.CreatorSpawnZ = 82.26;
                    cfg.CreatorSpawnHeading = 3.14159;
                }
                cfg.RequiredMods ??= new List<ServerModEntry>();
                cfg.AutoAnnounceMessages ??= new List<string>();
                return cfg;
            }
        }
        catch
        {
            // Fall back to fresh defaults if config file is corrupt.
        }

        return new ServerConfig();
    }

    public static void Save(ServerConfig config, string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(target, JsonSerializer.Serialize(config, JsonOptions));
    }

    public static string GenerateRoomCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Span<char> buf = stackalloc char[7];
        for (int i = 0; i < 7; i++)
        {
            if (i == 3) { buf[i] = '-'; continue; }
            buf[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        }
        return new string(buf);
    }

    public static string GenerateApiKey() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    public static string? AutoDetectRelayExe()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScarlettLauncher", "Larp", "mods", "relay", "menyoo-relay.exe"),
            @"D:\GTA 6\GTA6.Xbox.v1.0.2.1-CYBERLEEK\_port\larpcity\Larp\mods\relay\menyoo-relay.exe",
        ];

        return candidates.FirstOrDefault(File.Exists);
    }
}
