using System.Text;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Import;

/// <summary>The functions that some JavaScript calls, written as the Lua that <see cref="LuaCalls"/> reads. Nothing runs.</summary>
public static partial class JsCalls
{
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    // The names of the functions of the game have several letters. Those of a file made small by a tool have one or two.
    [GeneratedRegex(@"(?<![\w.$]|\bnew\s{1,8}|\bfunction\s{1,8})([A-Z][a-zA-Z0-9]{3,})\s*\(", Options, 2000)]
    private static partial Regex Call();
    [GeneratedRegex(@"\b(?:function\*?|class|const|let|var)\s+([A-Z]\w+)|(?<![\w.$])([A-Z]\w+)\s*(?:=(?!=)|=>)|[{,(]\s*([A-Z]\w+)\s*(?=[,})])", Options, 2000)]
    private static partial Regex Made();
    [GeneratedRegex(@"\btypeof\s+([A-Z]\w+)", Options, 2000)]
    private static partial Regex Asked();
    private static readonly HashSet<string> Language = new(StringComparer.Ordinal)
    {
        "Object", "Array", "Number", "String", "Boolean", "Symbol", "BigInt", "Date", "Error", "TypeError", "RangeError", "SyntaxError", "ReferenceError", "RegExp",
        "Promise", "Proxy", "Function", "ArrayBuffer", "Uint8Array", "WeakMap", "Wait",
    };

    /// <summary>The same text without comments, strings or regular expressions.</summary>
    public static string Bare(string code)
    {
        var o = new StringBuilder(code.Length);
        char last = '\n';  // the last one that says something, to know if a bar divides or begins an expression
        for (int i = 0; i < code.Length;)
        {
            char c = code[i], next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c == '/' && next == '/') { while (i < code.Length && code[i] != '\n') i++; continue; }
            if (c == '/' && next == '*') { int end = code.IndexOf("*/", i + 2, StringComparison.Ordinal); i = end < 0 ? code.Length : end + 2; continue; }
            if (c is '"' or '\'' or '`' || (c == '/' && "\n(,=:[!&|?{};+".Contains(last)))
            {
                i = End(code, i);
                o.Append("\"\"");
                last = '"';
                continue;
            }
            o.Append(c);
            if (!char.IsWhiteSpace(c)) last = c;
            i++;
        }
        return o.ToString();
    }

    private static int End(string code, int from)
    {
        char mark = code[from];
        bool set = false;  // inside [ ] a bar does not end the expression
        for (int i = from + 1; i < code.Length; i++)
        {
            char c = code[i];
            if (c == '\\') { i++; continue; }
            if (mark == '/' && c is '[' or ']') set = c == '[';
            if (c == mark && !(mark == '/' && set)) return i + 1;
            if (c == '\n' && mark != '`') return i;
        }
        return code.Length;
    }

    public static string AsLua(string code, bool onlyWhatItMakes)
    {
        string bare = Bare(code);
        var made = Made().Matches(bare).Select(m => m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value).ToHashSet(StringComparer.Ordinal);
        var asked = Asked().Matches(bare).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        IEnumerable<string> lines = made.Select(n => n + " = 0");
        if (!onlyWhatItMakes)
            lines = lines.Concat(Call().Matches(bare).Select(m => m.Groups[1].Value).Distinct().Where(n => !made.Contains(n) && !Language.Contains(n)).Select(n => asked.Contains(n) ? $"if {n} then {n}() end" : n + "()"));
        return string.Join('\n', lines);
    }
}
