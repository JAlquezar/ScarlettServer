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

        if (headless)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartHeadless(opts);
            return;
        }

        ServerConfig startupCfg = ServerConfigStore.Load(configPath);
        string? extraLocales = configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(configPath), "locales");
        I18n.Apply(startupCfg.Language, extraLocales);

        var win = new MainWindow(configPath, opts.ProfileName);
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

    private void OnExit(object sender, ExitEventArgs e)
    {
        _headlessHost?.Dispose();
    }
}
