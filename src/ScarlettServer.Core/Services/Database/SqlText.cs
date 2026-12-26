using System.Text;

namespace ScarlettServer.Services.Database;

public enum SqlKind { Word, Name, Text, Number, Symbol, Parameter }

/// <param name="Value">What it means: a name without its quotes, a text without its escapes.</param>
/// <param name="Gap">There was a blank or a comment before it. The columns of a query are called as they were written.</param>
public readonly record struct SqlToken(SqlKind Kind, string Raw, string Value, bool Gap)
{
    public bool Is(string word) => Kind == SqlKind.Word && word.Equals(Raw, StringComparison.OrdinalIgnoreCase);
    public bool Is(char symbol) => Kind == SqlKind.Symbol && Raw.Length == 1 && Raw[0] == symbol;
    public bool IsName => Kind is SqlKind.Name or SqlKind.Word;
    public static SqlToken Word(string text, bool gap = true) => new(SqlKind.Word, text, text, gap);
    public static SqlToken Sign(string text, bool gap = false) => new(SqlKind.Symbol, text, text, gap);
}

/// <summary>Reads SQL as MySQL writes it, in pieces, so that nothing inside a text or a comment is ever taken for code.</summary>
public static class SqlText
{
    private static readonly string[] Long = ["<=>", "->>", "&&", "||", "<=", ">=", "<>", "!=", ":=", "->", "<<", ">>"];

    /// <summary>The statements, each with its pieces and without its semicolon.</summary>
    public static List<List<SqlToken>> Split(string sql)
    {
        var all = new List<List<SqlToken>>();
        var now = new List<SqlToken>();
        foreach (SqlToken t in Read(sql))
        {
            if (!t.Is(';')) { now.Add(t); continue; }
            if (now.Count > 0) all.Add(now);
            now = [];
        }
        if (now.Count > 0) all.Add(now);
        return all;
    }

    public static IEnumerable<SqlToken> Read(string s)
    {
        int i = 0;
        bool gap = false;
        while (i < s.Length)
        {
            char c = s[i], next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (char.IsWhiteSpace(c)) { gap = true; i++; continue; }
            if (c == '#' || c == '-' && next == '-' && (i + 2 >= s.Length || char.IsWhiteSpace(s[i + 2]) || s[i + 2] == '-'))
            {
                int end = s.IndexOf('\n', i);
                i = end < 0 ? s.Length : end + 1;
                gap = true;
                continue;
            }
            if (c == '/' && next == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 2;
                gap = true;
                continue;
            }
            int from = i;
            SqlToken t;
            if (c is '\'' or '"' or '`')
            {
                string value = Quoted(s, ref i);
                t = new SqlToken(c == '`' ? SqlKind.Name : SqlKind.Text, s[from..i], value, gap);
            }
            else if (char.IsAsciiDigit(c) || c == '.' && char.IsAsciiDigit(next) && !After(s, i))
            {
                i++;
                while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '.' || s[i] is '+' or '-' && s[i - 1] is 'e' or 'E' && !s[from..i].StartsWith("0x", StringComparison.OrdinalIgnoreCase))) i++;
                bool name = s.AsSpan(from, i - from).IndexOfAnyExcept("0123456789.eExXabcdfABCDF+-") >= 0;  // a table may be called 2fast
                while (name && i < s.Length && IsWord(s[i])) i++;
                t = new SqlToken(name ? SqlKind.Word : SqlKind.Number, s[from..i], s[from..i], gap);
            }
            else if (IsWord(c) || c == '@' && next == '@')
            {
                i += c == '@' ? 2 : 1;
                while (i < s.Length && IsWord(s[i])) i++;
                t = SqlToken.Word(s[from..i], gap);
            }
            else if (c == '?')
            {
                i += next == '?' ? 2 : 1;
                t = new SqlToken(SqlKind.Parameter, s[from..i], "", gap);
            }
            else if (c is '@' or ':' && IsWord(next) && !char.IsAsciiDigit(next))
            {
                i++;
                while (i < s.Length && IsWord(s[i])) i++;
                t = new SqlToken(SqlKind.Parameter, s[from..i], s[(from + 1)..i], gap);
            }
            else
            {
                string? sign = Long.FirstOrDefault(l => string.CompareOrdinal(s, from, l, 0, l.Length) == 0);
                i += sign?.Length ?? 1;
                t = SqlToken.Sign(s[from..i], gap);
            }
            gap = false;
            yield return t;
        }
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';
    private static bool After(string s, int i) => i > 0 && (IsWord(s[i - 1]) || s[i - 1] is '`' or '"');

    private static string Quoted(string s, ref int i)
    {
        char quote = s[i++];
        var text = new StringBuilder();
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c == quote)
            {
                if (i + 1 >= s.Length || s[i + 1] != quote) { i++; return text.ToString(); }
                text.Append(quote);
                i++;
            }
            else if (c == '\\' && quote != '`' && i + 1 < s.Length)
            {
                char e = s[++i];
                text.Append(e switch { 'n' => "\n", 'r' => "\r", 't' => "\t", 'b' => "\b", 'Z' => "\x1a", '0' => "\0", '%' => "\\%", '_' => "\\_", _ => e.ToString() });
            }
            else text.Append(c);
        }
        throw new SqlException($"a {quote} was opened and never closed");
    }

    /// <summary>The pieces between two brackets that start at that place, without them, and the place after the last one.</summary>
    public static (List<SqlToken> Inside, int After) Brackets(IReadOnlyList<SqlToken> all, int open)
    {
        int depth = 0;
        for (int i = open; i < all.Count; i++)
        {
            if (all[i].Is('(')) depth++;
            else if (all[i].Is(')') && --depth == 0) return (all.Skip(open + 1).Take(i - open - 1).ToList(), i + 1);
        }
        throw new SqlException("a ( was opened and never closed");
    }

    /// <summary>Splits at the commas that are not inside brackets.</summary>
    public static List<List<SqlToken>> Commas(IEnumerable<SqlToken> all)
    {
        var parts = new List<List<SqlToken>> { new() };
        int depth = 0;
        foreach (SqlToken t in all)
        {
            if (t.Is('(')) depth++;
            else if (t.Is(')')) depth--;
            if (depth == 0 && t.Is(',')) parts.Add([]);
            else parts[^1].Add(t);
        }
        return parts;
    }

    /// <summary>The place of a word outside brackets, or -1.</summary>
    public static int Find(IReadOnlyList<SqlToken> all, string word, int from = 0)
    {
        int depth = 0;
        for (int i = from; i < all.Count; i++)
        {
            if (all[i].Is('(')) depth++;
            else if (all[i].Is(')')) depth--;
            else if (depth == 0 && all[i].Is(word)) return i;
        }
        return -1;
    }
}

public sealed class SqlException(string message) : Exception(message);
