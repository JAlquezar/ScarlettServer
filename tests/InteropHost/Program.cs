using System.Diagnostics;
using ScarlettServer.Services;
using ScarlettServer.Tests;

// host bench ...: see ResourceBench.cs
// host story ...: see FrameworkStory.cs
// host <exe> <dir> <mode> world <players> <loss> <delay> <cars> <peds> [cmd | @seconds cmd]...
// host <exe> <dir> <mode> drive <seconds> [cmd]...
// <mode> "default" is a server as it comes, with everything on. The others start with only that mode of the registry, to look at one system at a time.
if (args[0] == "bench") return await ResourceBench.RunAsync(args[1..]);
if (args[0] == "story") return await FrameworkStory.RunAsync(args[1..]);
string exe = args[0], dir = args[1], mode = args[2];
bool world = args[3] == "world";
int count = world ? int.Parse(args[4]) : 1;
string[] rest = world ? args[9..] : args[5..];
bool everything = mode == "default";
bool scripts = everything || rest.Any(r => r.Contains("/clientscripts on", StringComparison.Ordinal));
await using var srv = new UdpTestServer(c =>
{
    c.MaxPlayers = 64;
    if (!everything) (c.EntityAuthority, c.FullSync, c.NetBatching, c.ClientScripts, c.LiveMenus, c.AntiCheat) = (mode, false, false, false, false, "off");
}, host =>
{
    if (!scripts) return;
    string from = Path.Combine(AppContext.BaseDirectory, "probe"), to = Path.Combine(host.Resources.DirectoryPath, "probe");
    Directory.CreateDirectory(to);
    foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    // An error of the server side of the resource must be seen.
    host.Log += line => { if (line.Contains("probe", StringComparison.Ordinal) && line.Contains("ERROR", StringComparison.Ordinal)) Console.WriteLine($"PROBLEM {line}"); };
});
if (Environment.GetEnvironmentVariable("SCARLETT_SERVER_LOG") is not null)
{
    srv.Relay.Line += Console.WriteLine;
    srv.Host.Log += Console.WriteLine;
}
var tokens = new List<string>();
for (int i = 0; i < count; i++)
{
    string id = $"native{i}";
    Directory.CreateDirectory(Path.Combine(dir, id));
    tokens.Add($"{id}:{await srv.JoinAsync(id, id)}");
    File.WriteAllText(Path.Combine(dir, id, "scarlett_session.key"), JoinHelper.Hex(JoinHelper.SessionSeedOf(id)));
}
string at = $"127.0.0.1:{srv.Config.RelayPort}";
string[] run = world ? [dir, at, args[5], args[6], args[7], args[8], .. tokens]
    : [Path.Combine(dir, "native0"), at, "native0", tokens[0][8..], args[4], "drive"];
foreach (string r in rest)
{
    int wait = r.StartsWith('@') ? int.Parse(r[1..r.IndexOf(' ')]) : 0;
    string cmd = wait > 0 ? r[(r.IndexOf(' ') + 1)..] : r;
    if (wait == 0) ConsoleCommandProcessor.TryExecute(cmd, srv.Host, srv.Config);
    else _ = Task.Run(async () => { await Task.Delay(wait * 1000); ConsoleCommandProcessor.TryExecute(cmd, srv.Host, srv.Config); Console.WriteLine($"SERVER {wait}s {cmd}"); });
}
// The cipher that the clients should end with, after the last change.
string cipher = rest.LastOrDefault(r => r.Contains("/cipher ", StringComparison.Ordinal))?.Split(' ')[^1] ?? "chacha";
using var p = Process.Start(new ProcessStartInfo(exe, run) { UseShellExecute = false, Environment =
{
    ["SCARLETT_CIPHER"] = cipher, ["SCARLETT_API"] = $"http://localhost:{srv.Config.InfoPort}",
    ["SCARLETT_SCRIPTS"] = !scripts ? "" : rest.Any(r => r.Contains("/clientscripts off", StringComparison.Ordinal)) ? "gap" : "on",
} })!;
await p.WaitForExitAsync();
Console.WriteLine($"SERVER entities={srv.Relay.Entities.Count} exit={p.ExitCode}");
if (Environment.GetEnvironmentVariable("SCARLETT_LOGS") is { Length: > 0 } keep)
{
    // One folder for each run, with the names that the exported ones have.
    string to = Path.Combine(keep, $"{Path.GetFileNameWithoutExtension(exe)}-{mode}-{Path.GetFileName(dir)}");
    srv.Host.WorldLog.Close();
    var files = Enumerable.Range(0, count).Select(i => ($"native{i}", Path.Combine(dir, $"native{i}", "scarlett_world.jsonl"))).Append(("server", srv.Host.WorldLog.CurrentFile ?? ""));
    foreach ((string who, string from) in files.Where(f => File.Exists(f.Item2)))
    {
        Directory.CreateDirectory(Path.Combine(to, who));
        File.Copy(from, Path.Combine(to, who, Path.GetFileName(from)), overwrite: true);
    }
}
return p.ExitCode;
