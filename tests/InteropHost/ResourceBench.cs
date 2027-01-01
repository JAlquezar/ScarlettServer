using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer.Services;

namespace ScarlettServer.Tests;

/// <summary>
/// Starts the resources of others with a real server and the real client of the plugin, in an invented world, and writes down what
/// happens. Each one runs alone with what it depends on, and then all those of a folder run together, as in a server.
/// Nothing of theirs stays: they are copied to a temporary folder, the web is off, and their scripts have no files nor programs.
/// host bench &lt;client.exe&gt; &lt;temporary folder&gt; &lt;result.json&gt; &lt;fivem|gta6|auto&gt;=&lt;folder of resources&gt;...
/// </summary>
internal static partial class ResourceBench
{
    private const int AtOnce = 10;

    private sealed record Problem(string Side, string Resource, string Text, int Times);
    private sealed record Outcome(string Set, string Name, string Kind, bool Server, bool? Client, bool Entered, string Refusal, int Pages, int Commands, IReadOnlyList<Problem> Problems);

    [GeneratedRegex(@"dependenc(?:y|ies)\s*\(?\s*(\{[^}]*\}|'[^']*'|""[^""]*"")")]
    private static partial Regex DependencyLine();
    [GeneratedRegex(@"\bprovides?\b\s*\(?\s*(\{[^}]*\}|'[^']*'|""[^""]*"")")]
    private static partial Regex ProvideLine();
    [GeneratedRegex(@"'([^']+)'|""([^""]+)""")]
    private static partial Regex Quoted();
    [GeneratedRegex(@"\[(?:ERROR|WARN)\]\s*\[script:([^\]]+)\]\s*(.*)", RegexOptions.Singleline)]
    private static partial Regex ServerLine();

    public static async Task<int> RunAsync(string[] args)
    {
        I18n.Apply("en");
        string exe = args[0], temp = args[1], result = args[2];
        string only = Environment.GetEnvironmentVariable("SCARLETT_BENCH_ONLY") ?? "";
        var jobs = new List<Func<Task<IEnumerable<Outcome>>>>();
        foreach (string set in args[3..])
        {
            string dialect = set[..set.IndexOf('=')], root = set[(set.IndexOf('=') + 1)..];
            Dictionary<string, string> all = Directory.GetDirectories(root).ToDictionary(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
            foreach (string name in all.Keys.Where(n => only.Length == 0 || only.Split(',').Contains(n)))
                jobs.Add(() => TryAsync(exe, temp, Path.GetFileName(root), dialect, [name], With(name, all), all));
            if (only.Length == 0) jobs.Add(() => TryAsync(exe, temp, Path.GetFileName(root) + " (todos)", dialect, [.. all.Keys], [.. all.Keys], all));
        }
        var found = new ConcurrentBag<Outcome>();
        await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = AtOnce }, async (job, _) => { foreach (Outcome o in await job()) found.Add(o); });
        Outcome[] sorted = [.. found.OrderBy(o => o.Set, StringComparer.Ordinal).ThenBy(o => o.Name, StringComparer.Ordinal)];
        await File.WriteAllTextAsync(result, JsonSerializer.Serialize(sorted, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        foreach (Outcome o in sorted)
        {
            Console.WriteLine($"{(o.Server && o.Client != false && (o.Entered || o.Refusal.Length > 0) ? "OK  " : "FAIL")} {o.Set}/{o.Name} server={o.Server} client={o.Client?.ToString() ?? "-"} entered={o.Entered}{(o.Refusal.Length > 0 ? $" refused='{o.Refusal}'" : "")} pages={o.Pages} commands={o.Commands} problems={o.Problems.Count}");
            foreach (Problem p in o.Problems) Console.WriteLine($"       {p.Side} [{p.Resource}] x{p.Times} {p.Text}");
        }
        return 0;
    }

    /// <summary>The resource and what it says that it needs, if it is there, by its name or by one that it provides. What is not there may come with the server.</summary>
    private static List<string> With(string name, Dictionary<string, string> all)
    {
        var list = new List<string> { name };
        for (int i = 0; i < list.Count; i++)
            foreach (string need in Written(all[list[i]], DependencyLine()))
                if ((all.ContainsKey(need) ? need : all.Keys.FirstOrDefault(other => Written(all[other], ProvideLine()).Contains(need, StringComparer.OrdinalIgnoreCase))) is { } found
                    && !list.Contains(found, StringComparer.OrdinalIgnoreCase)) list.Add(found);
        return list;
    }

    private static IEnumerable<string> Written(string folder, Regex line)
    {
        string manifest = Path.Combine(folder, "fxmanifest.lua");
        return !File.Exists(manifest) ? [] : line.Matches(File.ReadAllText(manifest)).SelectMany(m => Quoted().Matches(m.Groups[1].Value)).Select(m => m.Groups[1].Value + m.Groups[2].Value);
    }

    private static async Task<IEnumerable<Outcome>> TryAsync(string exe, string temp, string set, string dialect, string[] names, List<string> needed, Dictionary<string, string> all)
    {
        bool together = names.Length > 1;
        var said = new ConcurrentQueue<string>();
        string dir = Path.Combine(temp, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        await using var srv = new UdpTestServer(c =>
        {
            c.MaxPlayers = 8;
            c.BaseResources = "";
            c.ResourceWeb = false;
            if (dialect != "auto") c.Dialects = "*=" + dialect;
        }, host =>
        {
            host.Log += said.Enqueue;
            foreach (string n in needed) Copy(all[n], Path.Combine(host.Resources.DirectoryPath, n));
        });
        bool Runs(string n) => srv.Host.Resources.IsRunning(n.ToLowerInvariant());
        for (int i = 0; i < 150 && !names.All(Runs); i++) await Task.Delay(100);
        await Task.Delay(1500);
        bool[] began = [.. names.Select(Runs)];

        await File.WriteAllTextAsync(Path.Combine(dir, "scarlett_session.key"), JoinHelper.Hex(JoinHelper.SessionSeedOf("bench")));
        // Some resources are there to refuse people. It is written down, and in a server with others the rest goes on without it.
        string? token = null;
        string refusal = "";
        string[] doors = [.. names.Where(n => Directory.EnumerateFiles(all[n], "*.lua", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("playerConnecting", StringComparison.Ordinal)))];
        foreach (string? without in doors.Prepend(null))
        {
            if (without is not null) ConsoleCommandProcessor.TryExecute($"/resource stop {without.ToLowerInvariant()}", srv.Host, srv.Config);
            using HttpResponseMessage answer = await srv.Http.JoinAsync(new { playerId = "bench", playerName = "Bench" });
            using JsonDocument doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
            if (answer.IsSuccessStatusCode) { token = doc.RootElement.GetProperty("sessionToken").GetString(); refusal += without is null ? "" : $" ({without})"; }
            else if (doc.RootElement.GetProperty("message").GetString() is { } why && !refusal.Contains(why, StringComparison.Ordinal)) refusal += (refusal.Length > 0 ? " / " : "") + why;
            if (token is not null || !together) break;
        }
        foreach (string n in doors.Where(n => !Runs(n) && !refusal.EndsWith($"({n})", StringComparison.Ordinal)))
            ConsoleCommandProcessor.TryExecute($"/resource start {n.ToLowerInvariant()}", srv.Host, srv.Config);
        if (token is null)
            return names.Select(n => new Outcome(set, n, KindOf(all[n]), Runs(n), null, false, refusal, 0, 0, [.. Problems(said, [])]));
        var heard = new List<string>();
        using (var p = Process.Start(new ProcessStartInfo(exe, [dir, $"127.0.0.1:{srv.Config.RelayPort}", "bench", token, together ? "30" : "14"])
        {
            UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8,
            Environment = { ["SCARLETT_API"] = $"http://localhost:{srv.Config.InfoPort}" },
        })!)
        {
            // The commands of the server too, as its owner writes them in the console.
            Task owner = Task.Run(async () =>
            {
                await Task.Delay(together ? 15000 : 7000);
                foreach (string n in needed.Where(Runs).ToArray())
                    foreach (string command in CommandsOf(all[n])) { ConsoleCommandProcessor.TryExecute("/" + command, srv.Host, srv.Config); await Task.Delay(30); }
            });
            while (await p.StandardOutput.ReadLineAsync() is { } line) heard.Add(line);
            await p.WaitForExitAsync();
            await owner;
        }
        await Task.Delay(600);
        // The one that the bench itself turned off to let the player in does not count as stopped.
        bool[] ran = [.. names.Select((n, i) => began[i] && (Runs(n) || refusal.EndsWith($"({n})", StringComparison.Ordinal)))];
        foreach (string n in needed) ConsoleCommandProcessor.TryExecute($"/resource stop {n.ToLowerInvariant()}", srv.Host, srv.Config);
        await Task.Delay(600);
        if (Environment.GetEnvironmentVariable("SCARLETT_BENCH_LOG") is { } log)
            await File.WriteAllLinesAsync(Path.Combine(log, $"{set}-{(together ? "all" : names[0])}.log"), said.Concat(heard));

        List<Problem> problems = [.. Problems(said, heard)];
        return names.Select((n, i) => new Outcome(set, n, KindOf(all[n]), ran[i],
            HasClient(all[n]) ? heard.Contains("RUNS " + n.ToLowerInvariant()) : null, heard.Contains("ENTERED"), refusal,
            heard.Count(l => l.StartsWith($"PAGE {n.ToLowerInvariant()} ", StringComparison.Ordinal)), heard.Count(l => l.StartsWith("COMMAND ", StringComparison.Ordinal)),
            together ? [.. problems.Where(p => p.Resource == "bench" || p.Resource.Equals(n, StringComparison.OrdinalIgnoreCase))] : problems));
    }

    private static IEnumerable<Problem> Problems(IEnumerable<string> server, IEnumerable<string> client)
    {
        var lines = new List<(string Side, string Resource, string Text)>();
        foreach (string l in server)
            if (ServerLine().Match(l) is { Success: true } m) lines.Add(("servidor", m.Groups[1].Value, m.Groups[2].Value));
        foreach (string l in client)
            if (l.StartsWith("PROBLEM ", StringComparison.Ordinal) && l.IndexOf(' ', 8) is > 0 and var at) lines.Add(("cliente", l[8..at], l[(at + 1)..]));
        return lines.GroupBy(l => l).Select(g => new Problem(g.Key.Side, g.Key.Resource, g.Key.Text.Length > 400 ? g.Key.Text[..400] : g.Key.Text, g.Count()));
    }

    [GeneratedRegex(@"RegisterCommand\s*\(\s*['""]([\w+-]+)['""]")]
    private static partial Regex CommandLine();
    private static IEnumerable<string> CommandsOf(string folder) => Directory.EnumerateFiles(folder, "*.lua", SearchOption.AllDirectories)
        .Where(f => f.Contains("server", StringComparison.OrdinalIgnoreCase) || f.Contains("sv", StringComparison.OrdinalIgnoreCase))
        .SelectMany(f => CommandLine().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).Distinct();

    private static bool HasClient(string folder) => File.Exists(Path.Combine(folder, "fxmanifest.lua"))
        && ClientLine().IsMatch(File.ReadAllText(Path.Combine(folder, "fxmanifest.lua")));
    [GeneratedRegex(@"^[^-\n]*\b(client|shared)_scripts?\s*[({'""]", RegexOptions.Multiline)]
    private static partial Regex ClientLine();

    /// <summary>What the catalogue of VI-MP calls it: a "page" or a "theme" is for the client of VI-MP itself, and has no scripts.</summary>
    private static string KindOf(string folder)
    {
        string about = Path.Combine(folder, "vimp-resource.json");
        if (File.Exists(Path.Combine(folder, "fxmanifest.lua")) || !File.Exists(about)) return "resource";
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(about));
        return doc.RootElement.TryGetProperty("kind", out JsonElement k) ? k.GetString() ?? "resource" : "resource";
    }

    private static void Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
