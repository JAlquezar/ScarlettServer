using System.IO;
using System.Text.RegularExpressions;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>docs/RESOURCES.md and docs/RECURSOS.md: what they teach has to work.</summary>
public sealed class GuideTests
{
    private static string Docs => Path.Combine(OfficialScript.Repo, "docs");
    private static string Read(string name) => File.ReadAllText(Path.Combine(Docs, name)).Replace("\r\n", "\n");
    private static string[] Blocks(string guide) => [.. Regex.Matches(guide, "```(\\w*)\n(.*?)\n```", RegexOptions.Singleline).Select(m => m.Groups[2].Value)];
    private static Dictionary<string, string> Files(string guide) => Blocks(guide)
        .Select(b => (Code: b, Path: Regex.Match(b, @"\A(?:--|<!--) (my-gift/[\w./]+)")))
        .Where(b => b.Path.Success).ToDictionary(b => b.Path.Groups[1].Value, b => b.Code);

    [Fact]
    public void TheTwoLanguages_HaveTheSameCodeAndTheSameParts()
    {
        string en = Read("RESOURCES.md"), es = Read("RECURSOS.md");
        Assert.Equal(Blocks(en), Blocks(es));
        Assert.Equal(Regex.Count(en, "^##? ", RegexOptions.Multiline), Regex.Count(es, "^##? ", RegexOptions.Multiline));
        Assert.Equal(Regex.Count(en, "^\\|", RegexOptions.Multiline), Regex.Count(es, "^\\|", RegexOptions.Multiline));
        foreach (string guide in new[] { en, es })
            foreach (Match link in Regex.Matches(guide, @"\]\((?!https?:)([^)#]+)\)"))
                Assert.True(Path.Exists(Path.Combine(Docs, link.Groups[1].Value)), link.Value);
    }

    [Fact]
    public async Task EveryFunctionThatItNames_Exists()
    {
        await using var running = new UdpTestServer(null, _ => { });
        static HashSet<string> List(string side) => [.. Read($"compat/functions-{side}.txt").Split('\n', ' ')];
        HashSet<string> server = List("server"), client = List("client");
        server.UnionWith(running.Host.ScriptWorld!.FunctionNames.Where(n => n.StartsWith("Scarlett", StringComparison.Ordinal)));  // the list only has what other platforms also have
        string guide = Read("RESOURCES.md");
        int seen = 0;
        foreach (Match row in Regex.Matches(guide, @"^\| [^|]+ \| ([^|]+) \| (Both|Server|Player)", RegexOptions.Multiline))
            foreach (Match name in Regex.Matches(row.Groups[1].Value, "`([A-Za-z]+)[(`]"))
            {
                string f = name.Groups[1].Value;
                if (f == "true") continue;
                seen++;
                bool there = row.Groups[2].Value switch { "Server" => server.Contains(f), "Player" => client.Contains(f), _ => server.Contains(f) || client.Contains(f) };
                Assert.True(there, $"{f} does not exist in: {row.Groups[2].Value}");
            }
        Assert.True(seen > 30, $"only {seen} were read");
        // And the ones that the examples call.
        foreach ((string path, string code) in Files(guide).Where(f => f.Key.EndsWith("server.lua") || f.Key.EndsWith("client.lua")))
            foreach (Match call in Regex.Matches(code, @"(?<![\w.:'])([A-Z][A-Za-z]+)\("))
                Assert.True((path.EndsWith("server.lua") ? server : client).Contains(call.Groups[1].Value), $"{path}: {call.Groups[1].Value}");
    }

    [Fact]
    public async Task TheGift_Works_AndSavingAFileStartsItAgain()
    {
        var log = new List<string>();
        bool Said(string text, int times = 1) { lock (log) return log.Count(l => l.Contains(text)) >= times; }
        await using var server = new UdpTestServer(null, host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            foreach ((string path, string code) in Files(Read("RESOURCES.md")))
            {
                string to = Path.Combine(host.Resources.DirectoryPath, path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.WriteAllText(to, code);
            }
        });
        ScriptClient a = await ScriptClient.EnterAsync(server, "a", "Ana");
        long Money() => server.Host.Players.GetById("a")!.Stats is var m ? m.Money + m.Bank : 0;
        string? Told() => a.Of(ScriptMessageKind.Event).LastOrDefault(m => m.Name == "my-gift:say") is { } m ? OfficialScript.Words(m.Data) : null;

        long before = Money();
        a.Emit("my-gift:take", new MpWriter().Array(0));
        await a.Until(() => Told() == "Here is your $250", "the gift did not come");
        a.Emit("my-gift:take", new MpWriter().Array(0));
        await a.Until(() => Told() == "Come back tomorrow", "it was given twice");
        Assert.Equal(before + 250, Money());

        Assert.True(Said("[script:my-gift] started"));
        string script = Path.Combine(server.Host.Resources.DirectoryPath, "my-gift", "server.lua");
        File.WriteAllText(script, File.ReadAllText(script).Replace("Come back tomorrow", "Not today"));
        await a.Until(() => Said("[script:my-gift] started", 2), "saving does not start it again", 10000);
        a.Emit("my-gift:take", new MpWriter().Array(0));
        await a.Until(() => Told() == "Not today", "the new code does not run");
        lock (log) Assert.DoesNotContain(log, l => l.Contains("[script:my-gift]") && (l.Contains("WARN") || l.Contains("ERROR")));
    }

    [Fact]
    public async Task TheBakery_SellsWithTheCore()
    {
        (string, string)[] files = [.. Blocks(Read("RESOURCES.md")).Select(b => (Code: b, Path: Regex.Match(b, @"\A-- (my-bakery/[\w./]+)")))
            .Where(b => b.Path.Success).Select(b => (b.Path.Groups[1].Value, b.Code))];
        Assert.Equal(2, files.Length);
        await using var s = new CoreBench("scarlett", null, files);
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 10, admin: true);
        await ana.Told("Here there is now", "place bakery");
        ana.Client.Emit("scarlett:place:use", new MpWriter().Array(1).Int(1));
        await ana.Sees("Bakery");
        await ana.Picks("Bread", "Bakery");
        Assert.Equal((4988L, 15_000L), s.Money("ana"));
        await ana.Told("Still warm", "useitem bread");
        ana.Type("bread 5");
        await s.Quiet();
        await ana.Told("It does not fit", () => { ana.Pick("Bread"); return Task.CompletedTask; });
        Assert.Equal((4988L, 15_000L), s.Money("ana"));
        Assert.Empty(s.Complaints);
    }

    /// <summary>The two guides of roleplay say the same, and what they name exists.</summary>
    [Fact]
    public void TheGuidesOfRoleplay_AreTheSame()
    {
        string en = Read("ROLEPLAY.md"), es = Read("ROL.md");
        Assert.Equal(Regex.Count(en, "^###? ", RegexOptions.Multiline), Regex.Count(es, "^###? ", RegexOptions.Multiline));
        Assert.Equal(Regex.Count(en, "^\\|", RegexOptions.Multiline), Regex.Count(es, "^\\|", RegexOptions.Multiline));
        string crews = string.Concat(Directory.EnumerateFiles(Path.Combine(OfficialScript.Repo, "bazaar", "scarlett-roleplay"), "*.lua").Select(File.ReadAllText));
        foreach (string export in new[] { "AddJob", "GetJob", "GetGang", "GetWorking", "GetFund", "MoveFund", "IsCuffed" }) Assert.Contains($"exports('{export}'", crews);
        foreach (string guide in new[] { en, es }) foreach (Match link in Regex.Matches(guide, @"\]\((?!https?:)([^)#]+)\)")) Assert.True(Path.Exists(Path.Combine(Docs, link.Groups[1].Value)), link.Value);
    }

    [Fact]
    public async Task TheGift_WorksToo_WithItsServerInJavaScript()
    {
        var log = new List<string>();
        string script = Assert.Single(Blocks(Read("RESOURCES.md")), b => b.StartsWith("// my-gift/server.js"));
        await using var server = new UdpTestServer(null, host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string folder = Path.Combine(host.Resources.DirectoryPath, "my-gift");
            foreach ((string path, string code) in Files(Read("RESOURCES.md")).Where(f => !f.Key.EndsWith("server.lua")))
            {
                string to = Path.Combine(host.Resources.DirectoryPath, path);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.WriteAllText(to, code.Replace("server_script 'server.lua'", "server_script 'server.js'"));
            }
            File.WriteAllText(Path.Combine(folder, "server.js"), script);
        });
        ScriptClient a = await ScriptClient.EnterAsync(server, "a", "Ana");
        long Money() => server.Host.Players.GetById("a")!.Stats is var m ? m.Money + m.Bank : 0;
        string? Told() => a.Of(ScriptMessageKind.Event).LastOrDefault(m => m.Name == "my-gift:say") is { } m ? OfficialScript.Words(m.Data) : null;
        long before = Money();
        a.Emit("my-gift:take", new MpWriter().Array(0));
        await a.Until(() => Told() == "Here is your $250", "the gift did not come");
        a.Emit("my-gift:take", new MpWriter().Array(0));
        await a.Until(() => Told() == "Come back tomorrow", "it was given twice");
        Assert.Equal(before + 250, Money());
        lock (log) Assert.DoesNotContain(log, l => l.Contains("[script:my-gift]") && (l.Contains("WARN") || l.Contains("ERROR")));
    }

    [Fact]
    public async Task ThePhone_StartsAndEveryFileThatItNamesIsThere()
    {
        await using var s = new OfficialScript("scarlett-phone");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "scarlett-phone"), "the phone does not reach the player");
        Assert.Empty(s.Complaints);
    }
}
