using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What a person reads comes from locales, in the three languages. A sentence written in the code fails here with its place; the lines of the log may stay.</summary>
public sealed partial class WrittenTextTests
{
    /// <summary>For a launcher so old that it does not know the code of the answer: it is said in two languages at once.</summary>
    private const string InTwo = " / This server needs";

    [GeneratedRegex("\"[^\"\\n]*[áéíóúñãõç¿¡ÁÉÍÓÚÑ][^\"\\n]*\"")] private static partial Regex Sentence();
    [GeneratedRegex(@"""(?<key>str\.[\w.]*[^\W_])""")] private static partial Regex Key();

    private static string Repo
    {
        get
        {
            DirectoryInfo at = new(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(at.FullName, "ScarlettServer.csproj"))) at = at.Parent!;
            return at.FullName;
        }
    }

    private static IEnumerable<(string File, int Line, string Text)> Code() =>
        from file in Directory.EnumerateFiles(Repo, "*.cs", SearchOption.AllDirectories)
        let name = Path.GetRelativePath(Repo, file).Replace('\\', '/')
        where !Regex.IsMatch(name, "(^|/)(obj|bin|tests|tools|native)/")
        from line in File.ReadLines(file).Select((text, at) => (name, at + 1, text))
        select line;

    private static Dictionary<string, string> Texts(string language)
    {
        using JsonDocument pack = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo, "locales", language + ".json")));
        return pack.RootElement.GetProperty("strings").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
    }

    [Fact]
    public void NoSentence_IsWrittenInTheCode() =>
        Assert.Empty(from c in Code()
                     where Sentence().Match(c.Text) is { Success: true } m && !m.Value.StartsWith("\"[", StringComparison.Ordinal) && !c.Text.Contains(InTwo)
                     select $"{c.File}:{c.Line} {c.Text.Trim()}");

    [Theory, InlineData("en"), InlineData("es"), InlineData("pt")]
    public void EveryText_ThatTheCodeAsksFor_IsThere(string language)
    {
        Dictionary<string, string> texts = Texts(language);
        Assert.Empty(from c in Code() from Match m in Key().Matches(c.Text) where !texts.ContainsKey(m.Groups["key"].Value) select $"{c.File}:{c.Line} {m.Groups["key"].Value}");
    }

    [Theory, InlineData("es"), InlineData("pt")]
    public void TheValues_GoInTheSamePlaces(string language)
    {
        static string Places(string text) => string.Join(' ', Regex.Matches(text, @"\{\d+(:[^}]*)?\}").Select(m => m.Value).Distinct().Order());
        Dictionary<string, string> texts = Texts(language);
        Assert.Empty(Texts("en").Where(e => Places(e.Value) != Places(texts[e.Key])).Select(e => $"{e.Key}: {e.Value} | {texts[e.Key]}"));
    }

    [Fact]
    public void ANewServer_IsCalled_InTheLanguageOfThisComputer()
    {
        string path = Path.Combine(Path.GetTempPath(), "scarlett-new-" + Guid.NewGuid().ToString("N"), "server-config.json");
        ServerConfig fresh = ServerConfigStore.Load(path);
        Assert.Contains(fresh.ServerName, new[] { "en", "es", "pt" }.Select(l => Texts(l)["str.new.server_name"]));
        Assert.Equal("Meu Servidor Scarlett", I18n.TextIn("pt", "str.new.server_name"));
        Assert.Equal("My Scarlett Server", I18n.TextIn("en", "str.new.server_name"));
    }
}
