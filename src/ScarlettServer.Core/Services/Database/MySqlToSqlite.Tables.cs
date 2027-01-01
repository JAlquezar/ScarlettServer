namespace ScarlettServer.Services.Database;

/// <summary>Tables: the part in which MySQL and SQLite look less alike.</summary>
public static partial class MySqlToSqlite
{
    private static readonly HashSet<string> TableLines = new(StringComparer.OrdinalIgnoreCase) { "PRIMARY", "KEY", "INDEX", "UNIQUE", "CONSTRAINT", "FOREIGN", "CHECK", "FULLTEXT", "SPATIAL" };

    private static IEnumerable<SqliteStatement> CreateTable(List<SqlToken> s)
    {
        int open = s.FindIndex(t => t.Is('('));
        if (open < 0 || SqlText.Find(s.Take(open).ToList(), "AS") > 0) return [new SqliteStatement(Common(s))];  // CREATE TABLE a AS SELECT
        SqlToken table = s[open - 1];
        List<List<SqlToken>> lines = SqlText.Commas(SqlText.Brackets(s, open).Inside).Where(l => l.Count > 0).ToList();
        SqlToken? counter = lines.FirstOrDefault(l => !IsTableLine(l) && l.Any(t => t.Is("AUTO_INCREMENT") || t.Is("AUTOINCREMENT")) || IsRowNumber(l)) is { } c ? c[0] : null;
        List<List<SqlToken>> made = [];
        List<SqliteStatement> after = [];
        foreach (List<SqlToken> line in lines)
        {
            if (!IsTableLine(line))
            {
                made.Add(Column(line, counter is { } n && Same(n, line[0]), counter is not null, out bool touched));
                if (touched) after.Add(Touch(table, line[0]));
            }
            else if (TableLine(table, line, counter, after) is { } kept) made.Add(kept);
        }
        List<SqlToken> all = [.. s.Take(open + 1)];
        for (int i = 0; i < made.Count; i++) { if (i > 0) all.Add(SqlToken.Sign(",")); all.AddRange(made[i]); }
        all.Add(SqlToken.Sign(")"));
        return [new SqliteStatement(all), .. after];
    }

    private static bool IsTableLine(List<SqlToken> l) => l[0].Kind == SqlKind.Word && TableLines.Contains(l[0].Raw) && !(l.Count > 1 && l[0].Is("KEY") && l[1].Is("VARCHAR"));
    /// <summary>What a resource written for SQLite says. There that column gives numbers by itself, so it is a counter too.</summary>
    private static bool IsRowNumber(List<SqlToken> l) => l.Count > 3 && !IsTableLine(l) && l[1].Is("INTEGER") && l[2].Is("PRIMARY") && l[3].Is("KEY");
    private static bool Same(SqlToken a, SqlToken b) => a.Value.Equals(b.Value, StringComparison.OrdinalIgnoreCase);

    private static List<SqlToken> Column(List<SqlToken> l, bool counts, bool otherCounts, out bool touched)
    {
        touched = false;
        SqlToken name = l[0] with { Kind = SqlKind.Name };
        if (counts) return [name, .. Words(" INTEGER PRIMARY KEY AUTOINCREMENT")];
        string type = l.Count > 1 ? l[1].Raw.ToLowerInvariant() : "";
        int i = 2;
        List<SqlToken> size = [];
        if (i < l.Count && l[i].Is('(')) (size, i) = SqlText.Brackets(l, i);
        // The type says how a value is kept, and later how it is given to the script.
        string kept = type switch { "enum" or "set" or "json" or "point" or "geometry" => type + "_text", "bool" or "boolean" => "tinyint(1)", "integer" => "int", _ => type };
        if (kept == type && size.Count > 0) kept += $"({string.Concat(size.Select(t => t.Raw))})";
        bool text = kept.Contains("char") || kept.Contains("text"), exact = type is "binary" or "varbinary";
        List<SqlToken> o = [name, SqlToken.Word(kept)];
        for (; i < l.Count; i++)
        {
            SqlToken t = l[i], next = i + 1 < l.Count ? l[i + 1] : default;
            if (t.Is("UNSIGNED") || t.Is("SIGNED") || t.Is("ZEROFILL") || t.Is("INVISIBLE") || t.Is("FIRST")) continue;
            if (t.Is("BINARY")) { exact = true; continue; }
            if (t.Is("COMMENT") || t.Is("CHARSET") || t.Is("COLLATE") || t.Is("AFTER"))
            {
                exact |= t.Is("COLLATE") && next.Value.EndsWith("_bin", StringComparison.OrdinalIgnoreCase);
                i++;
                continue;
            }
            if (t.Is("CHARACTER") && next.Is("SET")) { i += 2; continue; }
            if (t.Is("ON") && next.Is("UPDATE") && i + 2 < l.Count && (l[i + 2].Raw.ToUpperInvariant() is "CURRENT_TIMESTAMP" or "NOW" or "LOCALTIMESTAMP"))
            {
                touched = true;
                i += 2;
                if (i + 1 < l.Count && l[i + 1].Is('(')) i = SqlText.Brackets(l, i + 1).After - 1;
                continue;
            }
            if (t.Is("PRIMARY") && otherCounts) { o.Add(SqlToken.Word("UNIQUE")); i++; continue; }
            if (t.Is("UNIQUE")) { o.Add(t); if (next.Is("KEY")) i++; continue; }
            if (t.Is("PERSISTENT")) { o.Add(SqlToken.Word("STORED")); continue; }
            if (t.Is("DEFAULT"))
            {
                // An expression goes between brackets in SQLite.
                (List<SqlToken> value, i) = next.Is('(') ? SqlText.Brackets(l, i + 1) : Value(l, i + 1);
                i--;
                value = Common(value);
                bool simple = value.Count == 1 || value.Count == 2 && value[0].Is('-');
                o.AddRange([SqlToken.Word("DEFAULT"), .. simple ? value : [SqlToken.Sign("(", true), .. value, SqlToken.Sign(")")]]);
                continue;
            }
            if (t.Is('(')) { (List<SqlToken> inner, int end) = SqlText.Brackets(l, i); o.AddRange([t, .. Common(inner), SqlToken.Sign(")")]); i = end - 1; continue; }
            o.Add(t);
        }
        if (text && !exact) o.AddRange([SqlToken.Word("COLLATE"), SqlToken.Word("NOCASE")]);  // as the usual collations of MySQL
        return o;
    }

    private static (List<SqlToken> Value, int After) Value(List<SqlToken> l, int at)
    {
        if (at >= l.Count) throw new SqlException("DEFAULT needs a value");
        int end = l[at].Is('-') || l[at].Is('+') ? at + 2 : at + 1;
        if (end < l.Count && l[end].Is('(')) end = SqlText.Brackets(l, end).After;
        return (l.GetRange(at, Math.Min(end, l.Count) - at), end);
    }

    /// <summary>ON UPDATE CURRENT_TIMESTAMP: a change that does not write that column writes the time in it.</summary>
    internal static SqliteStatement Touch(SqlToken table, SqlToken column)
    {
        SqlToken t = table with { Kind = SqlKind.Name, Gap = true }, c = column with { Kind = SqlKind.Name, Gap = false };
        SqlToken trigger = new(SqlKind.Name, "", TouchName(table.Value, column.Value), true);
        return new SqliteStatement([.. Words("CREATE TRIGGER IF NOT EXISTS"), trigger, .. Words(" AFTER UPDATE ON"), t, .. Words(" FOR EACH ROW WHEN NEW."), c, .. Words(" IS OLD."), c, .. Words(" BEGIN UPDATE"), t,
            .. Words(" SET"), c with { Gap = true }, .. Words(" = now() WHERE rowid = NEW.rowid; END")], Made: true);
    }

    /// <summary>The columns of a key, without the lengths that MySQL lets write.</summary>
    private static List<SqlToken> Keys(List<SqlToken> inside)
    {
        List<SqlToken> o = [];
        foreach (List<SqlToken> one in SqlText.Commas(inside).Where(l => l.Count > 0))
        {
            if (o.Count > 0) o.Add(SqlToken.Sign(","));
            o.Add(one[0] with { Kind = SqlKind.Name });
            if (one[^1].Is("DESC")) o.Add(one[^1]);
        }
        return o;
    }

    private static List<SqlToken>? TableLine(SqlToken table, List<SqlToken> l, SqlToken? counter, List<SqliteStatement> after)
    {
        int open = l.FindIndex(t => t.Is('('));
        if (open < 0) return null;
        if (l.Any(t => t.Is("CHECK"))) return Common(l);
        List<SqlToken> keys = Keys(SqlText.Brackets(l, open).Inside);
        if (l.Any(t => t.Is("FOREIGN")))
        {
            // Without the name that the key may have before its columns.
            int references = SqlText.Find(l, "REFERENCES");
            if (references < 0) return null;
            int other = l.FindIndex(references, t => t.Is('('));
            if (other < 0) return null;
            (List<SqlToken> inside, int end) = SqlText.Brackets(l, other);
            return [.. Words("FOREIGN KEY ("), .. keys, SqlToken.Sign(")"), SqlToken.Word("REFERENCES"), l[other - 1] with { Gap = true }, SqlToken.Sign("("), .. Keys(inside), SqlToken.Sign(")"), .. l.Skip(end)];
        }
        if (l.Any(t => t.Is("PRIMARY")))
        {
            if (counter is not { } c) return [.. Words("PRIMARY KEY ("), .. keys, SqlToken.Sign(")")];
            return keys.Count == 1 && Same(keys[0], c) ? null : [.. Words("UNIQUE ("), .. keys, SqlToken.Sign(")")];
        }
        if (l.Any(t => t.Is("UNIQUE"))) return [.. Words("UNIQUE ("), .. keys, SqlToken.Sign(")")];
        after.Add(Index(table, NameOf(l, open), keys, unique: false));
        return null;
    }

    /// <summary>The name of an index, that goes before its columns. Without one, it is called as its first column.</summary>
    private static string NameOf(List<SqlToken> l, int open)
    {
        for (int i = open - 1; i >= 0; i--)
        {
            if (l[i].Is("BTREE") || l[i].Is("HASH") || l[i].Is("USING")) continue;
            if (l[i].Kind == SqlKind.Name || !TableLines.Contains(l[i].Raw) && !l[i].Is("ADD") && !l[i].Is("EXISTS")) return l[i].Value;
            break;
        }
        return l[open + 1].Value;
    }

    /// <summary>In SQLite the indexes of all the tables share their names.</summary>
    private static SqlToken IndexName(SqlToken table, string name) => new(SqlKind.Name, "", $"{table.Value}_{name}", true);
    private static SqliteStatement Index(SqlToken table, string name, List<SqlToken> keys, bool unique, bool made = true) => new(
        [.. Words(unique ? "CREATE UNIQUE INDEX IF NOT EXISTS" : "CREATE INDEX IF NOT EXISTS"), IndexName(table, name), SqlToken.Word("ON"), table with { Gap = true }, SqlToken.Sign("(", true), .. keys, SqlToken.Sign(")")], made);
    private static SqliteStatement DropIndex(SqlToken table, SqlToken name) => new([.. Words("DROP INDEX IF EXISTS"), IndexName(table, name.Value)]);

    private static SqliteStatement CreateIndex(List<SqlToken> s)
    {
        int on = SqlText.Find(s, "ON"), open = s.FindIndex(t => t.Is('('));
        if (on < 1 || open < on) return new SqliteStatement(Common(s));
        int name = on - 1;
        while (name > 1 && (s[name].Is("BTREE") || s[name].Is("HASH") || s[name].Is("USING"))) name--;
        return Index(s[on + 1], s[name].Value, Keys(SqlText.Brackets(s, open).Inside), s[1].Is("UNIQUE"), made: false);
    }

    private static IEnumerable<SqliteStatement> AlterTable(List<SqlToken> s)
    {
        int at = s.Count > 3 && s[2].Is("IF") ? 4 : 2;
        if (at + 1 >= s.Count) return [new SqliteStatement(Common(s))];
        SqlToken table = s[at];
        List<SqlToken> head = [.. Words("ALTER TABLE"), table with { Gap = true }];
        List<SqliteStatement> all = [];
        foreach (List<SqlToken> l in SqlText.Commas(s.Skip(at + 1)).Where(l => l.Count > 0))
        {
            int open = l.FindIndex(t => t.Is('('));
            string verb = l[0].Raw.ToUpperInvariant();
            int i = 1;
            bool Next(string word) { if (i >= l.Count || !l[i].Is(word)) return false; i++; return true; }
            if (verb == "ADD")
            {
                List<SqlToken> rest = l.Skip(1).ToList();
                if (rest.Count > 0 && IsTableLine(rest))
                {
                    if (open < 0 || l.Any(t => t.Is("FOREIGN") || t.Is("CHECK"))) continue;  // SQLite only takes those when the table is made
                    bool unique = l.Any(t => t.Is("UNIQUE") || t.Is("PRIMARY"));
                    all.Add(Index(table, l.Any(t => t.Is("PRIMARY")) ? "primary" : NameOf(l, open), Keys(SqlText.Brackets(l, open).Inside), unique, made: false));
                    continue;
                }
                Next("COLUMN");
                bool may = Next("IF") && Next("NOT") && Next("EXISTS");
                all.Add(new SqliteStatement([.. head, .. Words(" ADD COLUMN"), .. Late(Column(l.Skip(i).ToList(), false, false, out _))], MayExist: may));
            }
            else if (verb == "DROP" && l.Count > 1)
            {
                if (Next("INDEX") || Next("KEY")) { if (Next("IF")) i++; all.Add(DropIndex(table, l[i])); continue; }
                if (l[1].Is("PRIMARY") || l[1].Is("FOREIGN") || l[1].Is("CONSTRAINT")) continue;
                Next("COLUMN");
                bool may = Next("IF") && Next("EXISTS");
                all.Add(new SqliteStatement([.. head, .. Words(" DROP COLUMN"), l[i] with { Gap = true, Kind = SqlKind.Name }], MayExist: may));
            }
            else if (verb is "CHANGE" or "MODIFY")
            {
                Next("COLUMN");
                bool may = Next("IF") && Next("EXISTS");
                if (i >= l.Count) continue;
                SqlToken was = l[i];
                if (verb == "CHANGE") i++;
                if (i >= l.Count) continue;
                if (!was.Value.Equals(l[i].Value, StringComparison.Ordinal)) all.Add(new SqliteStatement([.. head, .. Words(" RENAME COLUMN"), was with { Gap = true }, SqlToken.Word("TO"), l[i] with { Gap = true }], MayExist: may));
                if (i + 1 < l.Count) all.Add(new SqliteStatement([.. head, .. l], Change: new ColumnChange(table, was.Value, l.Skip(i).ToList(), may)));
            }
            else if (verb == "RENAME")
            {
                if (l.Count > 1 && (l[1].Is("INDEX") || l[1].Is("KEY"))) continue;
                all.Add(new SqliteStatement([.. head, .. l.Count > 1 && !l[1].Is("COLUMN") && !l[1].Is("TO") ? [l[0], SqlToken.Word("TO"), .. l.Skip(l[1].Is("AS") ? 2 : 1)] : l]));
            }
            // ENGINE, AUTO_INCREMENT, CONVERT TO...: SQLite has none of them.
        }
        return all;
    }

    /// <summary>A column that arrives when there may be rows: it needs a value for them, and it cannot be the time of now.</summary>
    private static List<SqlToken> Late(List<SqlToken> c)
    {
        int given = c.FindIndex(t => t.Is("DEFAULT")), not = c.FindIndex(t => t.Is("NOT"));
        if (given > 0 && c[given + 1].Is('(')) { c.RemoveRange(given, SqlText.Brackets(c, given + 1).After - given); given = -1; if (not > 0) c.RemoveRange(not, 2); }
        else if (given < 0 && not > 0)
            c.InsertRange(not, [SqlToken.Word("DEFAULT"), c[1].Raw.Contains("char") || c[1].Raw.Contains("text") || c[1].Raw.Contains("date") ? new SqlToken(SqlKind.Text, "", "", true) : new SqlToken(SqlKind.Number, "0", "0", true)]);
        c.RemoveAll(t => t.Is("UNIQUE"));
        return c;
    }

    /// <summary>
    /// The files that phpMyAdmin writes make the table first and give it its key and its counter at the end. SQLite needs them from the
    /// start, so they go back to the CREATE TABLE of the same file.
    /// </summary>
    private static void JoinLateKeys(List<List<SqlToken>> all)
    {
        var tables = new Dictionary<string, List<SqlToken>>(StringComparer.OrdinalIgnoreCase);
        foreach (List<SqlToken> s in all)
        {
            if (s.Count > 3 && s[0].Is("CREATE") && s[1].Is("TABLE") && s.FindIndex(t => t.Is('(')) is > 0 and var open) { tables[s[open - 1].Value] = s; continue; }
            if (s.Count < 4 || !s[0].Is("ALTER") || !s[1].Is("TABLE") || !tables.TryGetValue(s[2].Value, out List<SqlToken>? made)) continue;
            List<List<SqlToken>> lines = SqlText.Commas(s.Skip(3)).Where(l => l.Count > 0).ToList(), left = [];
            foreach (List<SqlToken> l in lines)
            {
                int start = made.FindIndex(t => t.Is('(')), end = SqlText.Brackets(made, start).After - 1;
                SqlToken name = l.Count > 2 && l[1].Is("COLUMN") ? l[2] : l.Count > 1 ? l[1] : default;
                if (l[0].Is("ADD") && l.Any(t => t.Is("PRIMARY"))) made.InsertRange(end, [SqlToken.Sign(","), .. l.Skip(1)]);
                else if (l[0].Is("MODIFY") && l.Any(t => t.Is("AUTO_INCREMENT")) && made.FindIndex(start, end - start, t => t.IsName && Same(t, name)) is > 0 and var column)
                    made.Insert(made[column + 2].Is('(') ? SqlText.Brackets(made, column + 2).After : column + 2, SqlToken.Word("AUTO_INCREMENT"));
                else left.Add(l);
            }
            if (left.Count == lines.Count) continue;
            s.RemoveRange(3, s.Count - 3);
            foreach (List<SqlToken> l in left) { if (s.Count > 3) s.Add(SqlToken.Sign(",")); s.AddRange(l); }
            if (left.Count == 0) s.Add(SqlToken.Word("ENGINE"));  // an ALTER TABLE that says nothing
        }
    }
}
