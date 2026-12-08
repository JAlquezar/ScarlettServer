using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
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
    long UptimeSeconds);

internal sealed record JoinRequestPayload(string? PlayerName, string? Password);

internal sealed class DirectoryEntry
{
    public ServerInfoPayload Info { get; set; } = default!;
    public DateTimeOffset LastSeenUtc { get; set; }
}

/// <summary>
/// Lightweight zero-NuGet HTTP API hosting <c>/api/info</c>, password-checked <c>/api/join</c>,
/// and optional FiveM-style community master directory (<c>/api/directory</c> + <c>/api/heartbeat</c>).
/// </summary>
public sealed class ServerApiHost : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private readonly ConcurrentDictionary<string, DateTimeOffset> _players = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DirectoryEntry> _directory = new(StringComparer.OrdinalIgnoreCase);
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private DateTimeOffset _startedAt;
    private ServerConfig _config = new();

    public event Action<string>? Log;
    public event Action? StateChanged;

    public bool IsRunning => _listener is { IsListening: true };
    public string BoundPrefix { get; private set; } = "";
    public int PlayersOnline => PruneAndCountPlayers();
    public int DirectoryCount => PruneAndCountDirectory();

    public void Start(ServerConfig config)
    {
        if (IsRunning)
            return;

        _config = config;
        _startedAt = DateTimeOffset.UtcNow;
        _players.Clear();
        _directory.Clear();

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
            Log?.Invoke($"[server] aviso: sin permisos URLACL para '+' (LAN). Escuchando solo en {localPrefix}");
            Log?.Invoke($"[server] para LAN/Internet ejecuta como Admin: netsh http add urlacl url={lanPrefix} user=Everyone");
        }

        _cts = new CancellationTokenSource();
        _ = AcceptLoopAsync(_cts.Token);
        _ = HeartbeatLoopAsync(_cts.Token);
        Log?.Invoke($"[server] API HTTP escuchando en {BoundPrefix}");
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* closing */ }
        try { _listener?.Close(); } catch { /* closing */ }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        StateChanged?.Invoke();
    }

    public void UpdateConfig(ServerConfig config) => _config = config;

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true } listener)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync();
            }
            catch (Exception) when (ct.IsCancellationRequested || _listener is null)
            {
                break;
            }
            catch (Exception ex)
            {
                Log?.Invoke($"[server] accept error: {ex.Message}");
                continue;
            }

            _ = Task.Run(() => HandleRequestAsync(ctx), ct);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        string path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
        string method = ctx.Request.HttpMethod.ToUpperInvariant();

        try
        {
            if (method == "GET" && path == "/api/info")
            {
                await WriteJsonAsync(ctx.Response, 200, BuildInfo(ResolveHostFromRequest(ctx.Request)));
                return;
            }

            if (method == "POST" && path == "/api/join")
            {
                await HandleJoinAsync(ctx);
                return;
            }

            if (_config.EnableMasterDirectory && method == "GET" && path == "/api/directory")
            {
                PruneAndCountDirectory();
                var servers = _directory.Values.Select(d => d.Info).ToList();
                if (string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase)
                    && !servers.Any(s => s.Id == _config.ServerId))
                {
                    servers.Insert(0, BuildInfo(ResolveHostFromRequest(ctx.Request)));
                }
                await WriteJsonAsync(ctx.Response, 200, new { updatedAt = DateTimeOffset.UtcNow, servers });
                return;
            }

            if (_config.EnableMasterDirectory && method == "POST" && path == "/api/heartbeat")
            {
                await HandleHeartbeatAsync(ctx);
                return;
            }

            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Not found" });
        }
        catch (Exception ex)
        {
            Log?.Invoke($"[server] request error ({path}): {ex.Message}");
            try { await WriteJsonAsync(ctx.Response, 500, new { ok = false, message = ex.Message }); }
            catch { /* response closed */ }
        }
    }

    private async Task HandleJoinAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        string body = await reader.ReadToEndAsync();
        JoinRequestPayload? req = JsonSerializer.Deserialize<JoinRequestPayload>(body, JsonOptions);

        string player = string.IsNullOrWhiteSpace(req?.PlayerName) ? "Player" : req.PlayerName.Trim();
        if (_config.HasPassword && !PasswordHasher.Verify(_config.PasswordSalt, _config.PasswordHash, req?.Password ?? ""))
        {
            Log?.Invoke($"[server] acceso denegado a '{player}' (contraseña incorrecta)");
            await WriteJsonAsync(ctx.Response, 401, new
            {
                ok = false,
                message = "Contraseña incorrecta.",
                relayAddress = "",
                roomCode = "",
                motd = "",
                serverName = _config.ServerName,
            });
            return;
        }

        int current = PruneAndCountPlayers();
        if (!_players.ContainsKey(player) && current >= _config.MaxPlayers)
        {
            await WriteJsonAsync(ctx.Response, 403, new
            {
                ok = false,
                message = $"Servidor lleno ({current}/{_config.MaxPlayers}).",
                relayAddress = "",
                roomCode = "",
                motd = "",
                serverName = _config.ServerName,
            });
            return;
        }

        _players[player] = DateTimeOffset.UtcNow;
        StateChanged?.Invoke();

        string host = ResolveHostFromRequest(ctx.Request);
        string relayAddress = $"{host}:{_config.RelayPort}";
        Log?.Invoke($"[server] '{player}' conectado -> relay {relayAddress} (sala {_config.RoomCode})");

        await WriteJsonAsync(ctx.Response, 200, new
        {
            ok = true,
            message = "Acceso concedido.",
            relayAddress,
            roomCode = _config.RoomCode,
            motd = _config.Motd,
            serverName = _config.ServerName,
        });
    }

    private async Task HandleHeartbeatAsync(HttpListenerContext ctx)
    {
        using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
        string body = await reader.ReadToEndAsync();
        ServerInfoPayload? info = JsonSerializer.Deserialize<ServerInfoPayload>(body, JsonOptions);
        if (info is null || string.IsNullOrWhiteSpace(info.Id))
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Payload inválido" });
            return;
        }

        string host = string.IsNullOrWhiteSpace(info.Host)
            ? (ctx.Request.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1")
            : info.Host;

        ServerInfoPayload normalized = info with { Host = host };
        _directory[info.Id] = new DirectoryEntry { Info = normalized, LastSeenUtc = DateTimeOffset.UtcNow };
        StateChanged?.Invoke();
        await WriteJsonAsync(ctx.Response, 200, new { ok = true });
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(_config.MasterServerUrl))
                {
                    string url = _config.MasterServerUrl.Trim().TrimEnd('/') + "/api/heartbeat";
                    await Http.PostAsJsonAsync(url, BuildInfo(_config.PublicHost), JsonOptions, ct);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Log?.Invoke($"[server] heartbeat warning: {ex.Message}"); }

            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private ServerInfoPayload BuildInfo(string host) => new(
        _config.ServerId,
        _config.ServerName,
        _config.Description,
        _config.Motd,
        _config.Region,
        _config.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        host,
        _config.RelayPort,
        _config.InfoPort,
        PruneAndCountPlayers(),
        Math.Max(1, _config.MaxPlayers),
        _config.HasPassword,
        _config.Visibility,
        "1.0.2.1",
        (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds);

    private string ResolveHostFromRequest(HttpListenerRequest req)
    {
        if (!string.IsNullOrWhiteSpace(_config.PublicHost))
            return _config.PublicHost.Trim();

        string? hostHeader = req.UserHostName;
        if (!string.IsNullOrWhiteSpace(hostHeader))
        {
            int colon = hostHeader.LastIndexOf(':');
            return colon > 0 && !hostHeader.EndsWith(']') ? hostHeader[..colon] : hostHeader;
        }

        return "127.0.0.1";
    }

    private int PruneAndCountPlayers()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddMinutes(-30);
        foreach (var kv in _players)
            if (kv.Value < cutoff) _players.TryRemove(kv.Key, out _);
        return _players.Count;
    }

    private int PruneAndCountDirectory()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-90);
        foreach (var kv in _directory)
            if (kv.Value.LastSeenUtc < cutoff) _directory.TryRemove(kv.Key, out _);
        return _directory.Count;
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int status, object payload)
    {
        res.StatusCode = status;
        res.ContentType = "application/json; charset=utf-8";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }

    public void Dispose() => Stop();
}
