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
        bool withBot = false;
        string? configPath = null;
        string? profileName = null;
        int waitPid = 0;

        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i].Equals("--headless", StringComparison.OrdinalIgnoreCase))
                headless = true;
            else if (e.Args[i].Equals("--with-bot", StringComparison.OrdinalIgnoreCase))
                withBot = true;
            else if (e.Args[i].Equals("--config", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                configPath = e.Args[++i];
            else if (e.Args[i].Equals("--profile", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                profileName = e.Args[++i];
            else if (e.Args[i].Equals("--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                int.TryParse(e.Args[++i], out waitPid);
            else if (e.Args[i].Equals("--stress-test", StringComparison.OrdinalIgnoreCase))
            {
                int clients = (i + 1 < e.Args.Length && int.TryParse(e.Args[i + 1], out int parsed)) ? Math.Clamp(parsed, 2, 128) : 60;
                var rep = Services.Net.Snet2LoadTestHarness.RunStress(clients);
                Console.WriteLine($"SNET2_STRESS clients={rep.ClientCount} hs={rep.HandshakesOk} back={rep.MaxBackwardStepMeters:0.00}m jump={rep.MaxJumpMeters:0.00}m rb={rep.RubberBandViolations}");
                Environment.Exit(rep.HandshakesOk == rep.ClientCount && rep.RubberBandViolations == 0 ? 0 : 1);
                return;
            }
        }

        if (waitPid > 0)
        {
            try
            {
                using var prev = System.Diagnostics.Process.GetProcessById(waitPid);
                prev.WaitForExit(10_000);
            }
            catch { /* already exited */ }
        }
        ServerUpdater.CleanupOldFiles();

        if (string.IsNullOrWhiteSpace(configPath) && !string.IsNullOrWhiteSpace(profileName))
            configPath = DeploymentTools.ResolveProfileConfigPath(profileName);

        if (headless)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartHeadless(configPath, withBot);
            return;
        }

        ServerConfig startupCfg = ServerConfigStore.Load(configPath);
        string? extraLocales = configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(configPath), "locales");
        I18n.Apply(startupCfg.Language, extraLocales);

        var win = new MainWindow(configPath, profileName);
        MainWindow = win;
        win.Show();
    }

    private void StartHeadless(string? configPath, bool withBot = false)
    {
        ServerConfig cfg = ServerConfigStore.Load(configPath);
        if (!File.Exists(string.IsNullOrWhiteSpace(configPath) ? ServerConfigStore.DefaultPath : configPath))
            ServerConfigStore.Save(cfg, configPath);

        _headlessApi = new ServerApiHost(configPath);
        _headlessUdp = new ScarlettUdpRelay();
        _headlessRelay = new RelayProcess();
        _headlessApi.AttachUdpRelay(_headlessUdp);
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

            if (withBot)
            {
                _headlessApi.Bot.Start(_headlessApi, cfg);
            }

            Console.WriteLine($"[headless] ScarlettServer {ServerUpdater.CurrentTag} ready on {_headlessApi.BoundPrefix} ({cfg.Visibility}, {cfg.TransportMode})");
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
