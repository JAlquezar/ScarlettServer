namespace ScarlettServer.Services.Database;

/// <summary>A column that changes, over the table as SQLite keeps it.</summary>
public static partial class MySqlToSqlite
{
    /// <summary>What SQLite keeps of a table. There "a" is a name, and \ is one more letter.</summary>
    internal static List<SqlToken> ReadOwn(string sql) =>
        [.. SqlText.Read(sql.Replace("\\", "\\\\")).Select(t => t.Kind == SqlKind.Text && t.Raw[0] == '"' ? t with { Kind = SqlKind.Name } : t)];

    internal static string TouchName(string table, string column) => $"{table}_{column}_touched";
    internal static bool Touches(List<SqlToken> wanted) { Column(wanted, false, false, out bool touched); return touched; }

    /// <summary>The CREATE TABLE of the table with that column as it is wanted, for the one that takes its place. Null when there is nothing to change.</summary>
    internal static List<SqlToken>? Changed(List<SqlToken> made, ColumnChange c)
    {
        int open = made.FindIndex(t => t.Is('('));
        if (open < 1) throw new SqlException($"{c.Table.Value} was not made with a list of columns: its columns cannot be changed");
        (List<SqlToken> inside, int after) = SqlText.Brackets(made, open);
        List<List<SqlToken>> lines = SqlText.Commas(inside).Where(l => l.Count > 0).ToList();
        SqlToken name = c.Wanted[0];
        int at = lines.FindIndex(l => !IsTableLine(l) && Same(l[0], name));
        if (at < 0) return c.MayLack ? null : throw new SqlException($"no such column: {name.Value}");

        List<SqlToken> old = lines[at];
        bool Counts(List<SqlToken> l) => !IsTableLine(l) && (l.Any(t => t.Is("AUTOINCREMENT")) || IsRowNumber(l));
        bool counts = c.Wanted.Any(t => t.Is("AUTO_INCREMENT"));
        if (Counts(old) && (counts || c.Wanted.Count > 1 && c.Wanted[1].Raw.Contains("int", StringComparison.OrdinalIgnoreCase))) return null;  // it gives numbers by itself, and it goes on doing it

        List<SqlToken> line = Column(c.Wanted, counts, lines.Any(l => l != old && Counts(l)), out _);
        if (counts)
        {
            // It becomes the key, and a table only has one: the one that it had stays as what cannot be repeated.
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                int primary = i == at ? -1 : SqlText.Find(lines[i], "PRIMARY");
                if (primary < 0) continue;
                if (!IsTableLine(lines[i])) { lines[i].RemoveAt(primary + 1); lines[i][primary] = SqlToken.Word("UNIQUE"); continue; }
                List<SqlToken> keys = SqlText.Brackets(lines[i], lines[i].FindIndex(t => t.Is('('))).Inside;
                if (keys.Count == 1 && Same(keys[0], name)) { lines.RemoveAt(i); if (i < at) at--; }
                else lines[i] = [.. Words("UNIQUE ("), .. keys, SqlToken.Sign(")")];
            }
        }
        else
        {
            // What the table says of the column and the order does not repeat: as in MySQL, a key does not go away with a MODIFY.
            if (SqlText.Find(old, "PRIMARY") > 0 && SqlText.Find(line, "PRIMARY") < 0) line.InsertRange(2, Words(" PRIMARY KEY"));
            if (SqlText.Find(old, "UNIQUE") > 0 && SqlText.Find(line, "UNIQUE") < 0) line.Insert(2, SqlToken.Word("UNIQUE"));
            if (SqlText.Find(old, "REFERENCES") is > 0 and var points && SqlText.Find(line, "REFERENCES") < 0)
                line.AddRange(old.Skip(points).TakeWhile(t => !t.Is("COLLATE")));
        }
        if (Plain(line) == Plain(old)) return null;
        lines[at] = line;

        List<SqlToken> all = [.. Words("CREATE TABLE scarlett_change (")];
        for (int i = 0; i < lines.Count; i++) { if (i > 0) all.Add(SqlToken.Sign(",")); all.AddRange(lines[i]); }
        return [.. all, SqlToken.Sign(")"), .. made.Skip(after)];
    }

    private static string Plain(List<SqlToken> l) => string.Join(' ', l.Select(t => t.Kind is SqlKind.Text ? $"'{t.Value}'" : t.Value.ToLowerInvariant()));
}
