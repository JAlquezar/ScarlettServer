using ScarlettServer.Services.Import;
using System.Diagnostics;
using ScarlettServer.Services;
using ScarlettServer.Services.LoadTest;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Net.Simulation;
using ScarlettServer.Services.Testing;

namespace ScarlettServer.Headless;

/// <summary>Checks that need no game: clients over a simulated bad network, and load over real UDP.</summary>
internal static class TestTools
{
    public static async Task<int?> TryRunAsync(string[] args)
    {
        if (args.Contains("--entity-sim", StringComparer.OrdinalIgnoreCase)) return RunSimulation(args);
        if (args.Contains("--load-test", StringComparer.OrdinalIgnoreCase)) return await RunLoadAsync(args);
        if (args.Contains("--analyze", StringComparer.OrdinalIgnoreCase)) return RunAnalysis(args);
        if (args.Contains("--test-resource", StringComparer.OrdinalIgnoreCase)) return await RunResourceAsync(args);
        return null;
    }

    /// <summary>The tests of one resource, for its author and for the CI of its repository. The folders beside it are the resources that it may need.</summary>
    private static async Task<int> RunResourceAsync(string[] args)
    {
        I18n.Apply(Text(args, "--language") ?? "en");
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Text(args, "--test-resource") ?? "."));
        ResourceTestReport report = await ResourceTest.RunFolderAsync(folder);
        foreach ((_, string text) in ResourceTest.Lines(report)) Console.WriteLine(text);
        return report.Ok ? 0 : 1;
    }

    /// <summary>What of another server would work here, without starting anything.</summary>
    private static int RunAnalysis(string[] args)
    {
        I18n.Apply(Text(args, "--language") ?? "en");
        ImportAnalysis a = ServerImport.Analyze(Text(args, "--analyze") ?? ".");
        if (Text(args, "--report") is { } file) { File.WriteAllText(file, ImportReport.Write(a)); Console.WriteLine(ImportReport.Summary(a)); }
        else Console.WriteLine(ImportReport.Write(a));
        return 0;
    }

    private static int RunSimulation(string[] args)
    {
        int players = Math.Clamp(Number(args, "--entity-sim", 6), 2, 32);
        int seconds = Math.Clamp(Number(args, "--seconds", 60), 5, 3600);
        int seeds = Math.Clamp(Number(args, "--seeds", 1), 1, 10_000);
        EntityAuthorityMode mode = Mode(args, EntityAuthorityMode.All);
        var network = new ImpairedUdpProfile(Number(args, "--latency", 60), Number(args, "--jitter", 40), Number(args, "--loss", 5) / 100.0, 0.05, 0.03);
        int failed = 0;
        for (int seed = 1; seed <= seeds; seed++)
        {
            EntitySimReport r = EntitySimulator.RunRandomSession(players, seconds, mode, network, seed, scripted: Math.Clamp(Number(args, "--scripted", 0), 0, 64));
            Console.WriteLine($"seed={seed} {r}");
            foreach (string line in r.Problems.Concat(r.ReturnDetails)) Console.WriteLine("  " + line);
            if (!r.Ok || r.Returns > 0) failed++;
        }
        return failed == 0 ? 0 : 1;
    }

    private static async Task<int> RunLoadAsync(string[] args)
    {
        var options = new UdpLoadOptions(
            Math.Clamp(Number(args, "--load-test", 32), 2, 256), Math.Clamp(Number(args, "--seconds", 20), 3, 3600), Mode(args, EntityAuthorityMode.Vehicles),
            Spread: Text(args, "--layout") == "spread", Batching: Text(args, "--batch") == "on", Cipher: CipherOption.Normalize(Text(args, "--cipher")),
            StepMs: Math.Clamp(Number(args, "--step", 50), 10, 1000), FullSync: Text(args, "--fullsync") == "on", Scripts: Text(args, "--scripts") == "on",
            Walk: args.Contains("--walk", StringComparer.OrdinalIgnoreCase), Saving: Text(args, "--netsave") != "off", LossPercent: Math.Clamp(Number(args, "--loss", 0), 0, 50),
            JitterMs: Math.Clamp(Number(args, "--jitter", 0), 0, 500), LineKbytes: Math.Clamp(Number(args, "--line", 0), 0, 10_000));
        // What a server has from the start.
        if (args.Contains("--everything", StringComparer.OrdinalIgnoreCase))
            options = options with { Entities = EntityAuthorityMode.All, Batching = true, FullSync = true, Scripts = true };
        // Another build of the server, to compare both with the same players.
        string? otherServer = Text(args, "--server-exe");
        UdpLoadReport report = await UdpLoadTest.RunAsync(options, config => StartServer(config, otherServer));
        Console.WriteLine(report);
        return report.Ok ? 0 : 1;
    }

    private static Process StartServer(string configPath, string? executable)
    {
        string self = executable ?? Environment.ProcessPath ?? "dotnet";
        var info = new ProcessStartInfo(self) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ScarlettServer.Headless.dll"));
        // In a container these say how its own server is, and this is another one.
        foreach (string name in info.Environment.Keys.Where(k => k.StartsWith("SCARLETT_", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        info.ArgumentList.Add("--config");
        info.ArgumentList.Add(configPath);
        Process p = Process.Start(info) ?? throw new InvalidOperationException("The server process did not start.");
        p.OutputDataReceived += (_, _) => { }; // keeps its output from filling up
        p.BeginOutputReadLine();
        return p;
    }

    private static int Number(string[] args, string name, int fallback)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int value) ? value : fallback;
    }

    private static string? Text(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static EntityAuthorityMode Mode(string[] args, EntityAuthorityMode fallback)
    {
        int i = Array.FindIndex(args, a => a.Equals("--entities", StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length && EntityAuthorityOption.TryParse(args[i + 1], out EntityAuthorityMode mode) ? mode : fallback;
    }
}
