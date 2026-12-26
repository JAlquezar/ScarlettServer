using System.Text;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Import;

/// <summary>The functions that some Lua calls, found by reading its text. Nothing runs.</summary>
public static partial class LuaCalls
{
    private const RegexOptions Options = RegexOptions.CultureInvariant;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    [GeneratedRegex(@"(?<![\w.:])((?:Citizen\.)?[A-Z]\w+)\s*\(", Options, 2000)]
    private static partial Regex Call();
    [GeneratedRegex(@"\bfunction\s+([A-Z]\w+)\s*\(|^\s*([A-Z]\w+)\s*=(?!=)", Options | RegexOptions.Multiline, 2000)]
    private static partial Regex Made();
    [GeneratedRegex(@"\blocal\s+(?:function\s+)?([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)|\bfunction\b[^()\n]*\(([^()]*)\)|\bfor\s+([\w\s,]+?)\s+in\b", Options, 2000)]
    private static partial Regex Named();
    [GeneratedRegex(@"\b[A-Z]\w+\b", Options, 2000)]
    private static partial Regex Capital();

    /// <summary>The same text without comments, and with every string empty. Lines stay where they were.</summary>
    public static string Bare(string code)
    {
        var o = new StringBuilder(code.Length);
        for (int i = 0; i < code.Length;)
        {
            char c = code[i];
            bool comment = c == '-' && i + 1 < code.Length && code[i + 1] == '-';
            int at = comment ? i + 2 : i;
            if (at < code.Length && code[at] == '[' && Bracket(code, at) is int level and >= 0)
            {
                int end = code.IndexOf("]" + new string('=', level) + "]", at + level + 2, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + level + 2;
                if (!comment) o.Append("\"\"");
                o.Append('\n', code.AsSpan(i, end - i).Count('\n'));
                i = end;
            }
            else if (comment) { while (i < code.Length && code[i] != '\n') i++; }
            else if (c is '"' or '\'' or '`')
            {
                int end = i + 1;
                while (end < code.Length && code[end] != c && code[end] != '\n') end += code[end] == '\\' ? 2 : 1;
                o.Append(c).Append(c);
                i = Math.Min(end + 1, code.Length);
            }
            else { o.Append(c); i++; }
        }
        return o.ToString();
    }

    /// <summary>How many "=" a long bracket has, or -1 when it is not one.</summary>
    private static int Bracket(string code, int at)
    {
        int i = at + 1;
        while (i < code.Length && code[i] == '=') i++;
        return i < code.Length && code[i] == '[' ? i - at - 1 : -1;
    }

    /// <summary>The functions that this text makes for the others.</summary>
    public static IEnumerable<string> Defined(string bare) => Made().Matches(bare).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);

    private static IEnumerable<string> Locals(string bare) => Named().Matches(bare).SelectMany(m => Capital().Matches(m.Groups[1].Value + "," + m.Groups[2].Value + "," + m.Groups[3].Value)).Select(m => m.Value);

    /// <summary>Each function that it calls and is not its own, and whether it always looks first if it exists.</summary>
    public static Dictionary<string, bool> Find(string bare, IReadOnlySet<string> own)
    {
        var mine = new HashSet<string>(Locals(bare), StringComparer.Ordinal);
        return Call().Matches(bare).Select(m => m.Groups[1].Value).Distinct().Where(n => !own.Contains(n) && !mine.Contains(n)).ToDictionary(n => n, n => Asks(bare, n));
    }

    private static bool Asks(string bare, string name)
    {
        string n = Regex.Escape(name);
        return Regex.IsMatch(bare, $@"\b(?:type|pcall)\s*\(\s*(?:rawget\(_G,\s*)?{n}\b(?!\s*\()|\b(?:if|and|or|not)\s+{n}\b(?!\s*[(.:\[])|=\s*{n}\s*(?:or|and|$)", Options | RegexOptions.Multiline, Limit);
    }
}
