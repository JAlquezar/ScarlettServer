using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>
/// docs/SERVER.md, docs/SERVIDOR.md and docs/SERVIDOR_PT.md have each order, setting and option of the server, and nothing that it does not have. With
/// SCARLETT_WRITE_LISTS=1 the rows of the orders are written again, each one where it is.
/// </summary>
public sealed class ServerDocsTests
{
    private static string Repo => OfficialScript.Repo;
    private static string PathOf(string name) => Path.Combine(Repo, "docs", name);
    private static string Read(string name) => File.ReadAllText(PathOf(name)).ReplaceLineEndings("\n");
    private static string[] Rows(string guide, string start) => [.. guide.Split('\n').Where(l => l.StartsWith(start, StringComparison.Ordinal))];
    /// <summary>A cell of a table, where the | of an order is written with a \ before.</summary>
    private static string[] Cells(string row) => [.. Regex.Split(row.Trim().Trim('|'), @"(?<!\\)\|").Select(c => c.Trim().Replace("\\|", "|"))];

    /// <summary>Settings that the server makes up the first time, so they have no usual value.</summary>
    private static readonly string[] Random = [nameof(ServerConfig.ServerId), nameof(ServerConfig.RoomCode)];

    public static TheoryData<string, string> Guides => new() { { "SERVER.md", "en" }, { "SERVIDOR.md", "es" }, { "SERVIDOR_PT.md", "pt" } };

    [Theory]
    [MemberData(nameof(Guides))]
    public void EachOrder_IsThere_AsTheConsoleExplainsIt(string file, string language)
    {
        using JsonDocument pack = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo, "locales", language + ".json")));
        JsonElement texts = pack.RootElement.GetProperty("strings");
        string Text(string key) => texts.GetProperty(key).GetString()!;
        string Row(ConsoleCommand c) => $"| {string.Join("<br>", c.Usages(new ConsoleSources(), Text).Select(u => $"`{u.Replace("|", "\\|")}`"))} | {Text(c.HelpKey).Replace("|", "\\|")} |";

        string guide = Read(file);
        string[] rows = Rows(guide, "| `/");
        string[] named = [.. rows.Select(r => Regex.Match(r, @"^\| `/([a-z_]+)").Groups[1].Value)];
        Assert.Equal(ConsoleCatalog.Commands.Select(c => c.Name).Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
        string[] right = [.. named.Select(n => Row(ConsoleCatalog.Find(n)!))];
        if (Environment.GetEnvironmentVariable("SCARLETT_WRITE_LISTS") == "1")
        {
            for (int i = 0; i < rows.Length; i++) guide = guide.Replace(rows[i] + "\n", right[i] + "\n");
            File.WriteAllText(PathOf(file), guide);
            rows = Rows(guide, "| `/");
        }
        Assert.Equal(right, rows);
    }

    [Theory]
    [MemberData(nameof(Guides))]
    public void EachSetting_IsThere_WithItsUsualValueAndWhatItCanBe(string file, string _)
    {
        string guide = Read(file);
        string[][] rows = [.. Rows(guide, "| `").Select(Cells).Where(c => c.Length == 3 && Regex.IsMatch(c[0], "^`[A-Z][A-Za-z0-9]+`$"))];
        string[] real = [.. ServerConfigCheck.Settings.Values.Where(p => p.CanWrite).Select(p => p.Name)];
        Assert.Equal(real.Order(StringComparer.Ordinal), rows.Select(r => r[0].Trim('`')).Order(StringComparer.Ordinal));
        var usual = new ServerConfig();
        foreach (string[] row in rows)
        {
            string name = row[0].Trim('`');
            string value = JsonSerializer.Serialize(ServerConfigCheck.Settings[name].GetValue(usual), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            if (!Random.Contains(name)) Assert.True(row[1] == $"`{value}`", $"{name}: the file says {row[1]}, and it is `{value}`");
            if (ServerConfigCheck.Words.TryGetValue(name, out string[]? words)) Assert.All(words, w => Assert.Contains($"`{w}`", row[2]));
            if (!ServerConfigCheck.Ranges.TryGetValue(name, out (double Least, double Most) range)) continue;
            Assert.True(Regex.IsMatch(row[2], $@"(?<![\d.]){Number(range.Least)}(?![\d.]*\d)"), $"{name}: it does not say that it starts at {Number(range.Least)}");
            if (range.Most != int.MaxValue) Assert.True(Regex.IsMatch(row[2], $@"(?<![\d.]){Number(range.Most)}(?![\d.]*\d)"), $"{name}: it does not say that it ends at {Number(range.Most)}");
        }
        static string Number(double n) => n.ToString(CultureInfo.InvariantCulture);
    }

    [Theory]
    [MemberData(nameof(Guides))]
    public void EachOptionAndVariable_IsThere(string file, string _)
    {
        string code = File.ReadAllText(Path.Combine(Repo, "src", "ScarlettServer.Core", "Services", "HeadlessServerHost.cs"));
        string[] options = [.. Regex.Matches(code, "a\\.Equals\\(\"(--[a-z-]+)\"").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];
        string hosted = File.ReadAllText(Path.Combine(Repo, "src", "ScarlettServer.Core", "Services", "Hosting", "HostedMode.cs"));
        string[] variables = [.. Regex.Matches(code + hosted, "\"(SCARLETT_[A-Z_]+)\"").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];
        Assert.True(options.Length > 15 && variables.Length > 8);
        string rows = string.Join('\n', Rows(Read(file), "| `--"));
        Assert.Equal(options, Regex.Matches(rows, "`(--[a-z-]+)").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(variables, Regex.Matches(Read(file) + Read("ADMIN_API.md"), "`(SCARLETT_[A-Z_]+)[`=]").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheThreeLanguages_HaveTheSameParts()
    {
        string en = Read("SERVER.md"), es = Read("SERVIDOR.md"), pt = Read("SERVIDOR_PT.md");
        static string[] Names(string guide) => [.. Rows(guide, "| `").Select(r => Regex.Match(r, "^\\| `([/A-Za-z_-]+)").Groups[1].Value)];
        foreach (string other in new[] { es, pt })
        {
            Assert.Equal(Names(en), Names(other));
            Assert.Equal(Regex.Count(en, "^###? ", RegexOptions.Multiline), Regex.Count(other, "^###? ", RegexOptions.Multiline));
        }
        foreach (string guide in new[] { en, es, pt })
            foreach (Match link in Regex.Matches(guide, @"\]\((?!https?:)([^)#]+)\)")) Assert.True(Path.Exists(PathOf(link.Groups[1].Value)), link.Value);
    }

    /// <summary>They are of ESX and QBCore, that are not in this repository.</summary>
    private static readonly string[] OfFrameworks = ["giveaccountmoney", "giveitem", "givemoney", "setgang", "setjob"];

    /// <summary>The game of Scarlett answers them by itself (VoiceOrders.h, ScriptWorldPlaces.h and ScarlettNet.cpp of ScarlettLauncher).</summary>
    private static readonly string[] OfTheGame = ["mic", "clean", "pad", "wheel", "names", "limits", "maps", "piece", "sounds", "photos", "screens", "models"];

    /// <summary>An order of the console that changes its name or goes away is not left in a guide.</summary>
    [Fact]
    public void TheOrdersThatTheOtherGuidesName_Exist()
    {
        HashSet<string> known = [.. ConsoleCatalog.Commands.Select(c => c.Name), .. OfFrameworks, .. OfTheGame];
        string[] folders = [Path.Combine(Repo, "bazaar"), Path.Combine(Repo, "src", "ScarlettServer.Core", "BaseResources")];
        string scripts = string.Concat(folders.SelectMany(f => Directory.EnumerateFiles(f, "*.*", SearchOption.AllDirectories)).Where(f => f.EndsWith(".lua") || f.EndsWith(".js")).Select(File.ReadAllText));
        string[] guides = [.. Directory.EnumerateFiles(Path.Combine(Repo, "docs"), "*.md"), Path.Combine(Repo, "README.md")];
        var missing = new List<string>();
        foreach (string guide in guides)
            foreach (Match order in Regex.Matches(File.ReadAllText(guide), "`/([a-z_]+)[ `]"))
            {
                string name = order.Groups[1].Value;
                if (!known.Contains(name) && !scripts.Contains($"'{name}'") && !File.ReadAllText(guide).Contains($"RegisterCommand('{name}'")) missing.Add($"{Path.GetFileName(guide)}: /{name}");
            }
        Assert.Empty(missing.Distinct());
    }
}
