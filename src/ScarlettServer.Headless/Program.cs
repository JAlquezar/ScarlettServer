using System.Runtime.InteropServices;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Ports;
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

        if (opts.CheckUpdateOnly)
        {
            ServerConfig cfg = ServerConfigStore.Load(opts.ConfigPath);
            I18n.Apply(cfg.Language);
            return (await ServerUpdater.CheckFromConsoleAsync(cfg.MasterServerUrl)).Code;
        }

        if (opts.CheckConfigOnly)
        {
            string file = Path.GetFullPath(HeadlessServerHost.ResolveConfigPath(opts) ?? ServerConfigStore.DefaultPath);
            (List<string> problems, List<string> notes) = ServerConfigCheck.OfFile(file);
            Console.WriteLine($"CONFIG_CHECK ok={problems.Count == 0} problems={problems.Count} file={file}");
            foreach (string problem in problems) Console.WriteLine($"[Error] {problem}");
            foreach (string note in notes) Console.WriteLine($"[Note] {note}");
            return problems.Count == 0 ? 0 : 1;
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

        if (opts.Mcp) return await Services.Mcp.DevServer.RunAsync(opts, opts.StartServer, NetworkWay.OfThisComputer);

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
        using var closing = new CancellationTokenSource();
        int ending = 0;
        host.MustEnd += code => { ending = code; stopSignal.Set(); };

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stopSignal.Set();
        };

        using PosixSignalRegistration? sigTerm = TryRegisterSignal(PosixSignal.SIGTERM, stopSignal);
        using PosixSignalRegistration? sigInt = TryRegisterSignal(PosixSignal.SIGINT, stopSignal);

        try
        {
            ConsoleLineEditor? editor = CreateEditor(host);
            Action<string> print = editor is null ? Console.WriteLine : editor.Print;
            host.ApiHost.Ports.Ways = NetworkWay.OfThisComputer;
            host.Start(opts.WithBot, print);
            I18n.Apply(host.Config.Language);
            print($"[headless] ScarlettServer v{ServerApiHost.CurrentServerVersion} ready on {host.ApiHost.BoundPrefix} ({host.Config.Visibility}, {host.Config.TransportMode}, storage={host.ApiHost.Storage.BackendName})");

            _ = host.WatchUpdatesAsync(print, closing.Token);

            if (!Console.IsInputRedirected)
            {
                _ = Task.Run(() => RunConsoleInputLoop(host, stopSignal, editor));
            }

            stopSignal.Wait();
            closing.Cancel();
            Console.WriteLine("[headless] Shutting down cleanly...");
            await host.ApiHost.Ports.CloseAsync();
            return ending;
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

    /// <summary>Completion needs a real terminal. Without one, the lines are read as they come.</summary>
    private static ConsoleLineEditor? CreateEditor(HeadlessServerHost host)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected || TerminalWidth() < 40) return null;
        return new ConsoleLineEditor(ConsoleSources.From(host.ApiHost), TerminalWidth, WriteInColor);
    }

    private static int TerminalWidth()
    {
        try { return Console.WindowWidth; }
        catch (IOException) { return 0; }
        catch (PlatformNotSupportedException) { return 0; }
    }

    private static void WriteInColor(string text, ConsoleColor? color)
    {
        if (color is { } c) Console.ForegroundColor = c;
        Console.Write(text);
        if (color is not null) Console.ResetColor();
    }

    private static string? ReadLine(ConsoleLineEditor? editor)
    {
        if (editor is null) return Console.ReadLine();
        while (true)
        {
            if (editor.Press(Console.ReadKey(intercept: true)) is { } line) return line;
        }
    }

    private static void RunConsoleInputLoop(HeadlessServerHost host, ManualResetEventSlim gate, ConsoleLineEditor? editor)
    {
        editor?.Start();
        while (!gate.IsSet)
        {
            string? line;
            try { line = ReadLine(editor); }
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

            if (!ConsoleCommandProcessor.TryExecute(trimmed, host.ApiHost, host.Config, host.ConfigPath) && trimmed.Length > 0)
                host.ApiHost.EmitLog("WARN", "cmd", "An order starts with /: type /help.");
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("ScarlettServer.Headless — Multiplatform Dedicated Server (.NET 8)");
        Console.WriteLine("Options: --config <path> --profile <name> --mode <freeroam|roleplay|deathmatch|race> --preset <freeroam|rp-starter|sandbox>");
        Console.WriteLine("         --http-port <port> --udp-port <port> --admin-key <key>");
        Console.WriteLine("         --rcon-port <port> --rcon-password <pwd> --public-host <host>");
        Console.WriteLine("         --server-name <name> --with-bot --stress-test [N] --validate-resources [dir] --version --help");
        Console.WriteLine("Check:   --check-config [file]   (says what is wrong in server-config.json, and answers 0 or 1; it starts and writes nothing)");
        Console.WriteLine("Updates: --check-update   (says if there is a new version; it installs nothing)");
        Console.WriteLine("Import:  --analyze <folder of a FiveM or VI-MP server> [--report <file.md>] [--language en|es]   (reads it, runs nothing)");
        Console.WriteLine("Authors: --test-resource <folder of a resource> [--language en|es]   (the same as /resource test, and answers 0 or 1)");
        Console.WriteLine("Assistants: --mcp [--start-server] [--profile <name>]   (the Model Context Protocol, for Claude and others: the console, the log and the guides)");
        Console.WriteLine("Tests:   --entity-sim [players] --seeds <n> --seconds <n> --loss <%> --latency <ms> --entities <off|vehicles|traffic|all> --scripted <n>");
        Console.WriteLine("         --load-test [clients] --seconds <n> --entities <...>   (real UDP against a server in another process)");
    }
}
