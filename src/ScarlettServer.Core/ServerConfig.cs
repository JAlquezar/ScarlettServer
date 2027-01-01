using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScarlettServer.Services;

namespace ScarlettServer;

public sealed class ServerConfig
{
    public string ServerId { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string ServerName { get; set; } = "My Scarlett Server";
    public string Description { get; set; } = "Dedicated server hosted with Scarlett Server.";
    public string Motd { get; set; } = "Welcome! Enjoy the server.";
    public string Region { get; set; } = "EU";
    public string Tags { get; set; } = "scarlett,freeroam,coop";
    public string Visibility { get; set; } = "private";
    public int MaxPlayers { get; set; } = 32;
    public string PublicHost { get; set; } = "";
    public int InfoPort { get; set; } = 27020;
    public int RelayPort { get; set; } = 27019;
    /// <summary>Asks the router to let players in (UPnP), and takes it back when the server closes. See /ports.</summary>
    public bool OpenPorts { get; set; } = true;
    /// <summary>Joining and downloading by the port of the game too, encrypted, so that no other one has to be open. See /oneport.</summary>
    public bool OnePort { get; set; } = true;
    /// <summary>Entering with a code, without the address and without opening ports. The hub introduces both sides. See /invite.</summary>
    public bool InviteCode { get; set; } = true;
    /// <summary>Who tells the server its own address in the Internet, for the code. The second one is to compare.</summary>
    public string StunServers { get; set; } = "stun.cloudflare.com:3478, stun.l.google.com:19302";
    /// <summary>Megabits each second for the downloads of everybody together, and of each player. 0 is no limit. See /downloads.</summary>
    public int DownloadTotalMbps { get; set; } = 200;
    public int DownloadClientMbps { get; set; } = 80;
    /// <summary>How much of both is left while somebody plays: the line is the same one.</summary>
    public int DownloadPlayingPercent { get; set; } = 25;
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
    /// <summary>It restarts each so many minutes. Zero to never do it. See /restart.</summary>
    public int ScheduledRestartMinutes { get; set; }
    public string Weather { get; set; } = LiveWeather.Cycle;
    public int GameHour { get; set; } = 12;
    public int GameMinute { get; set; }
    public int TimeScale { get; set; } = 12;
    public string GameMode { get; set; } = "freeroam";
    public bool FriendlyFire { get; set; } = true;
    public double ScopeRadiusMeters { get; set; } = 350.0;
    public double TrafficDensity { get; set; } = 1.0;
    public double PedDensity { get; set; } = 1.0;
    public bool RandomCopsEnabled { get; set; } = true;
    public bool SharedAmbientSync { get; set; } = true;
    /// <summary>Which defaults this file already has. Zero in the ones from before everything was on. See <see cref="ServerDefaults"/>.</summary>
    public int DefaultsVersion { get; set; }
    /// <summary>The owner has chosen between free and roleplay, or had the server before that question existed.</summary>
    public bool ModeChosen { get; set; }
    /// <summary>Entity registry: off, vehicles, traffic or all. See /entities.</summary>
    public string EntityAuthority { get; set; } = EntityAuthorityOption.All;
    /// <summary>The menus of the game open without stopping the world, and nothing slows it down. See /livemenus.</summary>
    public bool LiveMenus { get; set; } = true;
    /// <summary>What closes the packets for the players that have both: chacha or aes. See /cipher.</summary>
    public string Cipher { get; set; } = "chacha";
    /// <summary>Movements leave together a few times each second, near first, instead of one datagram each. See /netbatch.</summary>
    public bool NetBatching { get; set; } = true;
    /// <summary>Short movements, silence of whoever stands still and as much as each line takes. Only with the turns. See /netsave.</summary>
    public bool NetSaving { get; set; } = true;
    /// <summary>Writes what appears, changes hands and goes away in logs/world-*.jsonl, to compare it with what each game wrote. See /worldlog.</summary>
    public bool WorldLog { get; set; } = true;
    /// <summary>Times per second that each game tells how its player, the cars and the traffic go. See /synchz.</summary>
    public int SyncHzFoot { get; set; } = ScarlettServer.Services.Net.SyncRates.Normal.Foot;
    public int SyncHzCars { get; set; } = ScarlettServer.Services.Net.SyncRates.Normal.Cars;
    public int SyncHzTraffic { get; set; } = ScarlettServer.Services.Net.SyncRates.Normal.Traffic;
    /// <summary>Cars of the traffic that one game gives to the others, at most. See /trafficlimit.</summary>
    public int TrafficLimit { get; set; } = ScarlettServer.Services.Net.EntityRegistryOptions.NormalTraffic;
    /// <summary>Minutes that a car stays where its player left it, also with the server closed. Zero: a moment. See /keepcars.</summary>
    public int KeepCarsMinutes { get; set; } = ScarlettServer.Services.Net.EntityRegistryOptions.NormalKeepMinutes;
    /// <summary>Holding the key to get in beside the car of another player takes it from them. See /carsteal.</summary>
    public bool CarTheft { get; set; } = true;
    /// <summary>Resources run in the new engine, also in the game of each player. See /clientscripts.</summary>
    public bool ClientScripts { get; set; } = true;
    /// <summary>The pages of the resources (NUI): on, window (never inside the frame of the game) or off. See /nui.</summary>
    public string Nui { get; set; } = NuiOption.On;
    /// <summary>In which units the resources speak when they do not say it, and the ones chosen by hand: "*=fivem,police=gta6". See /dialect.</summary>
    public string Dialects { get; set; } = "";
    /// <summary>The resources that come with the server: empty for all, "off" for none, or the ones that are off, "-chat,-pvp". See /base.</summary>
    public string BaseResources { get; set; } = "";
    /// <summary>The ones that the owner copied with /base to change them: they are still turned on and off with /base, and may give orders.</summary>
    public string CopiedResources { get; set; } = "";
    /// <summary>The resources that the owner stopped, separated by commas: they stay stopped the next time. See /resource.</summary>
    public string StoppedResources { get; set; } = "";
    /// <summary>Who may hurt whom: on, opt-in, teams or off. See /pvp.</summary>
    public string Pvp { get; set; } = "on";
    /// <summary>Functions of the game that the client scripts can call: all, or only the "checked" ones. See /natives.</summary>
    public string Natives { get; set; } = GameFunctionOption.All;
    /// <summary>Functions closed by their name, separated by commas. See /natives.</summary>
    public string NativesOff { get; set; } = "";
    /// <summary>Resources that ask other websites, and that answer at http://server/name/. See /web.</summary>
    public bool ResourceWeb { get; set; } = true;
    /// <summary>What the resources may ask inside this machine and its network: names, addresses or ranges, with a port or without it, separated by commas. "*" for everything. See /web.</summary>
    public string WebAllow { get; set; } = "";
    /// <summary>MySQL.* and exports.oxmysql. Off, the queries of the resources fail. See /db.</summary>
    public bool Database { get; set; } = true;
    /// <summary>The tables that the resources bring in their .sql files and are missing are made alone. See /db tables.</summary>
    public bool DatabaseTables { get; set; } = true;
    /// <summary>Scripts of the resources in JavaScript, here and in the players. See /js.</summary>
    public bool JavaScript { get; set; } = true;
    /// <summary>ESX and QBCore get the permissions that they need when they start. See /frameworks.</summary>
    public bool Frameworks { get; set; } = true;
    /// <summary>What players do, the fights of characters and police, explosions and the whole state of vehicles. See /fullsync.</summary>
    public bool FullSync { get; set; } = true;
    /// <summary>Parts of the full synchronization that are switched off, separated by commas. See /fullsync.</summary>
    public string FullSyncWithout { get; set; } = "";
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
    /// <summary>Accepts old clients over unencrypted UDP without key proof. Only for private testing.</summary>
    public bool AllowLegacyTextProtocol { get; set; }
    /// <summary>Lets in the launchers that sign the join in the way of before. See /oldlaunchers.</summary>
    public bool AllowOldLaunchers { get; set; } = true;
    /// <summary>Two people inside never have the same name: the second one gets a number behind. See /names.</summary>
    public bool UniqueNames { get; set; } = true;
    /// <summary>Words that no name may have. Whoever brings one is called Player. See /names.</summary>
    public List<string> BlockedNameWords { get; set; } = new();
    /// <summary>off, or record to write suspicious things to the log. See /anticheat.</summary>
    public string AntiCheat { get; set; } = AntiCheatOption.Record;
    /// <summary>What is done with whoever breaks a rule three times in ten minutes, such as "teleport=kick,speed=ban:1d". Empty: nothing. See /anticheat.</summary>
    public string AntiCheatPenalties { get; set; } = "";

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

    /// <summary>What the file says and is not a setting. It stays in the file, because it is most likely one with a letter wrong. See <see cref="ServerConfigCheck"/>.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Unknown { get; set; }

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
                cfg.AntiCheat = ScarlettServer.Services.AntiCheatOption.Normalize(cfg.AntiCheat);
                cfg.ScopeRadiusMeters = cfg.ScopeRadiusMeters <= 0 ? 0 : Math.Clamp(cfg.ScopeRadiusMeters, 50.0, 5000.0);
                cfg.EntityAuthority = ScarlettServer.Services.EntityAuthorityOption.Normalize(cfg.EntityAuthority);
                cfg.Cipher = ScarlettServer.Services.CipherOption.Normalize(cfg.Cipher);
                cfg.TrafficDensity = Math.Clamp(cfg.TrafficDensity, 0.0, 1.5);
                cfg.PedDensity = Math.Clamp(cfg.PedDensity, 0.0, 1.5);
                cfg.TrafficLimit = Math.Clamp(cfg.TrafficLimit, 16, 110);
                cfg.KeepCarsMinutes = Math.Clamp(cfg.KeepCarsMinutes, 0, ScarlettServer.Services.Net.EntityRegistryOptions.MostKeepMinutes);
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
                ServerConfigCheck.ForgetRetired(cfg);
                cfg.RequiredMods ??= new List<ServerModEntry>();
                cfg.AutoAnnounceMessages ??= new List<string>();
                cfg.BlockedNameWords ??= new List<string>();
                if (ServerDefaults.Upgrade(cfg, target))
                {
                    try { Save(cfg, target); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a file that cannot be written keeps no mark: the next start does the same */ }
                }
                return cfg;
            }
        }
        // Fresh defaults. The next save writes over it, so the damaged one is kept to recover the name, the id and the password.
        catch (JsonException ex) { DataFile.Damaged(target, DataFile.Where(ex), copy: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { DataFile.NotOpened(target, ex.Message); }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException) { /* defaults */ }

        string OfThisPc(string key) => I18n.TextIn(null, key);
        return new ServerConfig { ServerName = OfThisPc("str.new.server_name"), Description = OfThisPc("str.new.server_about"), Motd = OfThisPc("str.new.server_motd") };
    }

    public static void Save(ServerConfig config, string? path = null)
    {
        string target = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        config.DefaultsVersion = ServerDefaults.Version;  // whatever it says now, somebody could have changed it
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        lock (SaveGate)
        {
            DataFile.BeforeWriting(target);
            string json = JsonSerializer.Serialize(config, JsonOptions), tmp = target + ".tmp";
            File.WriteAllText(tmp, json);
            try { File.Move(tmp, target, overwrite: true); }
            catch (IOException)
            {
                // A single file mounted in a container cannot be replaced, only written.
                File.WriteAllText(target, json);
                File.Delete(tmp);
            }
        }
    }

    private static readonly object SaveGate = new();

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
