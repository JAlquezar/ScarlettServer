using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>docs/PRIVACY.md and docs/PRIVACIDAD.md say each place that the program connects to, and switches that exist.</summary>
public sealed partial class PrivacyPageTests
{
    private static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [GeneratedRegex(@"https://((?:[a-z0-9-]+\.)+[a-z]{2,})")]
    private static partial Regex Places();

    [GeneratedRegex("\"([^\"\n]+)\"")]
    private static partial Regex Quoted();

    [Theory]
    [InlineData("PRIVACY.md", "en")]
    [InlineData("PRIVACIDAD.md", "es")]
    public void ThePageNamesEachPlace_AndEachSwitchAsItIsRead(string page, string language)
    {
        string text = File.ReadAllText(Path.Combine(Repo(), "docs", page));
        string[] code = [.. new[] { (Folder: "", Deep: SearchOption.TopDirectoryOnly), (Folder: "src/ScarlettServer.Core/Services", Deep: SearchOption.AllDirectories) }.SelectMany(f => Directory.EnumerateFiles(Path.Combine(Repo(), f.Folder), "*.cs", f.Deep))];
        string[] places = [.. code.SelectMany(f => Places().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).Distinct()];
        Assert.Contains("github.com", places);
        Assert.DoesNotContain(places, p => !text.Contains(p) && !(p.EndsWith(".github.com") && text.Contains("`github.com`")));

        string words = string.Join('\n', JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo(), "locales", $"{language}.json"))).RootElement.GetProperty("strings").EnumerateObject().Select(p => p.Value.GetString()));
        Assert.DoesNotContain(Quoted().Matches(text).Select(m => m.Groups[1].Value), q => !words.Contains(q));
    }
}
