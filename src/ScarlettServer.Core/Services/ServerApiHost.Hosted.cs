using System.Net;
using ScarlettServer.Services.Hosting;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>What is different in a server that lives in the computer of somebody else, and the server that is only open for its files. See <see cref="HostedMode"/>.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>Null in the computer of the owner, where everything is theirs.</summary>
    public HostedMode? Hosted { get; set; }

    /// <summary>Open only for its administration: its files and its settings, without a game.</summary>
    public bool InMaintenance { get; private set; }

    private void KeepHosted()
    {
        if (Hosted?.Apply(_config) is not { Count: > 0 } changed || !IsRunning) return;
        ServerConfigStore.Save(_config, ConfigFilePath);  // whoever changed it had already written it
        EmitLog("WARN", "host", I18n.F("str.hosted.kept_fmt", string.Join(", ", changed)));
    }

    /// <summary>A path that an order gives. In the computer of the owner, any; in the one of somebody else, only inside the folder of the server.</summary>
    public string? MayRead(string path) => Hosted is null ? path : HostedMode.Inside(BaseDirectory, path);

    private RelayPlayer? InGame(string id) =>
        UdpRelay?.FindPlayer(id) is { } p ? Hosted is not null && IPAddress.TryParse(p.Address, out IPAddress? real) ? p with { Address = Hosted.Veil(real).ToString() } : p : null;

    /// <summary>
    /// The server is stopped, and its owner still changes its files, its settings and its backups, by the same API. It uses little, and nobody can play:
    /// whoever asks for anything else hears that it is closed.
    /// </summary>
    public void StartForMaintenance(ServerConfig config)
    {
        if (IsRunning) return;
        InMaintenance = true;
        UpdateConfig(config);
        _startedAt = DateTimeOffset.UtcNow;
        Players.Load();
        Moderation.Load();
        Access.Load();
        World.Load();
        Storage.EnsureInitialized();
        WorldSync.SetEnvironment(_config.Weather, _config.GameHour, _config.GameMinute, _config.TimeScale);
        ShowWorld(setClock: true);
        ForgetUploads();
        WriteBaseResources();
        Resources.Forget();
        Resources.ScanAndReload();
        TellDamagedFiles();
        OpenWeb(config.InfoPort);
        EmitLog("INFO", "http", I18n.F("str.hosted.maintenance_fmt", BoundPrefix));
        StateChanged?.Invoke();
    }

    private CancellationToken OpenWeb(int port)
    {
        string lanPrefix = $"http://+:{port}/", localPrefix = $"http://localhost:{port}/";
        _listener = new HttpListener();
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
        CancellationToken ct = _cts.Token;  // as in the relay: never on the thread of the window
        _ = Task.Run(() => AcceptLoopAsync(ct));
        return ct;
    }
}
