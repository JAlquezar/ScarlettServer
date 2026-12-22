using System.Runtime.InteropServices;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;

namespace ScarlettServer.Headless;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (await TestTools.TryRunAsync(args) is { } code) return code;

        HeadlessLaunchOptions opts = HeadlessServerHost.ParseArgs(args);

        if (opts.ShowVersionOnly)
        {
            Console.WriteLine($"ScarlettServer.Headless v{ServerApiHost.CurrentServerVersion} (protocol v{ServerApiHost.CurrentProtocolVersion}, .NET {Environment.Version})");
            return 0;
        }

        if (opts.ShowHelpOnly)
        {
            PrintHelp();
            return 0;
        }

        if (opts.ValidateResourcesOnly)
        {
            string resDir = !string.IsNullOrWhiteSpace(opts.ValidateResourcesDir)
                ? opts.ValidateResourcesDir
                : ServerConfigStore.ResourcesDirectory(opts.ConfigPath);
            ResourceValidationReport rep = ResourceConflictDetector.ValidateDirectory(resDir);
            Console.WriteLine($"RESOURCES_VALIDATE ok={rep.Ok} count={rep.ResourceCount} issues={rep.Issues.Count}");
            foreach (ResourceIssue issue in rep.Issues)
                Console.WriteLine($"[{issue.Severity}] {issue.ResourceId} ({issue.Code}): {issue.Message}");
            return rep.Ok ? 0 : 1;
        }

        if (opts.StressTestOnly)
        {
            var rep = Snet2LoadTestHarness.RunStress(opts.StressClients);
            Console.WriteLine($"SNET2_STRESS clients={rep.ClientCount} hs={rep.HandshakesOk} sent={rep.EncryptedPacketsSent} delivered={rep.EncryptedPacketsDelivered} relayed={rep.MovementsRelayed} received={rep.MovementsDelivered} back={rep.MaxBackwardStepMeters:0.00}m jump={rep.MaxJumpMeters:0.00}m rb={rep.RubberBandViolations}");
            return rep.HandshakesOk == rep.ClientCount && rep.RubberBandViolations == 0 ? 0 : 1;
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

        using var host = new HeadlessServerHost(opts);
        using var stopSignal = new ManualResetEventSlim(false);

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stopSignal.Set();
        };

        using PosixSignalRegistration? sigTerm = TryRegisterSignal(PosixSignal.SIGTERM, stopSignal);
        using PosixSignalRegistration? sigInt = TryRegisterSignal(PosixSignal.SIGINT, stopSignal);

        try
        {
            host.Start(opts.WithBot, Console.WriteLine);
            Console.WriteLine($"[headless] ScarlettServer v{ServerApiHost.CurrentServerVersion} ready on {host.ApiHost.BoundPrefix} ({host.Config.Visibility}, {host.Config.TransportMode}, storage={host.ApiHost.Storage.BackendName})");

            if (!Console.IsInputRedirected)
            {
                _ = Task.Run(() => RunConsoleInputLoop(host, stopSignal));
            }

            stopSignal.Wait();
            Console.WriteLine("[headless] Shutting down cleanly...");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[headless] Failed to start: {ex.Message}");
            return 1;
        }
    }

    private static PosixSignalRegistration? TryRegisterSignal(PosixSignal signal, ManualResetEventSlim gate)
    {
        try
        {
            return PosixSignalRegistration.Create(signal, ctx =>
            {
                ctx.Cancel = true;
                gate.Set();
            });
        }
        catch
        {
            return null;
        }
    }

    private static void RunConsoleInputLoop(HeadlessServerHost host, ManualResetEventSlim gate)
    {
        while (!gate.IsSet)
        {
            string? line;
            try { line = Console.ReadLine(); }
            catch { break; }
            if (line is null) break;

            string trimmed = line.Trim();
            if (trimmed.Equals("/stop", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("/quit", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("/exit", StringComparison.OrdinalIgnoreCase))
            {
                gate.Set();
                break;
            }

            if (trimmed.StartsWith('/'))
                ConsoleCommandProcessor.TryExecute(trimmed, host.ApiHost, host.Config, host.ConfigPath);
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("ScarlettServer.Headless — Multiplatform Dedicated Server (.NET 8)");
        Console.WriteLine("Options: --config <path> --profile <name> --preset <freeroam|rp-starter|sandbox>");
        Console.WriteLine("         --http-port <port> --udp-port <port> --admin-key <key>");
        Console.WriteLine("         --rcon-port <port> --rcon-password <pwd> --public-host <host>");
        Console.WriteLine("         --server-name <name> --with-bot --stress-test [N] --validate-resources [dir] --version --help");
        Console.WriteLine("Tests:   --entity-sim [players] --seeds <n> --seconds <n> --loss <%> --latency <ms> --entities <off|vehicles|traffic|all>");
        Console.WriteLine("         --load-test [clients] --seconds <n> --entities <...>   (real UDP against a server in another process)");
    }
}
