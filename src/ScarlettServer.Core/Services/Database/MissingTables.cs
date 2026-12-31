using System.IO;

namespace ScarlettServer.Services.Database;

/// <summary>What was made of a file, or why something of it could not be.</summary>
/// <param name="Left">Orders that add rows to a table that was already there: nobody can know whether its owner ran them before.</param>
public sealed record TablesMade(string Resource, string File, int Tables, int Columns, int Rows, int Left, IReadOnlyList<string> Problems);

/// <summary>
/// The tables that the resources bring in their .sql files, that in FiveM their owner has to import by hand. It only adds: a table or
/// a column that is missing, and the rows that come with a table that it has just made. Nothing that is already there changes.
/// </summary>
public static class MissingTables
{
    private const int MaxFileBytes = 4 << 20, MaxDepth = 3;
    /// <summary>Files for who comes from another version, or that take something away: those are for somebody that knows it.</summary>
    private static readonly string[] NotForStart = ["migrat", "upgrade", "update", "uninstall", "remove", "delete", "drop", "clean"];

    public sealed record Source(string Resource, string File, string Sql);
    private sealed record Statement(int Of, List<SqlToken> Tokens);

    public static IReadOnlyList<Source> Of(string resource, string directory)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = MaxDepth, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        try
        {
            return [.. Directory.EnumerateFiles(directory, "*.sql", options).Select(f => (Path: f, Name: Path.GetRelativePath(directory, f).Replace('\\', '/')))
                .Where(f => !NotForStart.Any(w => f.Name.Contains(w, StringComparison.OrdinalIgnoreCase)) && !f.Name.Contains("node_modules/", StringComparison.OrdinalIgnoreCase) && new FileInfo(f.Path).Length <= MaxFileBytes)
                .OrderBy(f => f.Name.Count(c => c == '/')).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(f => new Source(resource, f.Name, File.ReadAllText(f.Path)))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>
    /// The files that a collection keeps outside its resources, as ESX does: beside them, or in a folder of the collection that is called
    /// sql, with or without brackets. That folder also counts when somebody took it out to the one of all the resources. They go first,
    /// because they bring the tables with everything that the collection puts in them.
    /// </summary>
    public static IReadOnlyList<Source> Beside(string root, IEnumerable<string> directories)
    {
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<Source>();
        foreach (string directory in directories)
            for (string? group = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory))); group is not null && group.Length >= top.Length && group.StartsWith(top, StringComparison.OrdinalIgnoreCase); group = Path.GetDirectoryName(group))
            {
                if (!seen.Add(group)) break;
                string name = Path.GetFileName(group);
                try
                {
                    foreach (string place in Directory.EnumerateDirectories(group).Where(d => Path.GetFileName(d).Trim('[', ']').Equals("sql", StringComparison.OrdinalIgnoreCase)).Concat(group.Length > top.Length ? [group] : Array.Empty<string>()).Order(StringComparer.OrdinalIgnoreCase))
                        found.AddRange(Directory.EnumerateFiles(place, "*.sql").Where(f => !NotForStart.Any(w => Path.GetFileName(f).Contains(w, StringComparison.OrdinalIgnoreCase)) && new FileInfo(f).Length <= MaxFileBytes)
                            .Order(StringComparer.OrdinalIgnoreCase).Select(f => new Source(name, Path.GetRelativePath(group, f).Replace('\\', '/'), File.ReadAllText(f))));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* what cannot be read is not imported, and its resource says what it misses */ }
            }
        return found;
    }

    /// <summary>The files of all the resources together, since one may add a column to the table of another that comes later.</summary>
    public static IReadOnlyList<TablesMade> Make(ISqlSession session, IReadOnlyList<Source> files)
    {
        var work = new Run(session, files);
        List<Statement> all = [];
        for (int i = 0; i < files.Count; i++)
        {
            try { foreach (List<SqlToken> s in SqlText.Split(files[i].Sql)) all.Add(new Statement(i, s)); }
            catch (SqlException ex) { work.Problem(i, ex.Message); }
        }
        // A table with a key to another one waits for it, so the ones that fail have more chances while something moves on.
        List<Statement> tables = all.Where(s => IsTable(s.Tokens)).ToList();
        for (int before = -1; tables.Count > 0 && tables.Count != before;)
        {
            before = tables.Count;
            tables = tables.Where(s => !work.Table(s.Of, s.Tokens, LateKeys(s), last: false)).ToList();
        }
        foreach (Statement s in tables) work.Table(s.Of, s.Tokens, [], last: true);
        foreach (Statement s in all.Where(s => Starts(s.Tokens, "INSERT") || Starts(s.Tokens, "REPLACE"))) work.Rows(s.Of, s.Tokens, onlyNew: true);
        foreach (Statement s in all.Where(s => Starts(s.Tokens, "ALTER", "TABLE") || Starts(s.Tokens, "CREATE") && !IsTable(s.Tokens))) work.Change(s.Of, s.Tokens);
        // The rows for a table of somebody else: only when the file was not here before, that is, when something of it was missing.
        foreach (Statement s in all.Where(s => Starts(s.Tokens, "INSERT") || Starts(s.Tokens, "REPLACE"))) work.Rows(s.Of, s.Tokens, onlyNew: false);
        return work.Results();

        // The programs that save a database write the key and the counter of a table at the end, and SQLite needs them when it is made.
        List<List<SqlToken>> LateKeys(Statement table) => all.Where(s => s.Of == table.Of && Starts(s.Tokens, "ALTER", "TABLE") && s.Tokens.Any(t => t.Is("PRIMARY") || t.Is("AUTO_INCREMENT"))
            && NameAt(s.Tokens, 2).Name.Equals(NameAt(table.Tokens, 2).Name, StringComparison.OrdinalIgnoreCase)).Select(s => s.Tokens).ToList();
    }

    private static bool Starts(List<SqlToken> s, params string[] words) => s.Count > words.Length && words.Select((w, i) => s[i].Is(w)).All(x => x);
    private static bool IsTable(List<SqlToken> s) => Starts(s, "CREATE", "TABLE") && s.Any(t => t.Is('('));
    private static string Text(IEnumerable<SqlToken> s) => string.Concat(s.Select(t => (t.Gap ? " " : "") + t.Raw)).Trim();

    /// <summary>The name of the table that begins at that place, without the one of its database.</summary>
    private static (string Name, int After) NameAt(List<SqlToken> s, int at)
    {
        while (at < s.Count && (s[at].Is("IF") || s[at].Is("NOT") || s[at].Is("EXISTS") || s[at].Is("INTO") || s[at].Is("IGNORE"))) at++;
        if (at + 2 < s.Count && s[at + 1].Is('.')) at += 2;
        return at < s.Count ? (s[at].Value, at + 1) : ("", at);
    }

    private sealed class Run(ISqlSession session, IReadOnlyList<Source> files)
    {
        private readonly Dictionary<string, HashSet<string>> _columns = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _new = new(StringComparer.OrdinalIgnoreCase);  // and the file that made it
        private readonly HashSet<(int, string)> _brought = [];
        private readonly HashSet<List<SqlToken>> _done = [];
        private readonly (int Tables, int Columns, int Rows, int Left)[] _made = new (int, int, int, int)[files.Count];
        private readonly List<string>[] _problems = [.. files.Select(_ => new List<string>())];

        public void Problem(int of, string text) => _problems[of].Add(text);
        public IReadOnlyList<TablesMade> Results() => [.. files.Select((f, i) => new TablesMade(f.Resource, f.File, _made[i].Tables, _made[i].Columns, _made[i].Rows, _made[i].Left, _problems[i]))
            .Where(r => r.Tables + r.Columns + r.Rows + r.Left + r.Problems.Count > 0)];

        private HashSet<string> ColumnsOf(string table)
        {
            if (_columns.TryGetValue(table, out HashSet<string>? known)) return known;
            SqlAnswer answer = session.Run("SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = ?", new SqlParameters { List = [table] });
            return _columns[table] = new HashSet<string>(answer.Rows.Select(r => r[0]?.ToString() ?? ""), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>True when there is nothing more to do with it.</summary>
        public bool Table(int of, List<SqlToken> s, List<List<SqlToken>> keys, bool last)
        {
            (string table, int after) = NameAt(s, 2);
            _brought.Add((of, table.ToLowerInvariant()));
            try
            {
                HashSet<string> there = ColumnsOf(table);
                int open = s.FindIndex(after, t => t.Is('('));
                if (there.Count > 0)
                {
                    if (open >= 0) AddMissing(of, table, SqlText.Commas(SqlText.Brackets(s, open).Inside));
                    return true;
                }
                session.Run(string.Join(";\n", keys.Prepend(s).Select(Text)), SqlParameters.None, several: true);
                _done.UnionWith(keys);
                _columns.Remove(table);
                _new[table] = of;
                _made[of].Tables++;
                return true;
            }
            catch (SqlException ex)
            {
                if (last) Problem(of, $"{table}: {ex.Message}");
                return false;
            }
        }

        private void AddMissing(int of, string table, IEnumerable<List<SqlToken>> lines)
        {
            foreach (List<SqlToken> line in lines.Where(l => l.Count > 1 && l[0].Kind == SqlKind.Name))
                if (!ColumnsOf(table).Contains(line[0].Value)) AddColumn(of, table, line);
        }

        private void AddColumn(int of, string table, List<SqlToken> line)
        {
            // Its place among the others does not matter, and that one may not be there.
            int place = line.FindIndex(t => t.Is("AFTER") || t.Is("FIRST"));
            session.Run($"ALTER TABLE `{table.Replace("`", "``")}` ADD COLUMN {Text(place > 0 ? line.Take(place) : line)}", SqlParameters.None);
            ColumnsOf(table).Add(line[0].Value);
            _made[of].Columns++;
        }

        /// <summary>A change to a table: the columns that it adds, and everything else only when that table is new.</summary>
        public void Change(int of, List<SqlToken> s)
        {
            if (_done.Contains(s)) return;
            bool alter = s[0].Is("ALTER");
            int on = alter ? 1 : SqlText.Find(s, "ON");
            if (on < 0) return;
            (string table, int after) = NameAt(s, on + 1);
            try
            {
                if (ColumnsOf(table).Count == 0) return;
                if (!alter) { if (_new.ContainsKey(table)) session.Run(Text(s), SqlParameters.None); return; }
                foreach (List<SqlToken> part in SqlText.Commas(s.Skip(after)).Where(p => p.Count > 1))
                {
                    int at = part.Count > 2 && part[1].Is("COLUMN") ? 2 : 1;
                    while (at + 1 < part.Count && (part[at].Is("IF") || part[at].Is("NOT") || part[at].Is("EXISTS"))) at++;
                    if (part[0].Is("ADD") && (part[1].Is("COLUMN") || part[at].Kind == SqlKind.Name))
                    {
                        if (!ColumnsOf(table).Contains(part[at].Value)) AddColumn(of, table, part.Skip(at).ToList());
                    }
                    else if (_new.ContainsKey(table)) session.Run($"ALTER TABLE `{table.Replace("`", "``")}` {Text(part)}", SqlParameters.None);
                }
            }
            catch (SqlException ex) { Problem(of, $"{table}: {ex.Message}"); }
        }

        public void Rows(int of, List<SqlToken> s, bool onlyNew)
        {
            (string table, _) = NameAt(s, 1);
            if (_done.Contains(s) || onlyNew && !_new.ContainsKey(table)) return;
            // Two files with the same table: the first one has made it and filled it.
            if (_new.TryGetValue(table, out int maker) && maker != of && _brought.Contains((of, table.ToLowerInvariant()))) return;
            if (!onlyNew && _made[of].Tables + _made[of].Columns == 0)
            {
                if (!_brought.Contains((of, table.ToLowerInvariant()))) _made[of].Left++;  // with the table in the same file, it was imported with it
                return;
            }
            _done.Add(s);
            try { _made[of].Rows += (int)Math.Max(session.Run(Text(s), SqlParameters.None).Affected, 0); }
            catch (SqlException ex) when (ex.Message.Contains("unique", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase)) { /* that row was there */ }
            catch (SqlException ex) { Problem(of, $"{table}: {ex.Message}"); }
        }
    }
}
