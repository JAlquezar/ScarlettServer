using System.Collections.Concurrent;

namespace ScarlettServer.Services.Database;

/// <param name="Made">It was added here: what it answers is not what the script asked.</param>
/// <param name="MayExist">"IF NOT EXISTS" for something that SQLite cannot say.</param>
/// <param name="Change">SQLite has no words for it: the session does it by itself.</param>
public sealed record SqliteStatement(List<SqlToken> Tokens, bool Made = false, bool MayExist = false, ColumnChange? Change = null);

/// <summary>
/// The resources of FiveM are written for MySQL. This says the same in SQLite: over the pieces of the statement, never over its text.
/// The functions of MySQL that SQLite lacks are in <see cref="SqliteFunctions"/>; what neither covers fails with the message of SQLite.
/// </summary>
public static partial class MySqlToSqlite
{
    private const int Remembered = 1000;
    private static readonly ConcurrentDictionary<string, List<SqliteStatement>> Known = new(StringComparer.Ordinal);

    public static List<SqliteStatement> Translate(string sql)
    {
        if (Known.TryGetValue(sql, out List<SqliteStatement>? done)) return done;
        done = TranslateAll(SqlText.Split(sql));
        if (Known.Count >= Remembered) Known.Clear();  // a script that writes the values inside the text makes a new one each time
        if (sql.Length < 8192) Known[sql] = done;
        return done;
    }

    private static List<SqliteStatement> TranslateAll(List<List<SqlToken>> statements)
    {
        JoinLateKeys(statements);
        var all = new List<SqliteStatement>();
        foreach (List<SqlToken> s in statements) all.AddRange(One(s));
        return all;
    }

    private static IEnumerable<SqliteStatement> One(List<SqlToken> s)
    {
        if (s.Count == 0) return [];
        FreeWords(s);
        SqlToken second = s.Count > 1 ? s[1] : default;
        switch (s[0].Raw.ToUpperInvariant())
        {
            case "CREATE" when second.Is("TABLE") || second.Is("TEMPORARY"): return CreateTable(s);
            case "CREATE" when second.Is("INDEX") || second.Is("UNIQUE") || second.Is("FULLTEXT"): return [CreateIndex(s)];
            case "CREATE" when second.Is("DATABASE") || second.Is("SCHEMA"): return [];
            case "ALTER" when second.Is("TABLE"): return AlterTable(s);
            case "DROP" when second.Is("INDEX"): return SqlText.Find(s, "ON") is > 0 and var on ? [DropIndex(s[on + 1], s[on - 1])] : [new SqliteStatement(Common(s))];
            case "USE" or "LOCK" or "UNLOCK" or "FLUSH" or "GRANT" or "OPTIMIZE" or "DELIMITER": return [];
            case "ANALYZE" when second.Is("TABLE"): return [];
            case "SET": return Setting(s);
            case "START": return [Say("BEGIN")];
            case "TRUNCATE": return [new SqliteStatement([.. Words("DELETE FROM"), .. s.Skip(second.Is("TABLE") ? 2 : 1)])];
            case "SHOW" or "DESCRIBE" or "DESC": return Show(s) is { } shown ? [shown] : [new SqliteStatement(Common(s))];
            case "INSERT" or "REPLACE": return [new SqliteStatement(Insert(Common(s)))];
            case "UPDATE" or "DELETE": return [new SqliteStatement(Change(Common(s)))];
            default: return [new SqliteStatement(Common(s))];
        }
    }

    /// <summary>Words that MySQL lets be the name of a column, and SQLite keeps for itself.</summary>
    private static void FreeWords(List<SqlToken> s)
    {
        if (s[0].Is("BEGIN") || s[0].Is("COMMIT") || s[0].Is("ROLLBACK")) return;
        for (int i = 1; i < s.Count; i++)
            if (s[i].Is("TRANSACTION") || s[i].Is("DEFERRABLE") || s[i].Is("NOTHING") && !s[i - 1].Is("DO")) s[i] = s[i] with { Kind = SqlKind.Name };
    }

    private static List<SqlToken> Words(string text) => SqlText.Read(text).ToList();
    private static SqliteStatement Say(string text, bool made = false) => new(Words(text), made);

    private static IEnumerable<SqliteStatement> Setting(List<SqlToken> s)
    {
        if (s.Count > 3 && s[1].Is("FOREIGN_KEY_CHECKS")) yield return Say($"PRAGMA foreign_keys = {(s[3].Raw == "0" ? 0 : 1)}");
    }

    private static SqliteStatement? Show(List<SqlToken> s)
    {
        bool describe = !s[0].Is("SHOW");
        int like = SqlText.Find(s, "LIKE");
        List<SqlToken> tail = like > 0 ? [SqlToken.Word("LIKE"), s[like + 1] with { Gap = true }] : [];
        if (!describe && s.Any(t => t.Is("TABLES")))
            return new SqliteStatement([.. Words($"SELECT name AS `Tables` FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' {(like > 0 ? "AND name" : "")}"), .. tail, .. Words("ORDER BY name")]);
        if (!describe && s.Any(t => t.Is("DATABASES") || t.Is("SCHEMAS"))) return Say("SELECT DATABASE() AS `Database`");
        if (!describe && s.Any(t => t.Is("VARIABLES"))) return new SqliteStatement([.. Words($"SELECT * FROM (SELECT 'version' AS Variable_name, VERSION() AS Value){(like > 0 ? " WHERE Variable_name" : "")}"), .. tail]);
        if (!describe && s.Count > 3 && s[1].Is("CREATE") && s[2].Is("TABLE"))
            return new SqliteStatement([.. Words("SELECT name AS `Table`, sql AS `Create Table` FROM sqlite_master WHERE type = 'table' AND name ="), new SqlToken(SqlKind.Text, "", s[3].Value, true), .. Words(" COLLATE NOCASE")]);
        int from = Math.Max(SqlText.Find(s, "FROM"), SqlText.Find(s, "IN"));
        SqlToken table = describe && s.Count > 1 ? s[^1] : from > 0 && from + 1 < s.Count ? s[from + 1] : default;
        if (table.Raw is null) return null;
        SqlToken text = new(SqlKind.Text, "", table.Value, false);
        int where = SqlText.Find(s, "WHERE");
        SqliteStatement Asked(string select, string order, string named)
        {
            List<SqlToken> filter = like > 0 ? [.. Words($" WHERE {named}"), .. tail] : where > 0 ? Common(s.Skip(where).ToList()) : [];
            return new SqliteStatement([.. Words($"SELECT * FROM ({select} WHERE TABLE_NAME ="), text with { Gap = true }, .. Words($" COLLATE NOCASE {order})"), .. filter]);
        }
        if (!describe && s.Any(t => t.Is("INDEX") || t.Is("INDEXES") || t.Is("KEYS")))
            return Asked("SELECT TABLE_NAME AS `Table`, NON_UNIQUE AS Non_unique, INDEX_NAME AS Key_name, SEQ_IN_INDEX AS Seq_in_index, COLUMN_NAME AS Column_name, INDEX_TYPE AS Index_type FROM scarlett_schema_statistics", "ORDER BY INDEX_NAME, SEQ_IN_INDEX", "Key_name");
        if (!describe && !s.Any(t => t.Is("COLUMNS") || t.Is("FIELDS"))) return null;
        if (describe && s.Count > 2 && !s[1].Is("TABLE")) (text, tail, like) = (text with { Value = s[1].Value }, [SqlToken.Word("LIKE"), new SqlToken(SqlKind.Text, "", s[2].Value, true)], 1);  // DESCRIBE a b
        return Asked($"SELECT COLUMN_NAME AS Field, COLUMN_TYPE AS Type, {(s.Any(t => t.Is("FULL")) ? "COLLATION_NAME AS Collation, " : "")}IS_NULLABLE AS `Null`, COLUMN_KEY AS `Key`, COLUMN_DEFAULT AS `Default`, EXTRA AS Extra FROM scarlett_schema_columns", "ORDER BY ORDINAL_POSITION", "Field");
    }

    // ---------------------------------------------------------------- everywhere

    private static readonly HashSet<string> Left = new(StringComparer.OrdinalIgnoreCase) { "SQL_CALC_FOUND_ROWS", "HIGH_PRIORITY", "LOW_PRIORITY", "DELAYED", "QUICK", "STRAIGHT_JOIN", "BINARY", "UNSIGNED", "ZEROFILL" };
    private static readonly Dictionary<string, string> Renamed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RLIKE"] = "REGEXP", ["DIV"] = "/", ["JSON_ARRAYAGG"] = "json_group_array", ["JSON_OBJECTAGG"] = "json_group_object", ["JSON_VALUE"] = "json_extract",
        ["JSON_MERGE_PATCH"] = "json_patch", ["JSON_TYPE"] = "scarlett_json_type", ["FORMAT"] = "scarlett_format", ["LAST_INSERT_ID"] = "last_insert_rowid", ["ROW_COUNT"] = "changes", ["SUBSTRING"] = "substr", ["MID"] = "substr",
    };

    private static List<SqlToken> Common(IReadOnlyList<SqlToken> s)
    {
        var o = new List<SqlToken>(s.Count);
        for (int i = 0; i < s.Count; i++)
        {
            SqlToken t = s[i], next = i + 1 < s.Count ? s[i + 1] : default, before = o.Count > 0 ? o[^1] : default;
            bool call = next.Raw is "(" && t.Kind == SqlKind.Word, inside = before.Raw is ".";
            if (t.Kind == SqlKind.Text)
            {
                o.Add(t);
                if (before.Is("LIKE") && (t.Value.Contains("\\%") || t.Value.Contains("\\_"))) o.AddRange([SqlToken.Word("ESCAPE"), new SqlToken(SqlKind.Text, "", "\\", true)]);
                continue;
            }
            if (t.Kind == SqlKind.Symbol)
            {
                if (t.Raw is "->" or "->>" && next.Kind == SqlKind.Text && o.Count > 0)
                {
                    // data->'$.a', that SQLite only has in its newest versions
                    int start = Operand(o);
                    List<SqlToken> what = o.GetRange(start, o.Count - start);
                    o.RemoveRange(start, o.Count - start);
                    o.AddRange([SqlToken.Word("json_extract"), SqlToken.Sign("("), .. what, SqlToken.Sign(","), next, SqlToken.Sign(")")]);
                    i++;
                    continue;
                }
                o.Add(t.Raw switch { "&&" => SqlToken.Word("AND"), "||" => SqlToken.Word("OR"), "<=>" => SqlToken.Word("IS"), "!" => SqlToken.Word("NOT"), _ => t });
                continue;
            }
            if (t.Kind != SqlKind.Word || inside) { o.Add(t); continue; }

            if (t.Is("CURRENT_TIMESTAMP") || t.Is("LOCALTIMESTAMP") || t.Is("LOCALTIME") || t.Is("CURRENT_DATE") || t.Is("CURRENT_TIME") || call && t.Is("NOW"))
            {
                if (call) i = SqlText.Brackets(s, i + 1).After - 1;
                o.AddRange([SqlToken.Word(t.Is("CURRENT_DATE") ? "curdate" : t.Is("CURRENT_TIME") ? "curtime" : "now", t.Gap), SqlToken.Sign("("), SqlToken.Sign(")")]);
                continue;
            }
            if (t.Is("INTERVAL") && before.Raw is "+" or "-" && Interval(s, i, out List<SqlToken> amount, out string unit, out int after))
            {
                // a + INTERVAL 1 DAY: the operand is what was just written.
                bool minus = before.Raw == "-";
                o.RemoveAt(o.Count - 1);
                int start = Operand(o);
                List<SqlToken> what = o.GetRange(start, o.Count - start);
                o.RemoveRange(start, o.Count - start);
                o.AddRange(Moved(what, amount, unit, minus));
                i = after - 1;
                continue;
            }
            if (call && (t.Is("DATE_ADD") || t.Is("DATE_SUB") || t.Is("ADDDATE") || t.Is("SUBDATE")))
            {
                (List<SqlToken> inner, int end) = SqlText.Brackets(s, i + 1);
                List<List<SqlToken>> parts = SqlText.Commas(inner);
                if (parts.Count == 2 && parts[1].Count > 0)
                {
                    bool named = parts[1][0].Is("INTERVAL") && Interval(parts[1], 0, out amount, out unit, out _);
                    o.AddRange(named ? Moved(Common(parts[0]), Interval(parts[1]).Amount, Interval(parts[1]).Unit, t.Raw.EndsWith("SUB", StringComparison.OrdinalIgnoreCase) || t.Is("SUBDATE"))
                        : Moved(Common(parts[0]), Common(parts[1]), "DAY", t.Is("SUBDATE")));
                    i = end - 1;
                    continue;
                }
            }
            if (call && (t.Is("TIMESTAMPDIFF") || t.Is("TIMESTAMPADD") || t.Is("EXTRACT")) && i + 2 < s.Count)
            {
                // The unit is a bare word there: as a text it is one more argument.
                o.AddRange([t, s[i + 1], new SqlToken(SqlKind.Text, "", s[i + 2].Raw.ToUpperInvariant(), false)]);
                i += 2;
                if (t.Is("EXTRACT") && i + 1 < s.Count && s[i + 1].Is("FROM")) { o.Add(SqlToken.Sign(",")); i++; }
                continue;
            }
            if (call && t.Is("GROUP_CONCAT"))
            {
                (List<SqlToken> inner, int end) = SqlText.Brackets(s, i + 1);
                int sep = SqlText.Find(inner, "SEPARATOR"), order = SqlText.Find(inner, "ORDER");
                o.AddRange([t, SqlToken.Sign("("), .. Common(inner.Take(order >= 0 ? order : sep >= 0 ? sep : inner.Count).ToList())]);
                if (sep >= 0) o.AddRange([SqlToken.Sign(","), inner[sep + 1]]);
                o.Add(SqlToken.Sign(")"));
                i = end - 1;
                continue;
            }
            if (call && (t.Is("TRIM") || t.Is("POSITION")))
            {
                // TRIM(LEADING '0' FROM a), POSITION('b' IN a)
                (List<SqlToken> inner, int end) = SqlText.Brackets(s, i + 1);
                int split = SqlText.Find(inner, t.Is("TRIM") ? "FROM" : "IN");
                if (split > 0)
                {
                    bool left = inner[0].Is("LEADING"), right = inner[0].Is("TRAILING"), side = left || right || inner[0].Is("BOTH");
                    List<SqlToken> what = inner.Skip(side ? 1 : 0).Take(split - (side ? 1 : 0)).ToList(), whole = Common(inner.Skip(split + 1).ToList());
                    o.AddRange(t.Is("TRIM") ? [SqlToken.Word(left ? "ltrim" : right ? "rtrim" : "trim", t.Gap), SqlToken.Sign("("), .. whole, .. what.Count > 0 ? [SqlToken.Sign(","), .. Common(what)] : Array.Empty<SqlToken>(), SqlToken.Sign(")")]
                        : [SqlToken.Word("locate", t.Gap), SqlToken.Sign("("), .. Common(what), SqlToken.Sign(","), .. whole, SqlToken.Sign(")")]);
                    i = end - 1;
                    continue;
                }
            }
            if (call && (t.Is("LEFT") || t.Is("RIGHT") || t.Is("INSERT"))) { o.Add(t with { Kind = SqlKind.Name, Value = t.Raw.ToLowerInvariant() }); continue; }
            if (call && (t.Is("CAST") || t.Is("CONVERT")))
            {
                (List<SqlToken> inner, int end) = SqlText.Brackets(s, i + 1);
                int as_ = SqlText.Find(inner, "AS"), using_ = SqlText.Find(inner, "USING");
                List<List<SqlToken>> parts = SqlText.Commas(inner);
                (List<SqlToken> what, List<SqlToken> type) = as_ > 0 ? (inner.Take(as_).ToList(), inner.Skip(as_ + 1).ToList()) : using_ > 0 ? (inner.Take(using_).ToList(), Words("CHAR")) : (parts[0], parts.Count > 1 ? parts[1] : Words("CHAR"));
                if (type[0].Is("JSON")) o.AddRange([SqlToken.Word("json", t.Gap), SqlToken.Sign("("), .. Common(what), SqlToken.Sign(")")]);
                else o.AddRange([SqlToken.Word("CAST", t.Gap), SqlToken.Sign("("), .. Common(what), SqlToken.Word("AS"), SqlToken.Word(CastTo(type[0].Raw)), SqlToken.Sign(")")]);
                i = end - 1;
                continue;
            }
            if (t.Is("COLLATE") || t.Raw.StartsWith("_utf8", StringComparison.OrdinalIgnoreCase) && next.Kind == SqlKind.Text)
            {
                if (!t.Is("COLLATE")) continue;
                i++;
                if (next.Value.EndsWith("_bin", StringComparison.OrdinalIgnoreCase)) o.AddRange([t, SqlToken.Word("BINARY")]);
                continue;
            }
            if ((t.Is("USE") || t.Is("FORCE") || t.Is("IGNORE")) && (next.Is("INDEX") || next.Is("KEY")) && i + 2 < s.Count && s[i + 2].Is('(')) { i = SqlText.Brackets(s, i + 2).After - 1; continue; }
            if (t.Is("FOR") && next.Is("UPDATE")) { i++; continue; }
            if (t.Is("LOCK") && next.Is("IN")) { i += 3; continue; }
            if (t.Is("FROM") && next.Is("DUAL")) { i++; continue; }
            if (t.Is("INFORMATION_SCHEMA") && next.Raw is "." && i + 2 < s.Count)
            {
                i += 2;
                o.Add(SqlToken.Word("scarlett_schema_" + s[i].Value.ToLowerInvariant()));
                continue;
            }
            if (t.Is("DEFAULT") && before.Raw is "(" or "," && next.Raw is "," or ")") { o.Add(SqlToken.Word("NULL", t.Gap)); continue; }
            if (!call && Left.Contains(t.Raw)) continue;
            o.Add(Renamed.TryGetValue(t.Raw, out string? other) && (call || other is "REGEXP" or "/") ? SqlToken.Word(other, t.Gap) : t);
        }
        return o;
    }

    private static string CastTo(string type) => type.ToUpperInvariant() switch
    {
        "SIGNED" or "UNSIGNED" or "INT" or "INTEGER" or "BIGINT" => "INTEGER", "DECIMAL" or "DOUBLE" or "FLOAT" or "REAL" => "REAL", "BINARY" => "BLOB", _ => "TEXT",
    };

    private static (List<SqlToken> Amount, string Unit) Interval(IReadOnlyList<SqlToken> s) => Interval(s, 0, out var amount, out string unit, out _) ? (amount, unit) : ([], "DAY");

    private static bool Interval(IReadOnlyList<SqlToken> s, int at, out List<SqlToken> amount, out string unit, out int after)
    {
        (amount, unit, after) = ([], "", at);
        int depth = 0;
        for (int i = at + 1; i < s.Count; i++)
        {
            if (s[i].Is('(')) depth++;
            else if (s[i].Is(')')) depth--;
            else if (depth == 0 && s[i].Kind == SqlKind.Word && s[i].Raw.ToUpperInvariant() is "SECOND" or "MINUTE" or "HOUR" or "DAY" or "MICROSECOND" or "WEEK" or "MONTH" or "QUARTER" or "YEAR")
            {
                (amount, unit, after) = (Common(s.Skip(at + 1).Take(i - at - 1).ToList()), s[i].Raw.ToUpperInvariant(), i + 1);
                return amount.Count > 0;
            }
        }
        return false;
    }

    private static List<SqlToken> Moved(List<SqlToken> what, List<SqlToken> amount, string unit, bool minus) =>
    [
        SqlToken.Word("scarlett_date_add"), SqlToken.Sign("("), .. what, SqlToken.Sign(","), SqlToken.Sign(minus ? "-" : "+"), SqlToken.Sign("("), .. amount, SqlToken.Sign(")"),
        SqlToken.Sign(","), new SqlToken(SqlKind.Text, "", unit, false), SqlToken.Sign(")"),
    ];

    /// <summary>Where the last operand begins: a value, a.b, or something with its brackets.</summary>
    private static int Operand(List<SqlToken> o)
    {
        int i = o.Count - 1;
        if (i >= 0 && o[i].Is(')'))
        {
            for (int depth = 0; i >= 0; i--)
            {
                if (o[i].Is(')')) depth++;
                else if (o[i].Is('(') && --depth == 0) break;
            }
            if (i > 0 && o[i - 1].IsName && !o[i].Gap) i--;
        }
        while (i >= 2 && o[i - 1].Is('.')) i -= 2;
        return Math.Max(i, 0);
    }

    // ---------------------------------------------------------------- writing rows

    private static List<SqlToken> Insert(List<SqlToken> s)
    {
        bool replace = s[0].Is("REPLACE");
        int at = 1;
        var o = new List<SqlToken> { s[0] };
        if (at < s.Count && s[at].Is("IGNORE")) { o.AddRange([SqlToken.Word("OR"), SqlToken.Word("IGNORE")]); at++; }
        o.Add(SqlToken.Word("INTO"));
        if (at < s.Count && s[at].Is("INTO")) at++;
        int set = SqlText.Find(s, "SET", at), values = SqlText.Find(s, "VALUES", at), value = SqlText.Find(s, "VALUE", at), select = SqlText.Find(s, "SELECT", at), twice = SqlText.Find(s, "DUPLICATE", at);
        int end = twice > 0 ? twice - 1 : s.Count;
        if (value > 0 && values < 0) s[values = value] = SqlToken.Word("VALUES");
        if (set > 0 && set < end && values < 0 && select < 0)
        {
            // INSERT INTO t SET a = 1, b = 2
            List<List<SqlToken>> pairs = SqlText.Commas(s.Skip(set + 1).Take(end - set - 1));
            List<SqlToken> names = [], given = [];
            foreach (List<SqlToken> p in pairs)
            {
                if (names.Count > 0) { names.Add(SqlToken.Sign(",")); given.Add(SqlToken.Sign(",")); }
                int equal = p.FindIndex(t => t.Is('='));
                if (equal < 1) throw new SqlException("INSERT ... SET needs column = value");
                names.Add(p[equal - 1]);
                given.AddRange(p.Skip(equal + 1));
            }
            o.AddRange([.. s.Skip(at).Take(set - at), SqlToken.Sign("(", true), .. names, SqlToken.Sign(")"), SqlToken.Word("VALUES"), SqlToken.Sign("("), .. given, SqlToken.Sign(")")]);
        }
        else if (values > 0 && values + 3 == end && s[values + 1].Is('(') && s[values + 2].Is(')'))
            o.AddRange([.. s.Skip(at).Take(values - at).Where(t => !t.Is('(') && !t.Is(')')), SqlToken.Word("DEFAULT"), SqlToken.Word("VALUES")]);
        else o.AddRange(s.Skip(at).Take(end - at));
        if (twice < 0 || replace) return o;

        // ON DUPLICATE KEY UPDATE a = VALUES(a), b = b + 1
        if (select > 0) o.AddRange(Words(SqlText.Find(s, "WHERE", select) is > 0 and var w && w < end ? "" : " WHERE true"));
        o.AddRange(Words(" ON CONFLICT DO UPDATE SET"));
        for (int i = twice + 3; i < s.Count; i++)
        {
            if (s[i].Is("VALUES") && i + 3 < s.Count && s[i + 1].Is('(') && s[i + 3].Is(')'))
            {
                o.AddRange([SqlToken.Word("excluded"), SqlToken.Sign("."), s[i + 2] with { Gap = false }]);
                i += 3;
            }
            else o.Add(s[i]);
        }
        return o;
    }

    /// <summary>UPDATE t SET t.a = 1, and the LIMIT of UPDATE and DELETE.</summary>
    private static List<SqlToken> Change(List<SqlToken> s)
    {
        bool update = s[0].Is("UPDATE");
        if (update && s.Count > 1 && s[1].Is("IGNORE")) s.Insert(1, SqlToken.Word("OR"));
        int set = update ? SqlText.Find(s, "SET") : -1, where = SqlText.Find(s, "WHERE"), limit = SqlText.Find(s, "LIMIT");
        if (update && set > 0)
            for (int i = set + 1; i + 3 < (where > 0 ? where : s.Count); i++)
                if ((s[i - 1].Is("SET") || s[i - 1].Is(',')) && s[i].IsName && s[i + 1].Is('.') && s[i + 3].Is('='))
                {
                    s[i + 2] = s[i + 2] with { Gap = true };
                    s.RemoveRange(i, 2);
                    where -= where > 0 ? 2 : 0;
                    limit -= limit > 0 ? 2 : 0;
                }
        if (limit < 0) return s;
        int from = update ? 1 + (s[1].Is("OR") ? 2 : 0) : SqlText.Find(s, "FROM") + 1, order = SqlText.Find(s, "ORDER"), tail = where > 0 ? where : order > 0 ? order : limit;
        List<SqlToken> table = s.Skip(from).Take((update ? set : tail) - from).ToList();
        return [.. s.Take(tail), .. Words(" WHERE rowid IN (SELECT rowid FROM"), .. table.Select((t, i) => i == 0 ? t with { Gap = true } : t), .. s.Skip(tail), SqlToken.Sign(")")];
    }
}
