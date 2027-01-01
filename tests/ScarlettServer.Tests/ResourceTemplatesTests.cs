using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using ScarlettServer.Services.Testing;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>/resource new: what it makes has to work as it comes, and it never writes over anything.</summary>
public sealed class ResourceTemplatesTests
{
    private readonly List<string> _log = [];
    private string All() { lock (_log) return string.Join("\n", _log); }
    /// <param name="needs">The one of Scarlett that has to be there: the tests begin without any.</param>
    private UdpTestServer Open(string needs = "") => new(c => c.BaseResources = needs.Length == 0 ? "off" : string.Join(',', BaseResources.Names.Where(n => n != needs).Select(n => "-" + n)), host => host.Log += line => { lock (_log) _log.Add(line); });
    private static void Run(UdpTestServer srv, string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config));
    private static MpWriter None => new MpWriter().Array(0);

    [Theory]
    [InlineData("empty", false)]
    [InlineData("empty", true)]
    [InlineData("page", false)]
    [InlineData("page", true)]
    [InlineData("phone", false)]
    public void Files_AreAllInTheManifest_AndKeepNothingOfTheExample(string kind, bool js)
    {
        Dictionary<string, string> files = ResourceTemplates.Files(kind, "taxi", js).ToDictionary(f => f.Key, f => System.Text.Encoding.UTF8.GetString(f.Value), StringComparer.Ordinal);
        ParsedResourceManifest m = ManifestParser.ParseFxManifest(files["fxmanifest.lua"], "taxi");
        Assert.Empty(m.Problems);
        Assert.Equal("taxi", m.Name);
        List<string> named = [.. m.SharedScripts, .. m.ServerScripts, .. m.ClientScripts, .. m.Files, .. files.Keys.Where(f => f.StartsWith("tests/", StringComparison.Ordinal) && m.Metadata.All(ResourceTest.Setting).Contains("tests/*.lua"))];
        Assert.All(named, f => Assert.True(files.ContainsKey(f), f));
        // preview.js is for the browser, and the players must not receive it.
        Assert.Equal(files.Keys.Where(f => f is not ("fxmanifest.lua" or "html/preview.js")).Order(StringComparer.Ordinal), named.Distinct().Order(StringComparer.Ordinal));
        Assert.All(files, f => Assert.DoesNotContain("my-resource", f.Value));
        Assert.All(files.Where(f => !f.Key.EndsWith(".woff2", StringComparison.Ordinal)), f => Assert.False(f.Value.Contains('\r'), f.Key));
        string end = js ? ".js" : ".lua";
        Assert.All(m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts), s => Assert.EndsWith(end, s));
        // What it calls exists, in its side.
        foreach ((string file, string code) in files.Where(f => !f.Key.StartsWith("html/", StringComparison.Ordinal) && f.Key is not "fxmanifest.lua"))
        {
            string docs = Path.Combine(OfficialScript.Repo, "docs", "compat");
            var known = File.ReadAllText(Path.Combine(docs, file.Contains("server") ? "functions-server.txt" : "functions-client.txt")).Split('\n', ' ', '\r').ToHashSet();
            foreach (Match call in Regex.Matches(code, @"(?<![\w.:']|new )([A-Z][a-z]\w+)\("))
                Assert.True(known.Contains(call.Groups[1].Value) || code.Contains("function " + call.Groups[1].Value) || (kind == "phone" && call.Groups[1].Value.StartsWith("Phone")), $"{file}: {call.Groups[1].Value}");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("js")]
    public async Task Empty_AndPage_WorkAsTheyCome(string js)
    {
        await using UdpTestServer srv = Open();
        Run(srv, $"/resource new empty first {js}");
        Run(srv, $"/resource new page second {js}");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Leo");
        await a.Until(() => All().Contains("[script:first] started") && All().Contains("[script:second] started"), "they did not start: " + All());
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Select(m => m.Name).Intersect(["first", "second"]).Count() == 2, "the game was not told");
        List<string> Told(ScriptClient c, string name) => [.. c.Of(ScriptMessageKind.Event).Where(m => m.Name == name).Select(m => ScriptClient.Show(m.Data))];
        string Data(params object?[] values)
        {
            var w = new MpWriter().Array(values.Length);
            foreach (object? v in values) _ = v switch { string s => w.Text(s), int n => w.Int(n), _ => w.Raw(MpWriter.Nil) };
            return ScriptClient.Show(w.ToArray());
        }

        a.Emit("first:hello", None);
        await a.Until(() => Told(a, "first:hello").Contains(Data("Ana", 2)), "it did not say hello");
        a.Emit("second:look", None);
        await a.Until(() => Told(a, "second:total").Count == 1, "it did not say how many there are");
        a.Emit("second:add", None);
        a.Emit("second:add", None);  // at once: only one counts
        await a.Until(() => Told(a, "second:total").Contains(Data(1, "Ana")), "it did not count");
        await b.Until(() => Told(b, "second:total").Contains(Data(1, "Ana")), "the others did not see it");
        await a.Quiet();
        Assert.DoesNotContain(Data(2, "Ana"), Told(a, "second:total"));
        b.Emit("second:add", None);
        await b.Until(() => Told(b, "second:total").Contains(Data(2, "Leo")), "the second one was lost");
        await a.Until(() => Told(a, "second:total").Contains(Data(2, "Leo")), "the second one was lost: " + string.Join(" ", Told(a, "second:total")));

        // It is kept.
        Run(srv, "/resource start second");
        await a.Until(() => { a.Emit("second:look", None); return Told(a, "second:total").Count(t => t == Data(2, "Leo")) >= 2; }, "it was forgotten");
        lock (_log) Assert.DoesNotContain(_log, l => Regex.IsMatch(l, @"script:(first|second)\]") && (l.Contains("WARN") || l.Contains("ERROR")));
    }

    [Fact]
    public async Task Phone_KeepsTheNotesOfEachOne_AndDoesNotBelieveThePage()
    {
        await using UdpTestServer srv = Open("scarlett-phone");
        Run(srv, "/resource new phone notes");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Leo");
        int mark = 0;
        void Ask(ScriptClient c, string what, Action<MpWriter>? about = null, string? with = null)
        {
            MpWriter w = new MpWriter().Array(3).Text(what);
            if (about is null) w.Map(0); else about(w);
            c.Emit("notes:page:order", w.Text(with ?? $"mark-{++mark}"));
        }
        // The texts that the state carries: each one goes after the word "text".
        List<string> Notes(ScriptClient c)
        {
            if (c.Of(ScriptMessageKind.Event).LastOrDefault(m => m.Name == "notes:page:state") is not { } m) return ["nothing arrived"];
            var found = new List<string>();
            byte[] mark = [0xA4, .. "text"u8];
            for (int i = 0; i + mark.Length < m.Data.Length; i++)
                if (m.Data.AsSpan(i).StartsWith(mark)) { var r = new MpReader(m.Data.AsSpan(i + mark.Length).ToArray()); found.Add(r.ReadString()); }
            return found;
        }
        bool Told(ScriptClient c, string key) => c.Of(ScriptMessageKind.Event).Any(m => m.Name == "notes:page:tell" && OfficialScript.Words(m.Data)!.Contains(key));
        async Task Pause() { await a.Quiet(420); await b.Quiet(30); }

        await a.Until(() => { Ask(a, "look"); return Notes(a).Count == 0; }, "it does not say how it is: " + All());
        Ask(a, "add", w => w.Map(1).Text("text").Text("  buy <b>bread</b>\n "), "twice");
        Ask(a, "add", w => w.Map(1).Text("text").Text("  buy <b>bread</b>\n "), "twice");
        await a.Until(() => Notes(a).SequenceEqual(["buy <b>bread</b>"]), "the note is not there: " + string.Join("|", Notes(a)));
        await Pause();
        Ask(a, "add", w => w.Map(1).Text("text").Text(new string('x', 5000)));
        await a.Until(() => Notes(a).Count == 2 && Notes(a)[0].Length == 80, "a long one is not cut");

        // What is not a text, what is not there, and the notes of somebody else.
        await Pause();
        Ask(a, "add", w => w.Map(1).Text("text").Map(0));
        await a.Until(() => Told(a, "empty"), "it accepted something that is not a text");
        await Pause();
        Ask(a, "remove", w => w.Map(1).Text("id").Text("1"));
        await a.Until(() => Told(a, "gone"), "it accepted a number that is a text");
        Ask(b, "remove", w => w.Map(1).Text("id").Int(1));
        await b.Until(() => Told(b, "gone") && Notes(b).Count == 0, "one saw the notes of another");
        a.Emit("notes:page:order", new MpWriter().Array(1).Text("nothing like this"));
        await Pause();
        Ask(a, "remove", w => w.Map(1).Text("id").Int(1));
        await a.Until(() => Told(a, "removed") && Notes(a).Count == 1, "it was not deleted");
        lock (_log) Assert.DoesNotContain(_log, l => l.Contains("script:notes]") && (l.Contains("WARN") || l.Contains("ERROR")));
    }

    [Fact]
    public async Task Names_AreLookedAt_AndNothingIsWrittenOver()
    {
        await using UdpTestServer srv = Open();
        string root = srv.Host.Resources.DirectoryPath;
        string[] before = [.. Directory.EnumerateFileSystemEntries(root).Select(p => Path.GetFileName(p)!)];
        foreach (string bad in new[] { "../out", "..", "a", "UPPER", "with space here", "con", "nul", "com1", "a/b", @"a\b", "chat", "scarlett-bank", "ñu", ".hidden", "x" + new string('y', 60) })
            Assert.NotNull(ResourceTemplates.Create(root, "empty", bad, false));
        Assert.NotNull(ResourceTemplates.Create(root, "phone", "good", true));
        Assert.NotNull(ResourceTemplates.Create(root, "../bazaar", "good", false));
        Assert.Equal(before, Directory.EnumerateFileSystemEntries(root).Select(p => Path.GetFileName(p)!));

        Run(srv, "/resource new empty mine");
        string mine = Path.Combine(root, "mine", "server.lua");
        File.WriteAllText(mine, "-- changed");
        Run(srv, "/resource new page mine");
        Assert.Contains("There is already a resource called 'mine'", All());
        Assert.Equal("-- changed", File.ReadAllText(mine));
        Directory.CreateDirectory(Path.Combine(root, "[group]", "inside"));
        File.WriteAllText(Path.Combine(root, "[group]", "inside", "fxmanifest.lua"), "");
        Assert.Contains("already", ResourceTemplates.Create(root, "empty", "inside", false));
        foreach (string wrong in new[] { "/resource new", "/resource new empty", "/resource new empty one two", "/resource new nothing name" }) Run(srv, wrong);
        Assert.Contains("There is no 'nothing'", All());
        Assert.Empty(Directory.EnumerateDirectories(root, ".new-*"));
    }

    [Fact]
    public async Task JsOff_LeavesTheResourceWithoutIt_AndOnBringsItBack()
    {
        await using UdpTestServer srv = Open();
        Run(srv, "/resource new empty first js");
        Run(srv, "/resource new empty other");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        int Hello() => a.Of(ScriptMessageKind.Event).Count(m => m.Name == "first:hello");
        await a.Until(() => { a.Emit("first:hello", None); return Hello() > 0; }, "it does not answer");
        Run(srv, "/js off");
        await a.Until(() => All().Contains("its JavaScript does not run: /js is off"), "it did not start again");
        Assert.False(srv.Config.JavaScript);
        await a.Quiet();
        int had = Hello();
        a.Emit("first:hello", None);
        await a.Quiet();
        Assert.Equal(had, Hello());
        // The one in Lua did not notice. Its files are new, and the watcher of the folder may have started it again by itself.
        lock (_log) Assert.True(_log.Count(l => l.Contains("[script:other] started")) <= 1 + _log.Count(l => l.Contains("Hot-reloaded resource folder 'other'")), string.Join("\n", _log));
        Run(srv, "/js on");
        await a.Until(() => { a.Emit("first:hello", None); return Hello() > had; }, "it did not come back");
    }
}
