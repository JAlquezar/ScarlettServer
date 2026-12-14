using System.IO;
using System.Windows;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class App : Application
{
    private HeadlessServerHost? _headlessHost;

    private void OnStartup(object sender, StartupEventArgs e)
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

        if (opts.CheckUpdateOnly || opts.AutoUpdate)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RunHeadlessUpdater(e.Args, opts);
            return;
        }

        if (headless)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartHeadless(opts);
            return;
        }

        ServerConfig startupCfg = ServerConfigStore.Load(configPath);
        string? extraLocales = configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(configPath), "locales");
        I18n.Apply(startupCfg.Language, extraLocales);

        var win = new MainWindow(configPath, opts.ProfileName, opts.ForceTour);
        MainWindow = win;
        win.Show();
    }

    private void StartHeadless(HeadlessLaunchOptions opts)
    {
        Console.CancelKeyPress += (_, args) =>
        {
            args.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => Shutdown()));
        };

        try
        {
            _headlessHost = new HeadlessServerHost(opts);
            _headlessHost.Start(opts.WithBot, Console.WriteLine);
            Console.WriteLine($"[headless] ScarlettServer {ServerUpdater.CurrentTag} ready on {_headlessHost.ApiHost.BoundPrefix} ({_headlessHost.Config.Visibility}, {_headlessHost.Config.TransportMode})");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[headless] failed to start: {ex.Message}");
            Shutdown(1);
        }
    }

    private void RunHeadlessUpdater(string[] args, HeadlessLaunchOptions opts)
    {
        try
        {
            ServerConfig cfg = ServerConfigStore.Load(opts.ConfigPath);
            using var metaCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            HostReleaseInfo? release = ServerUpdater.CheckLatestAsync(cfg.MasterServerUrl, metaCts.Token).GetAwaiter().GetResult();

            if (release is null || !release.IsNewer)
            {
                Console.WriteLine($"[updater] ScarlettServer {ServerUpdater.CurrentTag} is up to date.");
                Shutdown(0);
                return;
            }

            Console.WriteLine($"[updater] Update available: {release.Tag} (current {ServerUpdater.CurrentTag}).");
            if (opts.CheckUpdateOnly && !opts.AutoUpdate)
            {
                Shutdown(0);
                return;
            }

            var log = new Progress<string>(Console.WriteLine);
            string updatedExe = ServerUpdater.DownloadAndApplyAsync(release, log, progress: null, CancellationToken.None).GetAwaiter().GetResult();
            ServerUpdater.LaunchUpdatedProcess(updatedExe, Environment.ProcessId, args);
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[updater] failed: {ex.Message}");
            Shutdown(1);
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        _headlessHost?.Dispose();
    }
}
