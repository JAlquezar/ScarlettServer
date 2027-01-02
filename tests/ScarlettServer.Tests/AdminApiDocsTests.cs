using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>docs/ADMIN_API.md has each route of the administration that the code answers, and none that it does not.</summary>
public sealed class AdminApiDocsTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    private static HashSet<string> Routes(string text) => [.. Regex.Matches(text, "/api/admin/[a-z/]*[a-z]").Select(m => m.Value)];

    [Fact]
    public void EachRoute_IsInTheGuide()
    {
        string services = Path.Combine(Root(), "src", "ScarlettServer.Core", "Services");
        string source = string.Join("\n", Directory.EnumerateFiles(services, "ServerApiHost*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        HashSet<string> code = Routes(source);
        HashSet<string> guide = Routes(File.ReadAllText(Path.Combine(Root(), "docs", "ADMIN_API.md")));
        Assert.True(code.Count > 60);
        Assert.Empty(code.Except(guide));
        // Some are written in the code only by their last word.
        Assert.All(guide.Except(code), route => Assert.Contains(route[(route.LastIndexOf('/') + 1)..] + "\"", source));
    }
}
