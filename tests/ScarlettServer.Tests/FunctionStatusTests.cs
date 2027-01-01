using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>
/// docs/compat/FUNCTIONS.md says of each function whether somebody has seen it work in the game. It comes from the lists of functions and from
/// docs/compat/seen.json, where only what the Lab wrote with the answers of a person goes. To add what somebody has seen:
/// SCARLETT_LAB_RESULTS=reports/functions.json SCARLETT_WRITE_LISTS=1 dotnet test --filter FunctionStatus
/// </summary>
public sealed partial class FunctionStatusTests
{
    private sealed record Seen(string Result, string Version, string Date, string Words, string With);

    private static readonly string[] Sides = ["client", "server"];
    private static readonly bool Writes = Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1";

    internal static string Repo()
    {
        string at = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(at, "docs", "compat"))) at = Path.GetDirectoryName(at)!;
        return at;
    }

    private static string Doc(string name) => Path.Combine(Repo(), "docs", "compat", name);
    private static string Lab(string name) => File.ReadAllText(Path.Combine(Repo(), "bazaar", "scarlett-lab", name)).ReplaceLineEndings("\n");
    private static string[] Lines(string name) => File.ReadAllText(Doc(name)).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The ones of the language (string.format, pairs) are not of the game, and are not in the table.</summary>
    private static SortedSet<string> Offered(string side) =>
        new(Lines($"functions-{side}.txt").Concat(Lines($"functions-own-{side}.txt")).Where(n => char.IsUpper(n[0]) && !n.Contains('.')), StringComparer.Ordinal);

    private static Dictionary<string, string> Idle(string side) => Lines($"functions-idle-{side}.txt").Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

    private static Dictionary<string, SortedDictionary<string, Seen>> Read(string json)
    {
        var all = Sides.ToDictionary(s => s, _ => new SortedDictionary<string, Seen>(StringComparer.Ordinal));
        foreach (JsonProperty side in JsonDocument.Parse(json).RootElement.EnumerateObject())
        {
            if (side.Value.ValueKind != JsonValueKind.Object) continue;  // Lua writes an empty table as a list
            foreach (JsonProperty one in side.Value.EnumerateObject())
            {
                string Text(string key) => one.Value.TryGetProperty(key, out JsonElement v) ? OneLine(v.GetString() ?? "") : "";
                all[side.Name][one.Name] = new Seen(Text("result"), Text("version"), Text("date"), Text("words"), Text("with"));
            }
        }
        return all;
    }

    private static string OneLine(string text) => Breaks().Replace(text, " ").Trim();
    [GeneratedRegex(@"[\p{Cc}|<>`]+")] private static partial Regex Breaks();

    /// <summary>The last answer about a function is the one that counts.</summary>
    private static void Join(Dictionary<string, SortedDictionary<string, Seen>> into, Dictionary<string, SortedDictionary<string, Seen>> from)
    {
        foreach (string side in Sides)
            foreach ((string name, Seen one) in from[side])
                if (!into[side].TryGetValue(name, out Seen? had) || string.CompareOrdinal(one.Date, had.Date) >= 0) into[side][name] = one;
    }

    private static string Written(Dictionary<string, SortedDictionary<string, Seen>> seen) => JsonSerializer.Serialize(
        seen.ToDictionary(s => s.Key, s => s.Value.ToDictionary(o => o.Key, o => new Dictionary<string, string>
        {
            ["result"] = o.Value.Result, ["version"] = o.Value.Version, ["date"] = o.Value.Date, ["words"] = o.Value.Words, ["with"] = o.Value.With,
        }.Where(p => p.Value != "").ToDictionary(p => p.Key, p => p.Value))),
        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n") + "\n";

    private static string Table(Dictionary<string, SortedDictionary<string, Seen>> seen)
    {
        var offered = Sides.ToDictionary(s => s, Offered);
        var idle = Sides.ToDictionary(s => s, Idle);
        string State(string side, string name) =>
            idle[side].ContainsKey(name) ? "Does nothing" : !offered[side].Contains(name) ? "" : !seen[side].TryGetValue(name, out Seen? one) ? "Not seen" : one.Result == "seen" ? "Seen" : "Fails";
        string[] names = [.. Sides.SelectMany(s => offered[s].Concat(idle[s].Keys)).Distinct().Order(StringComparer.Ordinal)];
        int Count(string side, string state) => names.Count(n => State(side, n) == state);

        var t = new StringBuilder();
        t.Append("""
            # What has been seen of each function

            A test writes this page: do not change it by hand. Una prueba escribe esta página: no se cambia a mano.

            - **Seen**: somebody was looking at the game and said that it does what it says. With the version and the day.
            - **Fails**: somebody was looking at the game and it did not.
            - **Not seen**: it is there, and nobody has said yet whether it does in the game what it says. It may work.
            - **Does nothing**: it answers so that a script goes on, and has no effect. Why is in `functions-idle-client.txt` and `functions-idle-server.txt`.

            En español: **Seen** es que una persona lo ha visto funcionar en el juego, **Fails** que lo miró y no funcionaba, **Not seen** que nadie lo ha mirado todavía, y **Does nothing** que responde y no hace nada.

            To help: install `scarlett-lab` from the Resources page, write `/lab functions` in the game and answer. What you say is kept in `reports/functions.json`, in the folder of the resource.


            """.ReplaceLineEndings("\n"));
        t.Append("| | In the game of the player | In the server |\n|---|---|---|\n");
        foreach (string state in new[] { "Seen", "Fails", "Not seen", "Does nothing" }) t.Append($"| {state} | {Count("client", state)} | {Count("server", state)} |\n");
        foreach ((string title, string result) in new[] { ("Fails", "fails"), ("Seen", "seen") })
        {
            var rows = Sides.SelectMany(s => seen[s].Where(o => o.Value.Result == result).Select(o => (Side: s, Name: o.Key, One: o.Value))).ToList();
            if (rows.Count == 0) continue;
            t.Append($"\n## {title}\n\n| Function | Where | Version | Day | Looked at together with | What was seen |\n|---|---|---|---|---|---|\n");
            foreach ((string side, string name, Seen one) in rows)
                t.Append($"| `{name}` | {(side == "client" ? "Player" : "Server")} | {one.Version} | {one.Date} | {string.Join(", ", one.With.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w != name))} | {one.Words} |\n");
        }
        t.Append("\n## Every function\n\n| Function | In the game of the player | In the server |\n|---|---|---|\n");
        foreach (string name in names) t.Append($"| `{name}` | {State("client", name)} | {State("server", name)} |\n");
        return t.ToString();
    }

    [Fact]
    public void ThePublicTable_IsTheOneOfTheLists_AndOfWhatSomebodySaw()
    {
        var seen = Read(File.ReadAllText(Doc("seen.json")));
        if (Writes)
        {
            if (Environment.GetEnvironmentVariable("SCARLETT_LAB_RESULTS") is { Length: > 0 } results) Join(seen, Read(File.ReadAllText(results)));
            File.WriteAllText(Doc("seen.json"), Written(seen));
            File.WriteAllText(Doc("FUNCTIONS.md"), Table(seen));
        }
        foreach (string side in Sides)
        {
            SortedSet<string> offered = Offered(side);
            foreach ((string name, Seen one) in seen[side])
            {
                Assert.True(offered.Contains(name), $"{name} is not a function of the {side}: nobody can have seen it");
                Assert.Contains(one.Result, new[] { "seen", "fails" });
                Assert.Matches(@"^\d+\.\d+\.\d+", one.Version);
                Assert.Matches(@"^20\d\d-\d\d-\d\d$", one.Date);
            }
        }
        Assert.Equal(Written(seen), File.ReadAllText(Doc("seen.json")).ReplaceLineEndings("\n"));
        Assert.Equal(Table(seen), File.ReadAllText(Doc("FUNCTIONS.md")).ReplaceLineEndings("\n"));
    }

    /// <summary>Whoever brings a server from FiveM reads these reasons, in their language.</summary>
    [Fact]
    public void WhatDoesNothing_SaysWhy_AndNoReasonIsLeftOver()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "tools", "compat", "reasons.json")));
        foreach (string language in new[] { "idle", "idlePt" })
        {
            string[] written = [.. doc.RootElement.GetProperty(language).EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];
            Assert.Equal(Sides.SelectMany(s => Idle(s).Values).Distinct().Order(StringComparer.Ordinal), written);
        }
        foreach (JsonElement reason in doc.RootElement.GetProperty("reasons").EnumerateArray())
            foreach (string side in reason.GetProperty("sides").EnumerateArray().Select(s => s.GetString()!))
                Assert.Empty(reason.GetProperty("names").EnumerateArray().Select(n => n.GetString()!).Intersect(Offered(side)));
    }

    [Fact]
    public void WhatTheLabWrote_IsJoined_AndTheLastAnswerCounts()
    {
        var had = Read("""{"client":{"DrawLine":{"result":"seen","version":"2.20.0","date":"2027-01-05"},"DrawBox":{"result":"seen","version":"2.20.0","date":"2027-01-09"}},"server":[]}""");
        Join(had, Read("""{"client":{"DrawLine":{"result":"fails","version":"2.21.0","date":"2027-01-06","words":"it is | green\n<b>","with":"DrawLine DrawPoly"},"DrawBox":{"result":"fails","version":"2.19.0","date":"2027-01-02"}}}"""));
        Assert.Equal(new Seen("fails", "2.21.0", "2027-01-06", "it is   green b", "DrawLine DrawPoly"), had["client"]["DrawLine"]);
        Assert.Equal("seen", had["client"]["DrawBox"].Result);
        string table = Table(had);
        Assert.Contains("| `DrawLine` | Player | 2.21.0 | 2027-01-06 | DrawPoly | it is   green b |\n", table);
        Assert.Contains("\n| `DrawBox` | Seen |  |\n", table);
        Assert.Contains("| Seen | 1 | 0 |\n| Fails | 1 | 0 |\n", table);
        Assert.Equal(Written(had), Written(Read(Written(had))));
    }

    [GeneratedRegex(@"^        \{ \{ (?<names>'\w+'(?:, '\w+')*) \}, '(?<en>[^']{5,})', '(?<es>[^']{5,})', '(?<pt>[^']{5,})' \},$", RegexOptions.Multiline)] private static partial Regex Look();
    [GeneratedRegex(@"^    (?<group>\w+) = \{\n(?<looks>.*?)^    \},$", RegexOptions.Multiline | RegexOptions.Singleline)] private static partial Regex Group();
    [GeneratedRegex(@"functions = \{ (?<names>[^}]+) \}")] private static partial Regex OfTest();
    private static string[] Names(Match m) => [.. m.Groups["names"].Value.Split(", ").Select(n => n.Trim('\''))];

    /// <summary>The Lab only asks about functions that exist, in the three languages, and does each one in front of the player.</summary>
    [Fact]
    public void EachLook_IsOfFunctionsThatExist_AndDoesThem()
    {
        string list = Lab("functions.lua");
        var does = new Dictionary<string, string> { ["client"] = Lab("functions_client.lua"), ["server"] = Lab("functions_server.lua") };
        int looks = 0;
        string[] groups = [.. Group().Matches(list).Select(g => g.Groups["group"].Value)];
        Assert.Contains("Groups = { " + string.Join(", ", groups.Select(g => $"'{g}'")) + " }", list);
        foreach (Match group in Group().Matches(list))
        {
            string side = group.Groups["group"].Value == "server" ? "server" : "client";
            SortedSet<string> offered = Offered(side);
            MatchCollection of = Look().Matches(group.Groups["looks"].Value);
            Assert.Equal(group.Groups["looks"].Value.Count(c => c == '\n'), of.Count);  // none is written in another way
            foreach (Match look in of)
            {
                string[] names = Names(look);
                looks++;
                Assert.Contains(side == "server" ? $"run['server:{names[0]}'] = function" : $"function run.{names[0]}(", does[side]);
                foreach (string name in names)
                {
                    Assert.Contains(name, offered);
                    Assert.Matches(@"(?<![\w.'])" + name + @"\b(?!')", does[side]);
                }
            }
        }
        Assert.True(looks > 60, $"only {looks}");
        foreach (Match test in OfTest().Matches(Lab("tests.lua"))) foreach (string name in Names(test)) Assert.Contains(name, Offered("client"));
    }
}
