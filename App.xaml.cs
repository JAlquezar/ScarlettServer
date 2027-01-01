using System.ComponentModel;
using System.IO;
using System.Windows;
using ScarlettServer.Services;
using ScarlettServer.Services.Ports;

namespace ScarlettServer;

public partial class App : Application
{
    private readonly CancellationTokenSource _closing = new();
    private HeadlessServerHost? _headlessHost;

    private async void OnStartup(object sender, StartupEventArgs e)
    {
        I18n.OnResourcesApplied = WpfLocalizationBridge.ApplyToApplication;
        bool headless = e.Args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase));
        HeadlessLaunchOptions opts = HeadlessServerHost.ParseArgs(e.Args);

        if (opts.StressTestOnly)
        {
            var rep = Services.Net.Snet2LoadTestHarness.RunStress(opts.StressClients);
            Console.WriteLine($"SNET2_STRESS clients={rep.ClientCount} hs={rep.HandshakesOk} back={rep.MaxBackwardStepMeters:0.00}m jump={rep.MaxJumpMeters:0.00}m rb={rep.RubberBandViolations}");
            Environment.Exit(rep.HandshakesOk == rep.ClientCount && rep.RubberBandViolations == 0 ? 0 : 1);
            return;
        }

        if (opts.Mcp)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(await Task.Run(() => Services.Mcp.DevServer.RunAsync(opts, opts.StartServer, Services.Ports.NetworkWay.OfThisComputer)));
            return;
        }

        if (opts.WaitPid > 0)
        {
            try
            {
                using var prev = System.Diagnostics.Process.GetProcessById(opts.WaitPid);
                prev.WaitForExit(10_000);
            }
            catch { /* already exited */ }
        }
        ServerUpdater.CleanupOldFiles();

        string? configPath = opts.ConfigPath;
        if (string.IsNullOrWhiteSpace(configPath) && !string.IsNullOrWhiteSpace(opts.ProfileName))
            configPath = DeploymentTools.ResolveProfileConfigPath(opts.ProfileName);

        // Between one window and the next there is none, and that must not end the program.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (opts.CheckUpdateOnly || opts.AutoUpdate)
        {
            Shutdown(await RunHeadlessUpdaterAsync(e.Args, opts, configPath));
            return;
        }

        if (headless)
        {
            StartHeadless(opts);
            return;
        }

        ServerConfig startupCfg = ServerConfigStore.Load(configPath);
        string? extraLocales = configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(configPath), "locales");
        I18n.Apply(startupCfg.Language, extraLocales);

        StartupUpdateResult? update = null;
        if (StartupUpdateFlow.ShouldRun(startupCfg.AutoCheckUpdates, opts.WaitPid))
        {
            update = await StartupUpdateWindow.RunAsync(ServerUpdater.StartupFlow(startupCfg.MasterServerUrl));
            if (update.Outcome == StartupUpdateOutcome.Restart)
            {
                try
                {
                    ServerUpdater.LaunchUpdatedProcess(update.ExePath, Environment.ProcessId, e.Args);
                    Shutdown(0);
                    return;
                }
                catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
                {
                    update = update with { Outcome = StartupUpdateOutcome.Failed, Detail = ex.Message };
                }
            }
        }

        var win = new MainWindow(configPath, opts.ProfileName, opts.ForceTour, opts.StartServer);
        MainWindow = win;
        win.Show();
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        win.TellStartupUpdate(update, justUpdated: opts.WaitPid > 0);
    }

    private void StartHeadless(HeadlessLaunchOptions opts)
    {
        Console.CancelKeyPress += (_, args) =>
        {
            args.Cancel = true;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (_headlessHost is { } host) await host.ApiHost.Ports.CloseAsync();
                Shutdown();
            }));
        };

        try
        {
            _headlessHost = new HeadlessServerHost(opts);
            I18n.Apply(_headlessHost.Config.Language);
            _headlessHost.ApiHost.Ports.Ways = NetworkWay.OfThisComputer;
            _headlessHost.MustEnd += code => Dispatcher.BeginInvoke(new Action(async () =>
            {
                await _headlessHost.ApiHost.Ports.CloseAsync();
                Shutdown(code);
            }));
            _headlessHost.Start(opts.WithBot, Console.WriteLine);
            Console.WriteLine($"[headless] ScarlettServer {ServerUpdater.CurrentTag} ready on {_headlessHost.ApiHost.BoundPrefix} ({_headlessHost.Config.Visibility}, {_headlessHost.Config.TransportMode})");
            _ = _headlessHost.WatchUpdatesAsync(Console.WriteLine, _closing.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[headless] failed to start: {ex.Message}");
            Shutdown(1);
        }
    }

    private static async Task<int> RunHeadlessUpdaterAsync(string[] args, HeadlessLaunchOptions opts, string? configPath)
    {
        try
        {
            ServerConfig cfg = ServerConfigStore.Load(configPath);
            I18n.Apply(cfg.Language);
            (int code, HostReleaseInfo? release) = await ServerUpdater.CheckFromConsoleAsync(cfg.MasterServerUrl);
            if (release is null || !opts.AutoUpdate)
                return code;

            string updatedExe = await ServerUpdater.DownloadAndApplyAsync(release, new Progress<string>(Console.WriteLine));
            ServerUpdater.LaunchUpdatedProcess(updatedExe, Environment.ProcessId, args);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[updater] failed: {ex.Message}");
            return 1;
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _closing.Cancel();
        _headlessHost?.Dispose();
    }
}
