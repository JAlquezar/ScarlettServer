using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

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
    string ServerVersion = "1.17.0",
    int ProtocolVersion = 6);

public sealed class ActiveSession
{
    public string SessionToken { get; init; } = "";
    public string PlayerId { get; init; } = "";
    public string Username { get; init; } = "Player";
    public string Ip { get; init; } = "";
    public DateTimeOffset ConnectedUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
}

internal sealed record JoinRequestPayload(
    string? PlayerId,
    string? PlayerName,
    string? AvatarColor,
    string? Bio,
    string? Password,
    string[]? InstalledModIds,
    string? CharacterModel = null);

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
    public const string CurrentServerVersion = "1.17.0";
    public const int CurrentProtocolVersion = 6;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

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
        Commands = new AdminCommandQueue();
        World = new WorldCatalogService(dataDir);
        WorldSync = new WorldSyncService();
        Resources = new ResourcePackService(ServerConfigStore.ResourcesDirectory(configPath));
        SaveTemplate = new ServerSaveTemplateService(dataDir);
    }

    public string? ConfigFilePath { get; }
    public string BaseDirectory { get; }
    public PlayerDatabase Players { get; }
    public ModerationService Moderation { get; }
    public AccessControlService Access { get; }
    public QueueAndRateLimiter Gate { get; }
    public ServerLogService Logs { get; }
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
    }

    public void Start(ServerConfig config)
    {
        if (IsRunning)
            return;

        _config = config;
        _startedAt = DateTimeOffset.UtcNow;
        _sessions.Clear();
        _kickedTokens.Clear();
        _directory.Clear();
        Gate.ClearQueue();
        Players.Load();
        Moderation.Load();
        Access.Load();
        World.Load();
        WorldSync.SetEnvironment(_config.Weather, _config.GameHour, _config.GameMinute, _config.TimeScale);
        WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        WorldSync.SetPopulation(_config.TrafficDensity, _config.PedDensity, _config.RandomCopsEnabled, _config.SharedAmbientSync);
        WorldSync.SetVoice(_config.VoiceEnabled, _config.VoiceProximityMeters);
        Resources.ScanAndReload();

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
            EmitLog("WARN", "http", $"Sin permisos URLACL para '+'; escuchando solo en {localPrefix}");
            EmitLog("WARN", "http", $"Para LAN/Internet (Admin): netsh http add urlacl url={lanPrefix} \"sddl=D:(A;;GX;;;WD)\"");
        }

        _cts = new CancellationTokenSource();
        _ = AcceptLoopAsync(_cts.Token);
        _ = HeartbeatLoopAsync(_cts.Token);
        _ = AutoBackupLoopAsync(_cts.Token);
        _ = AutoAnnounceLoopAsync(_cts.Token);
        EmitLog("INFO", "http", $"API HTTP escuchando en {BoundPrefix} (transporte={_config.TransportMode})");
        _ = DiscordWebhookService.SendEventFireAndForget(_config, "start", "Server Started", $"Listening on {BoundPrefix} · {_config.Region}", 0x2EA043);
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        Bot.Stop(this);
        bool wasRunning = IsRunning;
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* closing */ }
        try { _listener?.Close(); } catch { /* closing */ }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _sessions.Clear();
        Gate.ClearQueue();
        if (wasRunning)
            _ = DiscordWebhookService.SendEventFireAndForget(_config, "stop", "Server Stopped", "Graceful server shutdown.", 0x949BA4);
        StateChanged?.Invoke();
    }

    public void UpdateConfig(ServerConfig config) => _config = config;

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

    public void KickPlayer(string playerId, string reason = "Expulsado por administración.", string actor = "HostUI")
    {
        foreach (var kv in _sessions)
        {
            if (kv.Value.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                _kickedTokens[kv.Key] = (reason, DateTimeOffset.UtcNow);
        }
        Logs.WriteAudit(actor, "kick", playerId, reason);
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Kick -> {playerId}: {reason}");
        BroadcastEvent("leave", playerId);
        _ = DiscordWebhookService.SendEventFireAndForget(_config, "kick", "Player Kicked", $"`{playerId}` kicked by {actor}: {reason}", 0xE6A23C);
        StateChanged?.Invoke();
    }

    public BanRecord BanPlayer(
        string? playerId,
        string? username,
        string? ip,
        string reason,
        TimeSpan? duration,
        bool includeIp,
        string actor = "HostUI")
    {
        BanRecord ban = Moderation.BanPlayer(playerId, username, ip, reason, duration, includeIp, actor);
        if (!string.IsNullOrWhiteSpace(playerId))
            KickPlayer(playerId, $"Baneado: {ban.Reason}", actor);

        if (includeIp && !string.IsNullOrWhiteSpace(ip))
        {
            foreach (var kv in _sessions)
            {
                if (kv.Value.Ip.Equals(ip, StringComparison.OrdinalIgnoreCase) && _sessions.TryRemove(kv.Key, out _))
                    _kickedTokens[kv.Key] = ($"IP baneada: {ban.Reason}", DateTimeOffset.UtcNow);
            }
        }

        string target = username ?? playerId ?? ip ?? "unknown";
        Logs.WriteAudit(actor, includeIp ? "ban_ip" : "ban", target, ban.Reason);
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] Ban {ban.Id} -> {target}: {ban.Reason}");
        _ = DiscordWebhookService.SendEventFireAndForget(_config, "ban", "Player Banned", $"`{target}` banned by {actor}: {ban.Reason}", 0xE23B4E);
        StateChanged?.Invoke();
        return ban;
    }

    public void ExecuteAdminAction(string playerId, string type, Dictionary<string, string>? payload = null, string actor = "HostUI")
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
            && double.TryParse(payload.GetValueOrDefault("x"), out double x)
            && double.TryParse(payload.GetValueOrDefault("y"), out double y)
            && double.TryParse(payload.GetValueOrDefault("z"), out double z))
        {
            Players.SetPosition(playerId, x, y, z);
        }

        if (!Commands.Enqueue(playerId, type, payload))
            return;

        Logs.WriteAudit(actor, type, playerId, string.Join(",", payload.Select(kv => $"{kv.Key}={kv.Value}")));
        Log?.Invoke($"[{DateTime.Now:HH:mm:ss}] [ADMIN] {type} -> {playerId}");
        StateChanged?.Invoke();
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
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                MasterHeartbeatOk = false;
                MasterHeartbeatVerified = false;
                MasterHeartbeatSummary = ex.Message;
                EmitLog("WARN", "master", $"Heartbeat warning: {ex.Message}");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task AutoBackupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            int mins = Math.Clamp(_config.AutoBackupIntervalMinutes, 5, 1440);
            try { await Task.Delay(TimeSpan.FromMinutes(mins), ct); }
            catch (OperationCanceledException) { break; }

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
            CurrentServerVersion, CurrentProtocolVersion);
    }

    private int PruneAndCountOnline()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddMinutes(-30);
        foreach (var kv in _sessions)
            if (kv.Value.LastSeenUtc < cutoff) _sessions.TryRemove(kv.Key, out _);
        return _sessions.Values.Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
    }

    private int PruneAndCountDirectory()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-90);
        foreach (var kv in _directory)
            if (kv.Value.LastSeenUtc < cutoff) _directory.TryRemove(kv.Key, out _);
        return _directory.Count;
    }

    public void Dispose() => Stop();
}
