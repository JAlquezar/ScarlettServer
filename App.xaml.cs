using System.IO;
using System.Windows;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class App : Application
{
    private ServerApiHost? _headlessApi;
    private ScarlettUdpRelay? _headlessUdp;
    private RelayProcess? _headlessRelay;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        bool headless = false;
        string? configPath = null;
        string? profileName = null;

        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i].Equals("--headless", StringComparison.OrdinalIgnoreCase))
                headless = true;
            else if (e.Args[i].Equals("--config", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                configPath = e.Args[++i];
            else if (e.Args[i].Equals("--profile", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                profileName = e.Args[++i];
        }

        if (string.IsNullOrWhiteSpace(configPath) && !string.IsNullOrWhiteSpace(profileName))
            configPath = DeploymentTools.ResolveProfileConfigPath(profileName);

        if (headless)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartHeadless(configPath);
            return;
        }

        ServerConfig startupCfg = ServerConfigStore.Load(configPath);
        string? extraLocales = configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(configPath), "locales");
        I18n.Apply(startupCfg.Language, extraLocales);

        var win = new MainWindow(configPath, profileName);
        MainWindow = win;
        win.Show();
    }

    private void StartHeadless(string? configPath)
    {
        ServerConfig cfg = ServerConfigStore.Load(configPath);
        if (!File.Exists(string.IsNullOrWhiteSpace(configPath) ? ServerConfigStore.DefaultPath : configPath))
            ServerConfigStore.Save(cfg, configPath);

        _headlessApi = new ServerApiHost(configPath);
        _headlessUdp = new ScarlettUdpRelay();
        _headlessRelay = new RelayProcess();
        _headlessApi.Log += line => Console.WriteLine(line);
        _headlessUdp.Line += line => Console.WriteLine(line);
        _headlessRelay.Line += line => Console.WriteLine($"[relay] {line}");

        Console.CancelKeyPress += (_, args) =>
        {
            args.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => Shutdown()));
        };

        try
        {
            _headlessApi.Start(cfg);
            if (string.Equals(cfg.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(cfg.RelayExePath)
                && File.Exists(cfg.RelayExePath))
            {
                _headlessRelay.Start(cfg.RelayExePath, cfg.RelayPort);
            }
            else
            {
                _headlessUdp.Start(cfg.RelayPort, _headlessApi.WorldSync);
            }

            Console.WriteLine($"[headless] ScarlettServer v0.5.0 ready on {_headlessApi.BoundPrefix} ({cfg.Visibility}, {cfg.TransportMode})");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[headless] failed to start: {ex.Message}");
            Shutdown(1);
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _headlessUdp?.Dispose();
        _headlessRelay?.Dispose();
        _headlessApi?.Dispose();
    }
}
