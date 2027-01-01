using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Testing;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>
/// docs/examples has an example of each function of the server, and they run here. REFERENCE-SERVER.md and REFERENCE-CLIENT.md are written from
/// them, from the lists of functions and from how the game is called (calls-client.txt, that ScarlettLauncher writes). After changing something:
/// SCARLETT_WRITE_LISTS=1 dotnet test --filter Reference
/// </summary>
public sealed partial class ReferenceTests
{
    private sealed record Example(string File, int Line, string En, string Es, string[] Code);

    /// <summary>What the library stands on. Nobody needs to call them.</summary>
    private static readonly SortedDictionary<string, string> Inside = new(StringComparer.Ordinal)
    {
        ["ScarlettAnswerWeb"] = "SetHttpHandler", ["ScarlettServeWeb"] = "SetHttpHandler", ["ScarlettAskWeb"] = "PerformHttpRequest",
        ["ScarlettOpenSocket"] = "ConnectWebSocket", ["ScarlettSendSocket"] = "ConnectWebSocket", ["ScarlettCloseSocket"] = "ConnectWebSocket",
        ["ScarlettDb"] = "VimpDbQuery", ["ScarlettDbAll"] = "VimpDbQuery", ["ScarlettDbNow"] = "VimpDbQuery", ["ScarlettDbSubmit"] = "VimpDbQuery",
        ["ScarlettDialect"] = "IsVimp", ["ScarlettDoor"] = "AddEventHandler", ["ScarlettEntitiesNow"] = "GetGamePool", ["ScarlettListFolder"] = "ListResourceFiles",
        ["ScarlettReadConsole"] = "RegisterConsoleListener", ["ScarlettWatchConvars"] = "AddConvarChangeListener",
    };

    /// <summary>It can only go up: a function that comes to the Lab gets its example.</summary>
    private const int ClientExamples = 80;

    private static string Repo => OfficialScript.Repo;
    private static string Examples => Path.Combine(Repo, "docs", "examples");
    private static string Text(params string[] path) => File.ReadAllText(Path.Combine([Repo, .. path])).ReplaceLineEndings("\n");
    private static string[] Lines(string list) => Text("docs", "compat", list).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    private static SortedSet<string> Offered(string side) =>
        new(Lines($"functions-{side}.txt").Concat(Lines($"functions-own-{side}.txt")).Where(n => char.IsUpper(n[0]) && !n.Contains('.')), StringComparer.Ordinal);

    [GeneratedRegex(@"^-- ES: (?<es>[^\n]+)\ntest\('(?<en>(?:[^'\\]|\\.)+)', function\(\w*\)\n(?<code>.*?)^end\)$", RegexOptions.Multiline | RegexOptions.Singleline)] private static partial Regex OneTest();
    [GeneratedRegex(@"(?<=^|\s)--.*$")] private static partial Regex Comment();
    [GeneratedRegex(@"^\s*(?:local [\w, ]+ = |return )?(?:equal\()?")] private static partial Regex Before();
    [GeneratedRegex(@"^function (Scarlett\.\w+)\(|^Scarlett\.(?<table>\w+) = \{(?<fields>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline)] private static partial Regex Library();
    [GeneratedRegex(@"^    (\w+) = function", RegexOptions.Multiline)] private static partial Regex Field();
    [GeneratedRegex(@"^        \{ \{ (?<names>'\w+'(?:, '\w+')*) \}", RegexOptions.Multiline)] private static partial Regex Look();

    private static List<Example> Read()
    {
        var all = new List<Example>();
        foreach (string path in Directory.EnumerateFiles(Path.Combine(Examples, "tests"), "*.lua").Order(StringComparer.Ordinal))
        {
            string text = File.ReadAllText(path).ReplaceLineEndings("\n");
            MatchCollection found = OneTest().Matches(text);
            Assert.Equal(Regex.Matches(text, @"^test\(", RegexOptions.Multiline).Count, found.Count);  // each one with its line in Spanish
            foreach (Match m in found)
                all.Add(new Example(Path.GetFileName(path), text.AsSpan(0, m.Index).Count('\n') + 2, m.Groups["en"].Value, m.Groups["es"].Value, m.Groups["code"].Value.Split('\n')));
        }
        return all;
    }

    /// <summary>The line that best says how: the one that begins with it, and of those the first one.</summary>
    private static (Example Where, string Line)? Find(List<Example> all, string name)
    {
        (Example, string)? best = null;
        int from = int.MaxValue;
        foreach (Example e in all)
            foreach (string line in e.Code)
                if (At(line, name) is var at && at < from) (best, from) = ((e, line.Trim()), at);
        return best;
    }

    /// <summary>How much there is before the call, without what goes before any: "local x = ", "equal(". The largest number when it is not there.</summary>
    private static int At(string line, string name)
    {
        string bare = Before().Replace(Comment().Replace(line, ""), "");
        return Regex.Match(bare, $@"(?<![\w.']){Regex.Escape(name)}\b(?!')") is { Success: true } m ? m.Index : int.MaxValue;
    }

    private static string Code(string text) => $"`{text.Replace("|", "\\|")}`";

    private static string[] OfLibrary()
    {
        string lib = Text("src", "ScarlettServer.Core", "BaseResources", "scarlett", "lib.lua") + Text("src", "ScarlettServer.Core", "BaseResources", "scarlett", "zones.lua");
        return [.. Library().Matches(lib).SelectMany(m => m.Groups["table"].Success
            ? Field().Matches(m.Groups["fields"].Value).Select(f => $"Scarlett.{m.Groups["table"].Value}.{f.Groups[1].Value}") : [m.Groups[1].Value]).Distinct().Order(StringComparer.Ordinal)];
    }

    private static string Server(List<Example> all)
    {
        var t = new StringBuilder();
        t.Append("""
            # The functions of the server

            A test writes this page: do not change it by hand. Una prueba escribe esta página: no se cambia a mano.

            Each line is from an example that runs every time that Scarlett changes, in [docs/examples](../examples): `equal(a, b)` means that `a` is `b`, and `player` is somebody who plays. To try yours in the same way: `/resource test`, in [RESOURCES.md](../RESOURCES.md).

            En español: cada línea es de un ejemplo que se ejecuta cada vez que Scarlett cambia, en [docs/examples](../examples). `equal(a, b)` quiere decir que `a` vale `b`, y `player` es alguien que juega. Para probar los tuyos igual: `/resource test`, en [RECURSOS.md](../RECURSOS.md).


            """.ReplaceLineEndings("\n"));
        void Rows(IEnumerable<string> names)
        {
            t.Append("| Function | How it is used | Example |\n|---|---|---|\n");
            foreach (string name in names)
                t.Append(Find(all, name) is var (e, line)
                    ? $"| `{name}` | {Code(line)} | [{e.En}](../examples/tests/{e.File}#L{e.Line}). {e.Es} |\n" : $"| `{name}` | Inside of `{Inside[name]}`: use that one | |\n");
        }
        t.Append("## The ones of FiveM, VI-MP and Scarlett\n\n");
        Rows(Offered("server"));
        t.Append("\n## The library: `shared_script '@scarlett/lib.lua'`\n\n");
        Rows(OfLibrary());
        return t.ToString();
    }

    private static string Client(out int examples)
    {
        string list = Text("bazaar", "scarlett-lab", "functions.lua"), does = Text("bazaar", "scarlett-lab", "functions_client.lua");
        list = list[..list.IndexOf("\n    server = {", StringComparison.Ordinal)];
        HashSet<string> looked = [.. Look().Matches(list).SelectMany(m => m.Groups["names"].Value.Split(", ")).Select(n => n.Trim('\''))];
        string[] lines = [.. does.Split('\n').Where(l => !l.StartsWith("function", StringComparison.Ordinal))];
        Dictionary<string, string> calls = Lines("calls-client.txt").ToDictionary(l => l[..l.IndexOf('(')], StringComparer.Ordinal);
        SortedSet<string> offered = Offered("client");
        Assert.Empty(calls.Keys.Except(offered));
        string? Used(string name) => !looked.Contains(name) ? null : lines.Where(l => At(l, name) < int.MaxValue).MinBy(l => At(l, name))?.Trim();
        examples = offered.Count(n => Used(n) is not null);

        var t = new StringBuilder();
        t.Append($"""
            # The functions of the game of the player

            A test writes this page: do not change it by hand. Una prueba escribe esta página: no se cambia a mano.

            How each one is called comes from the table with which Scarlett calls the game: {calls.Count} of {offered.Count}. The others have the arguments that they have in FiveM, and the ones that begin with `Scarlett` are for our own resources. `= 0` is what is used when you do not say it. Instead of `x, y, z` a `vector3` also goes.

            {examples} have an example, from `/lab functions` ([scarlett-lab](../../bazaar/scarlett-lab/functions_client.lua)), that runs every time that Scarlett changes with a game that is not the real one. Whether somebody has seen them work in the real one is in [FUNCTIONS.md](FUNCTIONS.md).

            En español: cómo se llama cada función sale de la tabla con la que Scarlett llama al juego. Las que están en blanco llevan los mismos argumentos que en FiveM. {examples} tienen un ejemplo, que se ejecuta cada vez que Scarlett cambia con un juego que no es el de verdad. Si alguien las ha visto funcionar en el de verdad está en [FUNCTIONS.md](FUNCTIONS.md).

            | Function | How it is called, and what it answers | Example |
            |---|---|---|

            """.ReplaceLineEndings("\n"));
        foreach (string name in offered)
            t.Append($"| `{name}` | {(calls.TryGetValue(name, out string? call) ? Code(call[name.Length..]) : "")} | {(Used(name) is { } line ? Code(line) : "")} |\n");
        return t.ToString();
    }

    [Fact]
    public async Task TheExamples_Run()
    {
        ResourceTestReport r = await ResourceTest.RunFolderAsync(Examples);
        Assert.True(r.Ok, string.Join("\n", ResourceTest.Lines(r).Where(l => l.Bad).Select(l => l.Text)));
        Assert.Equal(Read().Select(e => e.En).Order(), r.Cases.Select(c => c.Name).Order());
        Assert.Empty(r.Notices);
    }

    [Fact]
    public void EachFunctionOfTheServer_HasItsExample()
    {
        List<Example> all = Read();
        Assert.Equal(Inside.Keys, Offered("server").Where(n => Find(all, n) is null));
        Assert.All(Inside.Values, use => Assert.NotNull(Find(all, use)));
        Assert.Empty(OfLibrary().Where(n => Find(all, n) is null));
    }

    [Fact]
    public void ThePages_AreTheOnesOfTheCode()
    {
        string server = Server(Read()), client = Client(out int examples);
        Assert.True(examples >= ClientExamples, $"{examples}");
        foreach ((string name, string text) in new[] { ("REFERENCE-SERVER.md", server), ("REFERENCE-CLIENT.md", client) })
        {
            if (Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1") File.WriteAllText(Path.Combine(Repo, "docs", "compat", name), text);
            Assert.Equal(text, Text("docs", "compat", name));
        }
    }
}
