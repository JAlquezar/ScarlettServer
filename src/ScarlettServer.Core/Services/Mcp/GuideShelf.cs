using System.Text;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Import;

namespace ScarlettServer.Services.Mcp;

public sealed record GuideSection(string Guide, string Title, string Text);

/// <summary>The guides and the functions of this version, to look in them without the internet.</summary>
public sealed partial class GuideShelf
{
    private const int MostFound = 25;
    private readonly List<GuideSection> _sections = [];
    private readonly Dictionary<bool, Dictionary<string, (string How, string Example)>> _functions = [];

    [GeneratedRegex(@"^\| `(\w+)` \| (.*?) \|(.*)\|\s*$")] private static partial Regex Row();

    /// <summary>The page links to the file of the example, and says it in Spanish too.</summary>
    [GeneratedRegex(@"^\[(.*?)\]\(.*?\)\..*$")] private static partial Regex Linked();

    public GuideShelf()
    {
        foreach (string guide in new[] { "RESOURCES", "SERVER", "ROLEPLAY" }) _sections.AddRange(Split(guide, Read(guide + ".md")));
        _functions[true] = Functions(Read("REFERENCE-CLIENT.md"));
        _functions[false] = Functions(Read("REFERENCE-SERVER.md"));
    }

    private static string Read(string file)
    {
        using Stream? s = typeof(GuideShelf).Assembly.GetManifestResourceStream("guides/" + file);
        if (s is null) return "";
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>By its titles. A line of code that begins with # is not one.</summary>
    internal static IEnumerable<GuideSection> Split(string guide, string text)
    {
        string title = "";
        var now = new StringBuilder();
        bool code = false;
        foreach (string line in text.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal)) code = !code;
            if (!code && (line.StartsWith("# ", StringComparison.Ordinal) || line.StartsWith("## ", StringComparison.Ordinal)))
            {
                if (title.Length > 0) yield return new GuideSection(guide, title, now.ToString().Trim());
                title = line.TrimStart('#').Trim();
                now.Clear();
                continue;
            }
            now.Append(line).Append('\n');
        }
        if (title.Length > 0) yield return new GuideSection(guide, title, now.ToString().Trim());
    }

    private static Dictionary<string, (string, string)> Functions(string text)
    {
        var all = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in text.Split('\n').Select(l => Row().Match(l)).Where(m => m.Success))
            all[m.Groups[1].Value] = (m.Groups[2].Value.Replace("`", "").Trim(), Linked().Replace(m.Groups[3].Value.Trim(), "$1").Replace("`", ""));
        return all;
    }

    public IReadOnlyList<GuideSection> Sections => _sections;

    /// <summary>The titles, when nothing is asked. A title, or a piece of it, gives that part. Words give the parts that talk about all of them.</summary>
    public McpAnswer Guide(string words)
    {
        words = words.Trim();
        if (words.Length == 0) return new McpAnswer("Parts of the guides. Ask for one by its title.\n" + string.Join("\n", _sections.Select(s => $"{s.Guide}: {s.Title}")));
        GuideSection? one = _sections.FirstOrDefault(s => s.Title.Equals(words, StringComparison.OrdinalIgnoreCase) || $"{s.Guide}: {s.Title}".Equals(words, StringComparison.OrdinalIgnoreCase));
        if (one is not null) return new McpAnswer($"# {one.Title}\n\n{one.Text}");
        string[] each = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<GuideSection> found = [.. _sections.Where(s => each.All(w => s.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || s.Text.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => each.Count(w => s.Title.Contains(w, StringComparison.OrdinalIgnoreCase)))];
        if (found.Count == 0) return new McpAnswer($"No part of the guides has: {words}. Without words, this gives the titles.", Bad: true);
        if (found.Count == 1) return new McpAnswer($"# {found[0].Title}\n\n{found[0].Text}");
        var text = new StringBuilder("Parts that talk about it. Ask for one by its title.\n");
        foreach (GuideSection s in found.Take(MostFound))
        {
            string? line = s.Text.Split('\n').FirstOrDefault(l => each.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase)));
            text.Append($"\n{s.Guide}: {s.Title}\n  {(line is { Length: > 240 } ? line[..240] + "..." : line)}\n");
        }
        return new McpAnswer(text.ToString());
    }

    /// <summary>A function by its name, or the ones that have all the words in their name.</summary>
    public McpAnswer Function(string words)
    {
        string[] each = words.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (each.Length == 0) return new McpAnswer("Say a name, or words of it: ped weapon", Bad: true);
        List<string> names = [.. new[] { true, false }.SelectMany(c => OfferedFunctions.Of(c).Concat(OfferedFunctions.Idle(c))).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => each.All(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(n => n.Equals(words.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)];
        if (names.Count == 0) return new McpAnswer($"Scarlett has no function with that name: {words}. {OfferedFunctions.WhyNot(true, words.Trim()) ?? OfferedFunctions.WhyNot(false, words.Trim())}".Trim(), Bad: true);
        var text = new StringBuilder();
        foreach (string n in names.Take(MostFound))
        {
            text.Append(n).Append('\n');
            foreach ((bool client, string side) in new[] { (true, "client"), (false, "server") })
            {
                if (OfferedFunctions.WhyIdle(client, n) is { } idle) { text.Append($"  {side}: it does nothing. {idle}\n"); continue; }
                if (!OfferedFunctions.Of(client).Contains(n)) continue;
                (string how, string example) = _functions[client].GetValueOrDefault(n, ("", ""));
                text.Append($"  {side}: {(how.Length > 0 ? how : "see the guide")}\n");
                if (example.Length > 0) text.Append($"    example: {example}\n");
            }
        }
        if (names.Count > MostFound) text.Append($"... and {names.Count - MostFound} more: say more words\n");
        return new McpAnswer(text.ToString());
    }
}
