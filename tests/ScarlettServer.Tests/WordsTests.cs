using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the resources of the server say is in the three languages. A new phrase without its Portuguese fails here, with its name.</summary>
public sealed partial class WordsTests
{
    [GeneratedRegex(@"--\[(=*)\[.*?\]\1\]|--[^\n]*|(?<long>\[(=*)\[.*?\]\2\])|(?<text>'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*"")|(?<name>[A-Za-z_]\w*(?:[.:][A-Za-z_]\w*)*)|(?<sign>\S)", RegexOptions.Singleline)]
    private static partial Regex Token();
    [GeneratedRegex(@"%[-+.\d]*[a-zA-Z%]|\{\d+\}")] private static partial Regex Place();
    [GeneratedRegex(@"(?<key>\w+)(?: = |: )(?<text>'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*"")")] private static partial Regex Entry();
    [GeneratedRegex(@"\{ '(?<id>\w+)', '\w+', '(?<en>[^']+)', '[^']+', (?:0x|')")] private static partial Regex Gesture();

    private static string Base => Path.Combine(OfficialScript.Repo, "src", "ScarlettServer.Core", "BaseResources");
    private static IEnumerable<string> Resources => Directory.GetDirectories(Path.Combine(OfficialScript.Repo, "bazaar")).Concat(Directory.GetDirectories(Base));
    public static TheoryData<string> Names => [.. Resources.Select(d => Path.GetFileName(d))];
    private static string FolderOf(string name) => Resources.Single(d => Path.GetFileName(d) == name);
    private static string[] PlacesOf(string text) => [.. Place().Matches(text).Select(m => m.Value)];

    private static string Plain(string literal) => Regex.Replace(literal[1..^1], @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var c => c });

    /// <summary>The English of each text that a file says in English and Spanish, and not also in Portuguese there.</summary>
    private static List<string> Pairs(string lua)
    {
        Match[] all = [.. Token().Matches(lua).Where(m => m.Groups["text"].Success || m.Groups["name"].Success || m.Groups["sign"].Success)];
        bool three = lua.Contains("function T(en, es, pt", StringComparison.Ordinal);
        var found = new List<string>();
        for (int i = 0; i + 2 < all.Length; i++)
        {
            if (all[i].Value is "T" or "Scarlett.text" && all[i + 1].Value == "(" && (i == 0 || all[i - 1].Value != "function"))
            {
                List<List<string>> given = Arguments(all, i + 2, out bool made);
                if (!made && (!three || given.Count < 3 || given[2].Count != given[0].Count)) found.AddRange(given[0]);
            }
            else if (all[i].Value == "en" && all[i + 1].Value == "=" && all[i + 2].Groups["text"].Success && Other(all, i + 3, "es") && !Other(all, i + 3, "pt"))
                found.Add(Plain(all[i + 2].Value));
        }
        return found;
    }

    /// <param name="made">A text that is put together from pieces: who puts it together looks after it.</param>
    private static List<List<string>> Arguments(Match[] all, int i, out bool made)
    {
        List<List<string>> given = [[]];
        made = false;
        for (int depth = 0; i < all.Length; i++)
        {
            string v = all[i].Value;
            if (v is "(" or "[" or "{") depth++;
            else if (v is ")" or "]" or "}" && depth-- == 0) break;
            else if (v == "," && depth == 0) given.Add([]);
            else if (v == "." && all[i + 1].Value == "." && given.Count == 1) made = true;
            else if (depth == 0 && all[i].Groups["text"].Success) given[^1].Add(Plain(v));
        }
        return given;
    }

    private static bool Other(Match[] all, int i, string language)
    {
        for (int depth = 0; i + 1 < all.Length; i++)
        {
            string v = all[i].Value;
            if (v is "(" or "{") depth++;
            else if (v is ")" or "}" && depth-- == 0) return false;
            else if (depth == 0 && v == language && all[i + 1].Value == "=") return true;
        }
        return false;
    }

    [Theory, MemberData(nameof(Names))]
    public void EachPhrase_IsInPortuguese_AndNothingIsLeftOver(string name)
    {
        string folder = FolderOf(name), file = Path.Combine(folder, "words", "pt.json");
        Dictionary<string, string> words = File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))! : [];
        HashSet<string> said = [.. Directory.GetFiles(folder, "*.lua", SearchOption.AllDirectories).SelectMany(f => Pairs(File.ReadAllText(f)))];
        if (name == "scarlett-gestures")
            foreach (Match g in Gesture().Matches(File.ReadAllText(Path.Combine(folder, "list.lua")))) { said.Add(g.Groups["en"].Value); said.Add("/e " + g.Groups["id"].Value); }

        string[] missing = [.. said.Where(p => !words.ContainsKey(p))], left = [.. words.Keys.Where(k => !said.Contains(k))];
        Assert.True(missing.Length == 0, $"{name}/words/pt.json does not have:\n{string.Join("\n", missing)}");
        Assert.True(left.Length == 0, $"{name}/words/pt.json has what nobody says any more:\n{string.Join("\n", left)}");
        Assert.All(words, w => Assert.True(w.Value.Length > 0 && PlacesOf(w.Key).SequenceEqual(PlacesOf(w.Value)), $"{w.Key} -> {w.Value}"));
        if (words.Count > 0) Assert.Contains("'words/*.json'", File.ReadAllText(Path.Combine(folder, "fxmanifest.lua")));
    }

    /// <summary>The ones that have a table for each language.</summary>
    [Fact]
    public void TheTablesOfTexts_HaveTheSameKeys_InTheThreeLanguages()
    {
        string templates = Path.Combine(OfficialScript.Repo, "templates");
        string[] files = [.. Resources.Append(templates).SelectMany(d => Directory.GetFiles(d, "*.*", SearchOption.AllDirectories)).Where(f => f.EndsWith(".lua", StringComparison.Ordinal) || f.EndsWith(".js", StringComparison.Ordinal))];
        int seen = 0;
        foreach (string file in files)
        {
            string text = File.ReadAllText(file).ReplaceLineEndings("\n");
            Dictionary<string, string>[] all = [.. new[] { "en", "es", "pt" }.Select(l => Table(text, l))];
            if (all[0].Count == 0 || all[1].Count == 0) continue;
            seen++;
            foreach (Dictionary<string, string> other in all[1..])
            {
                Assert.True(all[0].Keys.Order().SequenceEqual(other.Keys.Order()), $"{file}: {string.Join(", ", all[0].Keys.Except(other.Keys).Concat(other.Keys.Except(all[0].Keys)))}");
                Assert.All(all[0], t => Assert.True(PlacesOf(t.Value).Order().SequenceEqual(PlacesOf(other[t.Key]).Order()), $"{file}: {t.Key}"));
            }
        }
        Assert.True(seen >= 12, $"only {seen}");

        static Dictionary<string, string> Table(string text, string language)
        {
            Match at = Regex.Match(text, $@"^(?<pad> +){language}(?: =|:) \{{(?<in>.*?)(?:\}},?$|^\k<pad>\}})", RegexOptions.Multiline | RegexOptions.Singleline);
            var all = new Dictionary<string, string>();
            foreach (Match m in Entry().Matches(at.Groups["in"].Value)) all[m.Groups["key"].Value + (all.ContainsKey(m.Groups["key"].Value) ? "'" : "")] = m.Groups["text"].Value;
            return all;
        }
    }

    [Fact]
    public async Task AResource_LearnsALanguageFromItsFile_AndReadsEnglishWhereItIsMissing()
    {
        await using var s = new CoreBench("scarlett", null,
            ("shop/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\ndependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script 's.lua'\nfiles { 'words/*.json' }\n"),
            ("shop/words/pt.json", """{ "It costs %s": "Custa %s", "Water": "Água", "%s of %s": "%s de %s" }"""),
            ("shop/words/fr.json", "{ broken"),
            ("shop/s.lua", """
                local function pt(text) return Scarlett.read(text, 'pt') end
                local water = { en = 'Water', es = 'Agua' }
                print('one', pt(Scarlett.text('It costs %s', 'Cuesta %s', Scarlett.cash(1500))), pt(water), pt(Scarlett.text('%s of %s', '%s de %s', 2, water)))
                print('two', pt(Scarlett.text('Not there', 'No está')), pt({ en = 'Neither', es = 'Tampoco' }), pt('plain'), Scarlett.read(Scarlett.text('It costs %s', nil, 5), 'es'))
                Scarlett.command('sip', { help = water, args = { { name = { en = 'Water', es = 'Agua' } } } }, function() end)
                Scarlett.command('say', {}, function(player) Scarlett.notify(player, water) end)
                Scarlett.command('open', {}, function(player) Scarlett.menu(player, { title = 'Shop', options = { { label = water, action = function() end } } }) end)
                """));
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        await s.Say("one\tCusta $ 1.500\tÁgua\t2 de Água");
        await s.Say("two\tNot there\tNeither\tplain\tIt costs 5");
        Assert.Contains(s.Log, l => l.Contains("shop/words/fr.json:"));
        bool Came(string name, string text) => a.Client.Got.Any(m => m.Name == name && Encoding.UTF8.GetString(m.Data).Contains(text));
        a.Type("/say");
        Assert.True(await s.Until(() => Came("scarlett:notify", "Água")), string.Join("\n", s.Log));
        a.Type("/open");
        Assert.True(await s.Until(() => Came("scarlett:menu", "Água")), string.Join("\n", s.Log));
        a.Type("/sip");
        Assert.True(await s.Until(() => Came("scarlett:notify", "/sip <Água>")), string.Join("\n", s.Log));
    }

    /// <summary>The texts of the library itself arrive with it, to a resource that has no words of its own.</summary>
    [Fact]
    public async Task TheLibrary_AlreadySpeaksPortuguese()
    {
        await using var s = new CoreBench("scarlett", null,
            ("shop/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\ndependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script 's.lua'\n"),
            ("shop/s.lua", "local _, why = Scarlett.find('Nobody') print('why', Scarlett.read(why, 'pt'))"));
        await s.Say("why\tNão há nenhum jogador Nobody");
    }
}
