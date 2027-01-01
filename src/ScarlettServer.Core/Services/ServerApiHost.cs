using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ScarlettServer.Services.Resources;

namespace ScarlettServer.Services;

public sealed record ServerInfoPayload(
    string Id,
    string Name,
    string Description,
    string Motd,
    string Region,
    string[] Tags,
    string Host,
    int RelayPort,
    int InfoPort,
    int PlayersOnline,
    int MaxPlayers,
    bool HasPassword,
    string Visibility,
    string GameVersion,
    long UptimeSeconds,
    string TransportMode,
    bool EnforceRequiredMods,
    int RequiredModsCount,
    ServerModEntry[] RequiredMods,
    int RegisteredPlayersCount,
    bool WhitelistEnabled = false,
    int QueueLength = 0,
    string BannerUrl = "",
    string RulesText = "",
    string DiscordUrl = "",
    string WebsiteUrl = "",
    string SaveTemplateSha256 = "",
    long SaveTemplateSize = 0,
    string SaveTemplateName = "",
    string ServerVersion = "2.20.0",
    int ProtocolVersion = ServerApiHost.CurrentProtocolVersion,
    bool RequireRulesAcceptance = false);

public sealed class ActiveSession
{
    public string SessionToken { get; init; } = "";
    public string PlayerId { get; init; } = "";
    public string Username { get; init; } = "Player";
    public string Ip { get; init; } = "";
    public DateTimeOffset ConnectedUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public Net.Snet2SessionGrant? Grant { get; init; }
}

internal sealed record JoinRequestPayload(
    string? PlayerId,
    string? PlayerName,
    string? AvatarColor,
    string? Bio,
    string? Password,
    string[]? InstalledModIds,
    string? CharacterModel = null,
    string? RulesAcceptedVersion = null,
    string? PublicKeyHex = null,
    long HubAttestationIssuedUtc = 0,
    string? HubAttestationSignatureHex = null,
    string? SessionPublicKeyHex = null,
    string? JoinChallenge = null,
    string? IdentitySignatureHex = null,
    bool CanWait = false);

internal sealed record SyncStatsPayload(string? SessionToken, PlayerStats? Stats);

internal sealed class DirectoryEntry
{
    public ServerInfoPayload Info { get; set; } = default!;
    public DateTimeOffset LastSeenUtc { get; set; }
}

/// <summary>
/// Original zero-NuGet HTTP API hosting server metadata, authentication, role/whitelist/queue/rate-limit
/// guards, player stats sync, required mod downloads, moderation/audit logging, auto-backups, and remote admin API.
/// </summary>
public sealed partial class ServerApiHost : IDisposable
{
    public const string CurrentServerVersion = "2.20.0";
    public const int CurrentProtocolVersion = 8;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    private readonly ConcurrentDictionary<string, ActiveSession> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Reason, DateTimeOffset At)> _kickedTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DirectoryEntry> _directory = new(StringComparer.OrdinalIgnoreCase);

    private string _modsDir;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private DateTimeOffset _startedAt;
    private ServerConfig _config = new();

    public ServerApiHost(string? configPath = null)
    {
        ConfigFilePath = configPath;
        if (File.Exists(configPath)) _config = ServerConfigStore.Load(configPath);  // before the first Start there are already things to read and to save
        BaseDirectory = ServerConfigStore.BaseDirectoryOf(configPath);
        string dataDir = ServerConfigStore.DataDirectory(configPath);
        _modsDir = ServerConfigStore.ServerModsDirectory(configPath);
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(_modsDir);

        Players = new PlayerDatabase(Path.Combine(dataDir, "players.json"));
        Moderation = new ModerationService(Path.Combine(dataDir, "bans.json"));
        Access = new AccessControlService(dataDir);
        Gate = new QueueAndRateLimiter();
        Logs = new ServerLogService(BaseDirectory);
        WorldLog = new WorldLogService(Logs.LogsDirectory);
        _journal = new Net.EntityJournal(WorldLog.Write);
        Commands = new AdminCommandQueue();
        World = new WorldCatalogService(dataDir);
        WorldSync = new WorldSyncService { Moved = Bot.Roads.Note };
        Resources = new ResourcePackService(ServerConfigStore.ResourcesDirectory(configPath), Path.Combine(BaseDirectory, "base-resources")) { BaseWanted = name => BaseResources.IsOn(_config, name),
            StaysStopped = name => StoppedResources.Has(_config.StoppedResources, name) || ((BaseResources.IsRoleplay(name) || IsCopy(name)) && !BaseResources.IsOn(_config, name)) };
        SaveTemplate = new ServerSaveTemplateService(dataDir);
        InitPlatformServices(dataDir);
    }

    public string? ConfigFilePath { get; }
    public string BaseDirectory { get; }
    public PlayerDatabase Players { get; }
    public ModerationService Moderation { get; }
    public AccessControlService Access { get; }
    public QueueAndRateLimiter Gate { get; }
    public ServerLogService Logs { get; }
    /// <summary>What appears, changes hands and goes away. See /worldlog.</summary>
    public WorldLogService WorldLog { get; }
    private readonly Net.EntityJournal _journal;
    public ServerSaveTemplateService SaveTemplate { get; }
    public AdminCommandQueue Commands { get; }
    public string ModsDirectory => _modsDir;

    public event Action<string>? Log;
    public event Action? StateChanged;

    public bool IsRunning => _listener is { IsListening: true };
    public DateTimeOffset StartedAtUtc => _startedAt;
    public string BoundPrefix { get; private set; } = "";
    public int PlayersOnline => PruneAndCountOnline();
    public int DirectoryCount => PruneAndCountDirectory();

    public void EmitLog(string level, string category, string message)
    {
        LogEntry entry = Logs.WriteLog(level, category, message);
        Log?.Invoke(entry.Formatted);
        _world?.ConsoleSaid(category, entry.Formatted);
    }

    public void Start(ServerConfig config)
    {
        if (IsRunning)
            return;

        UpdateConfig(config);
        if (ServerDefaults.TakeNotice(ConfigFilePath) is { } turnedOn)
            EmitLog("WARN", "host", $"This version starts with everything on. Turned on in your settings, this one time: {turnedOn}. The same commands with 'off' turn them off, and they stay off.");
        _startedAt = DateTimeOffset.UtcNow;
        _sessions.Clear();
        _kickedTokens.Clear();
        _directory.Clear();
        Gate.ClearQueue();
        Players.Load();
        Moderation.Load();
        Access.Load();
        World.Load();
        StartPlatformServices();
        TellDamagedFiles();
        foreach (string wrong in ServerConfigCheck.UnknownKeys(config)) EmitLog("WARN", "config", $"server-config.json: {wrong}");

        _listener = new HttpListener();
        string lanPrefix = $"http://+:{config.InfoPort}/";
        string localPrefix = $"http://localhost:{config.InfoPort}/";

        try
        {
            _listener.Prefixes.Add(lanPrefix);
            _listener.Start();
            BoundPrefix = lanPrefix;
        }
        catch (HttpListenerException)
        {
            _listener.Close();
            _listener = new HttpListener();
            _listener.Prefixes.Add(localPrefix);
            _listener.Start();
            BoundPrefix = localPrefix;
            EmitHttpBindWarning(lanPrefix, localPrefix);
        }

        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token; // as in the relay: never on the thread of the window
        _ = Task.Run(() => AcceptLoopAsync(ct));
        _ = Task.Run(() => HeartbeatLoopAsync(ct));
        _ = Task.Run(() => AutoBackupLoopAsync(ct));
        _ = Task.Run(() => AutoAnnounceLoopAsync(ct));
        EmitLog("INFO", "http", $"API HTTP escuchando en {BoundPrefix} (transporte={_config.TransportMode})");
        Webhooks.Enqueue(_config, "start", "Server Started", $"Listening on {BoundPrefix} · {_config.Region}", 0x2EA043);
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        Bot.Stop(this);
        StopPlatformServices();
        bool wasRunning = IsRunning;
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* closing */ }
        try { _listener?.Close(); } catch { /* closing */ }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _sessions.Clear();
        Gate.ClearQueue();
        WorldLog.Close();
        if (wasRunning)
            Webhooks.Enqueue(_config, "stop", "Server Stopped", "Graceful server shutdown.", 0x949BA4);
        StateChanged?.Invoke();
    }

    public void UpdateConfig(ServerConfig config)
    {
        _config = config;
        ApplyRelayPolicy();
    }

    public IReadOnlyList<ActiveSession> GetOnlineSessions()
    {
        PruneAndCountOnline();
        return _sessions.Values.OrderBy(s => s.Username).ToList();
    }

    public bool IsPlayerOnline(string playerId)
    {
        PruneAndCountOnline();
        return _sessions.Values.Any(s => s.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase));
    }

    /// <returns>Whether it is on its way to the player.</returns>
    public bool ExecuteAdminAction(string playerId, string type, Dictionary<string, string>? payload = null, string actor = "HostUI")
    {
        payload ??= new Dictionary<string, string>();
        if (type == "set_money"
            && long.TryParse(payload.GetValueOrDefault("cash"), out long cash)
            && long.TryParse(payload.GetValueOrDefault("bank"), out long bank))
        {
            Players.SetMoney(playerId, cash, bank);
        }
        else if (type == "give_item")
        {
            string item = payload.GetValueOrDefault("name") ?? "item";
            int qty = int.TryParse(payload.GetValueOrDefault("quantity"), out int q) ? Math.Max(1, q) : 1;
            Players.GiveItem(playerId, payload.GetValueOrDefault("itemId") ?? item, item, qty);
        }
        else if (type == "teleport"
            && double.TryParse(payload.GetValueOrDefault("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            && double.TryParse(payload.GetValueOrDefault("y"), NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            && double.TryParse(payload.GetValueOrDefault("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            Players.SetPosition(playerId, x, y, z);
        }

        if (!Commands.Enqueue(playerId, type, payload))
            return false;

        RegisterAntiCheatAdminEffect(playerId, type, payload);
        Logs.WriteAudit(actor, type, playerId, string.Join(",", payload.Select(kv => $"{kv.Key}={kv.Value}")));
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] {type} -> {playerId}");
        StateChanged?.Invoke();
        return true;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true } listener)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception) when (ct.IsCancellationRequested || _listener is null) { break; }
            catch (Exception ex) { EmitLog("ERROR", "http", $"Accept error: {ex.Message}"); continue; }

            _ = Task.Run(() => HandleRequestAsync(ctx), ct);
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await SendHeartbeatOnceAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                MasterHeartbeatOk = false;
                MasterHeartbeatVerified = false;
                MasterHeartbeatSummary = ex.Message;
                EmitLog("WARN", "master", $"Heartbeat warning: {ex.Message}");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
        }
    }

    private async Task AutoBackupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            int mins = Math.Clamp(_config.AutoBackupIntervalMinutes, 5, 1440);
            try { await Task.Delay(TimeSpan.FromMinutes(mins), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }

            if (_config.AutoBackupEnabled)
            {
                try
                {
                    ServerBackupEntry bk = ServerBackupService.CreateBackup(
                        BaseDirectory, ConfigFilePath, "Auto-backup programado", _config.BackupRetentionCount);
                    EmitLog("INFO", "backup", $"Backup automático creado: {bk.FileName}");
                    StateChanged?.Invoke();
                }
                catch (Exception ex) { EmitLog("WARN", "backup", $"Auto-backup error: {ex.Message}"); }
            }
        }
    }

    private ServerInfoPayload BuildInfo(string host)
    {
        ServerModEntry[] mods = _config.RequiredMods.ToArray();
        SaveTemplateInfo tpl = SaveTemplate.GetInfo();
        return new ServerInfoPayload(
            _config.ServerId, _config.ServerName, _config.Description, _config.Motd, _config.Region,
            _config.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            host, _config.RelayPort, _config.InfoPort, PruneAndCountOnline(), Math.Max(1, _config.MaxPlayers),
            _config.HasPassword, _config.Visibility, "1.0.2.1",
            (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds,
            string.IsNullOrWhiteSpace(_config.TransportMode) ? "native-udp" : _config.TransportMode,
            _config.EnforceRequiredMods, mods.Count(m => m.Required), mods, Players.Count,
            _config.EnableWhitelist, Gate.QueueCount, _config.BannerUrl, _config.RulesText, _config.DiscordUrl, _config.WebsiteUrl,
            tpl.Sha256, tpl.SizeBytes, tpl.FileName,
            CurrentServerVersion, CurrentProtocolVersion, _config.RequireRulesAcceptance);
    }

    private int PruneAndCountOnline()
    {
        foreach (var kv in _sessions)
            if (IsExpired(kv.Value)) _sessions.TryRemove(kv.Key, out _);
        return _sessions.Values.Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
    }

    private int PruneAndCountDirectory()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-90);
        foreach (var kv in _directory)
            if (kv.Value.LastSeenUtc < cutoff) _directory.TryRemove(kv.Key, out _);
        return _directory.Count;
    }

    public void Dispose()
    {
        Stop();
        DisposePlatformServices();
    }
}
