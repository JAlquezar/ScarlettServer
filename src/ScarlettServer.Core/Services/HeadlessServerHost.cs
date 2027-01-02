using System.IO;
using ScarlettServer.Services.Restart;

namespace ScarlettServer.Services;

public sealed class HeadlessLaunchOptions
{
    public string? ConfigPath { get; init; }
    public string? ProfileName { get; init; }
    public string? Preset { get; init; }
    public string? Mode { get; init; }
    public bool WithBot { get; init; }
    public int? HttpPort { get; init; }
    public int? UdpPort { get; init; }
    public string? AdminKey { get; init; }
    public int? RconPort { get; init; }
    public string? RconPassword { get; init; }
    public string? PublicHost { get; init; }
    public string? ServerName { get; init; }
    public string? Visibility { get; init; }
    public bool StressTestOnly { get; init; }
    public int StressClients { get; init; } = 60;
    public bool ShowVersionOnly { get; init; }
    public bool ShowHelpOnly { get; init; }
    public bool ValidateResourcesOnly { get; init; }
    public string? ValidateResourcesDir { get; init; }
    /// <summary>Says what is wrong in server-config.json, without starting or writing anything.</summary>
    public bool CheckConfigOnly { get; init; }
    public int WaitPid { get; init; }
    public bool CheckUpdateOnly { get; init; }
    public bool AutoUpdate { get; init; }
    public bool ForceTour { get; init; }

    /// <summary>It talks with an assistant by its input and its output, and the console is a list of tools.</summary>
    public bool Mcp { get; init; }

    /// <summary>It lives in the computer of somebody else. See <see cref="Hosting.HostedMode"/>.</summary>
    public Hosting.HostedMode? Hosted { get; init; }

    /// <summary>Only for its administration, without a game.</summary>
    public bool Maintenance { get; init; }

    /// <summary>The panel opens with the server already started, as it was before updating.</summary>
    public bool StartServer { get; init; }
}

/// <summary>
/// Cross-platform headless runtime orchestrating CLI flags, environment overrides,
/// HTTP API, SNET2 UDP relay, optional RCON TCP listener, and test bot simulation.
/// </summary>
public sealed class HeadlessServerHost : IDisposable
{
    public ServerConfig Config { get; }
    public string? ConfigPath { get; }
    public ServerApiHost ApiHost { get; }
    public ScarlettUdpRelay UdpRelay { get; }
    public RelayProcess ExternalRelay { get; }

    private readonly bool _tellMode, _maintenance;
    private bool _withBot;

    /// <summary>systemd, Docker or the script of the panel open the program again when it ends. They say so, because ending without them would leave no server.</summary>
    public static bool SomebodyOpensItAgain => Environment.GetEnvironmentVariable("SCARLETT_SUPERVISED") is "1" or "true";

    /// <summary>The program has to end, with this code.</summary>
    public event Action<int>? MustEnd;

    public HeadlessServerHost(HeadlessLaunchOptions opts)
    {
        string? resolvedConfig = ResolveConfigPath(opts);
        string targetFile = string.IsNullOrWhiteSpace(resolvedConfig) ? ServerConfigStore.DefaultPath : resolvedConfig;
        bool isNew = !File.Exists(targetFile);
        ConfigPath = resolvedConfig;
        Config = ServerConfigStore.Load(resolvedConfig);

        ApplyOverrides(Config, opts);
        _tellMode = !Config.ModeChosen && opts.Mode is null && opts.Preset is null;
        Config.ModeChosen = true;  // nobody is here to answer: it is free, and the console says how to change it
        ApiHost = new ServerApiHost(resolvedConfig) { Hosted = opts.Hosted };
        opts.Hosted?.Apply(Config);
        _maintenance = opts.Maintenance;
        UdpRelay = new ScarlettUdpRelay();
        ExternalRelay = new RelayProcess();
        ApiHost.AttachUdpRelay(UdpRelay);

        // In a container the preset comes each time that it starts: free or roleplay is only decided by it in a new server that does not say it.
        string? mode = isNew && opts.Mode is null ? null : Config.GameMode;
        if (!string.IsNullOrWhiteSpace(opts.Preset) && WorldPresetService.TryApply(opts.Preset, Config, ApiHost.WorldSync, null, out _) && mode is not null)
        {
            Config.GameMode = mode;
            ApiHost.WorldSync.SetRules(mode, Config.FriendlyFire, Config.ScopeRadiusMeters);
        }

        if (isNew || opts.Hosted is not null || !string.IsNullOrWhiteSpace(opts.Preset))
            ServerConfigStore.Save(Config, resolvedConfig);
    }

    public static string? ResolveConfigPath(HeadlessLaunchOptions opts) =>
        string.IsNullOrWhiteSpace(opts.ConfigPath) && !string.IsNullOrWhiteSpace(opts.ProfileName) ? DeploymentTools.ResolveProfileConfigPath(opts.ProfileName) : opts.ConfigPath;

    public static HeadlessLaunchOptions ParseArgs(string[] args)
    {
        string? configPath = Environment.GetEnvironmentVariable("SCARLETT_CONFIG");
        string? profile = Environment.GetEnvironmentVariable("SCARLETT_PROFILE");
        string? preset = Environment.GetEnvironmentVariable("SCARLETT_PRESET");
        string? mode = Environment.GetEnvironmentVariable("SCARLETT_MODE");
        int? httpPort = ParseIntEnv("SCARLETT_HTTP_PORT");
        int? udpPort = ParseIntEnv("SCARLETT_UDP_PORT");
        string? adminKey = Environment.GetEnvironmentVariable("SCARLETT_ADMIN_KEY");
        int? rconPort = ParseIntEnv("SCARLETT_RCON_PORT");
        string? rconPassword = Environment.GetEnvironmentVariable("SCARLETT_RCON_PASSWORD");
        string? publicHost = Environment.GetEnvironmentVariable("SCARLETT_PUBLIC_HOST");
        string? serverName = Environment.GetEnvironmentVariable("SCARLETT_SERVER_NAME");
        string? visibility = Environment.GetEnvironmentVariable("SCARLETT_VISIBILITY");
        bool withBot = false, stress = false, showVer = false, showHelp = false, validateRes = false;
        bool checkConfig = false, checkUpdate = false, autoUpdate = false, forceTour = false, startServer = false, mcp = false;
        string? validateDir = null;
        int stressClients = 60, waitPid = 0;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a.Equals("--version", StringComparison.OrdinalIgnoreCase) || a.Equals("-v", StringComparison.OrdinalIgnoreCase)) showVer = true;
            else if (a.Equals("--help", StringComparison.OrdinalIgnoreCase) || a.Equals("-h", StringComparison.OrdinalIgnoreCase)) showHelp = true;
            else if (a.Equals("--with-bot", StringComparison.OrdinalIgnoreCase)) withBot = true;
            else if (a.Equals("--check-update", StringComparison.OrdinalIgnoreCase)) checkUpdate = true;
            else if (a.Equals("--check-config", StringComparison.OrdinalIgnoreCase))
            {
                checkConfig = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-')) configPath = args[++i];
            }
            else if (a.Equals("--auto-update", StringComparison.OrdinalIgnoreCase)) autoUpdate = true;
            else if (a.Equals("--tour", StringComparison.OrdinalIgnoreCase)) forceTour = true;
            else if (a.Equals("--start-server", StringComparison.OrdinalIgnoreCase)) startServer = true;
            else if (a.Equals("--mcp", StringComparison.OrdinalIgnoreCase)) mcp = true;
            else if (a.Equals("--config", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) configPath = args[++i];
            else if (a.Equals("--profile", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) profile = args[++i];
            else if (a.Equals("--preset", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) preset = args[++i];
            else if (a.Equals("--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) mode = args[++i];
            else if (a.Equals("--http-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out int hp)) httpPort = hp;
            else if (a.Equals("--udp-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out int up)) udpPort = up;
            else if (a.Equals("--admin-key", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) adminKey = args[++i];
            else if (a.Equals("--rcon-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out int rp)) rconPort = rp;
            else if (a.Equals("--rcon-password", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) rconPassword = args[++i];
            else if (a.Equals("--public-host", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) publicHost = args[++i];
            else if (a.Equals("--server-name", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) serverName = args[++i];
            else if (a.Equals("--validate-resources", StringComparison.OrdinalIgnoreCase) || a.Equals("--conflicts", StringComparison.OrdinalIgnoreCase))
            {
                validateRes = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-')) validateDir = args[++i];
            }
            else if (a.Equals("--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) int.TryParse(args[++i], out waitPid);
            else if (a.Equals("--stress-test", StringComparison.OrdinalIgnoreCase))
            {
                stress = true;
                if (i + 1 < args.Length && int.TryParse(args[i + 1], out int parsed))
                    stressClients = Math.Clamp(parsed, 2, 128);
            }
        }

        return new HeadlessLaunchOptions
        {
            ConfigPath = string.IsNullOrWhiteSpace(configPath) ? null : configPath,
            ProfileName = string.IsNullOrWhiteSpace(profile) ? null : profile,
            Preset = string.IsNullOrWhiteSpace(preset) ? null : preset,
            Mode = mode?.Trim().ToLowerInvariant() is { } wanted && WorldSyncService.ValidGameModes.Contains(wanted) ? wanted : null,
            WithBot = withBot,
            HttpPort = httpPort,
            UdpPort = udpPort,
            AdminKey = string.IsNullOrWhiteSpace(adminKey) ? null : adminKey,
            RconPort = rconPort,
            RconPassword = string.IsNullOrWhiteSpace(rconPassword) ? null : rconPassword,
            PublicHost = string.IsNullOrWhiteSpace(publicHost) ? null : publicHost,
            ServerName = string.IsNullOrWhiteSpace(serverName) ? null : serverName,
            Visibility = string.IsNullOrWhiteSpace(visibility) ? null : visibility,
            CheckConfigOnly = checkConfig,
            StressTestOnly = stress,
            StressClients = stressClients,
            ShowVersionOnly = showVer,
            ShowHelpOnly = showHelp,
            ValidateResourcesOnly = validateRes,
            ValidateResourcesDir = validateDir,
            WaitPid = waitPid,
            CheckUpdateOnly = checkUpdate,
            AutoUpdate = autoUpdate,
            ForceTour = forceTour,
            StartServer = startServer,
            Mcp = mcp,
            Hosted = Hosting.HostedMode.FromEnvironment(),
            Maintenance = Hosting.HostedMode.IsMaintenance(),
        };
    }

    public void Start(bool withBot, Action<string>? logSink = null)
    {
        if (logSink is not null)
        {
            ApiHost.Log += logSink;
            UdpRelay.Line += logSink;
            ExternalRelay.Line += line => logSink($"[relay] {line}");
        }

        _withBot = withBot;
        Open();
        ApiHost.RestartDue += () => _ = RestartAsync();
        if (_tellMode) ApiHost.EmitLog("INFO", "server", I18n.T("str.srv.mode_told"));
    }

    /// <summary>When somebody opens the program again it ends, which is the cleanest. Without anybody it closes the server and opens it here.</summary>
    public async Task RestartAsync(TimeSpan? between = null)
    {
        ApiHost.EmitLog("INFO", "restart", "Restarting...");
        if (SomebodyOpensItAgain || !await RestartSteps.RunAsync(Close, Open, line => ApiHost.EmitLog("ERROR", "restart", line), between ?? TimeSpan.FromSeconds(3)))
            MustEnd?.Invoke(RestartSteps.ExitCode);
    }

    private void Close()
    {
        UdpRelay.Stop();
        ExternalRelay.Stop();
        ApiHost.Stop();
    }

    private void Open()
    {
        if (_maintenance)
        {
            ApiHost.StartForMaintenance(Config);
            return;
        }
        ApiHost.Start(Config);
        if (string.Equals(Config.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(Config.RelayExePath)
            && File.Exists(Config.RelayExePath))
        {
            ExternalRelay.Start(Config.RelayExePath, Config.RelayPort);
        }
        else
        {
            UdpRelay.Start(Config.RelayPort, ApiHost.WorldSync, ApiHost.BaseDirectory);
        }

        if (_withBot)
            ApiHost.Bot.Start(ApiHost, Config);
    }

    /// <summary>Without a window nothing is installed by itself: the console says that there is a new version.</summary>
    public Task WatchUpdatesAsync(Action<string> say, CancellationToken ct) =>
        new UpdateNoticeLoop(() => Config.AutoCheckUpdates, stop => ServerUpdater.CheckAsync(Config.MasterServerUrl, stop), say)
            .RunAsync(UpdateNoticeLoop.Every, ct);

    private static void ApplyOverrides(ServerConfig cfg, HeadlessLaunchOptions o)
    {
        if (o.HttpPort is >= 1 and <= 65535) cfg.InfoPort = o.HttpPort.Value;
        if (o.UdpPort is >= 1 and <= 65535) cfg.RelayPort = o.UdpPort.Value;
        if (!string.IsNullOrWhiteSpace(o.AdminKey)) cfg.AdminApiKey = o.AdminKey;
        if (o.RconPort is >= 1024 and <= 65535) cfg.RconPort = o.RconPort.Value;
        if (!string.IsNullOrWhiteSpace(o.RconPassword)) { cfg.RconPassword = o.RconPassword; cfg.RconEnabled = true; }
        if (!string.IsNullOrWhiteSpace(o.PublicHost)) cfg.PublicHost = o.PublicHost;
        if (!string.IsNullOrWhiteSpace(o.ServerName)) cfg.ServerName = o.ServerName;
        if (!string.IsNullOrWhiteSpace(o.Visibility)) cfg.Visibility = o.Visibility;
        if (o.Mode is not null) cfg.GameMode = o.Mode;
    }

    private static int? ParseIntEnv(string name) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out int val) ? val : null;

    public void Dispose()
    {
        ExternalRelay.Dispose();
        UdpRelay.Dispose();
        ApiHost.Dispose();
    }
}
