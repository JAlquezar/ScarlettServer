using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.Database;

/// <summary>
/// The database that every server has without installing anything: one file for all the resources, as one MySQL database would be.
/// The keys and bags of the server live in another file, so no query of a resource reaches them.
/// </summary>
public sealed class SqliteSession : ISqlSession
{
    private const int LimitAttached = 7, ActionAttach = 24, ActionDetach = 25, ActionPragma = 19, ActionFunction = 31, Deny = 1;
    private const int MaxRows = 200_000;

    private static readonly SqliteApi.Judge Rules = Allowed;
    private IntPtr _db;

    public SqliteSession(string path)
    {
        if (!SqliteNative.EnsureLoaded(out string why)) throw new SqlException(why);
        bool memory = path == ":memory:";
        if (!memory) Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (SqliteNative.sqlite3_open_v2(SqliteApi.Utf8(path), out _db, SqliteNative.OpenReadWrite | SqliteNative.OpenCreate | SqliteNative.OpenFullMutex, IntPtr.Zero) != SqliteNative.SqliteOk)
        {
            string error = Error();
            Dispose();
            throw new SqlException($"{path}: {error}");
        }
        _ = SqliteNative.sqlite3_busy_timeout(_db, 5000);
        SqliteFunctions.Register(_db);
        foreach (string s in (string[])["PRAGMA journal_mode = WAL", "PRAGMA synchronous = NORMAL", "PRAGMA foreign_keys = ON",
            "CREATE TEMP VIEW scarlett_schema_tables AS SELECT 'scarlett' AS TABLE_SCHEMA, name AS TABLE_NAME, 'BASE TABLE' AS TABLE_TYPE FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%'",
            "CREATE TEMP VIEW scarlett_schema_columns AS SELECT 'scarlett' AS TABLE_SCHEMA, m.name AS TABLE_NAME, c.name AS COLUMN_NAME, c.type AS DATA_TYPE, c.type AS COLUMN_TYPE, c.dflt_value AS COLUMN_DEFAULT, c.cid + 1 AS ORDINAL_POSITION FROM main.sqlite_master m JOIN pragma_table_info(m.name) c WHERE m.type = 'table'"])
            One(s, []);
        // No other files, and no code from outside: the rest is a matter of the owner, as with MySQL.
        _ = SqliteApi.sqlite3_limit(_db, LimitAttached, 0);
        _ = SqliteApi.sqlite3_set_authorizer(_db, Rules, IntPtr.Zero);
        About = memory ? "SQLite, in memory" : $"SQLite, {Path.GetFileName(path)}";
    }

    public string About { get; }
    public bool Alive => _db != IntPtr.Zero;

    private static int Allowed(IntPtr user, int action, IntPtr first, IntPtr second, IntPtr database, IntPtr trigger) => action switch
    {
        ActionAttach or ActionDetach => Deny,
        ActionPragma when SqliteNative.ReadUtf8(first).Equals("writable_schema", StringComparison.OrdinalIgnoreCase) => Deny,
        ActionFunction when SqliteNative.ReadUtf8(second).Equals("load_extension", StringComparison.OrdinalIgnoreCase) => Deny,
        _ => 0,
    };

    public SqlAnswer Run(string sql, SqlParameters parameters, bool several = false)
    {
        List<SqliteStatement> all = MySqlToSqlite.Translate(sql);
        int asked = all.Count(s => !s.Made);
        if (asked > 1 && !several && SqlText.Split(sql).Count > 1) throw new SqlException("only one statement in each query");
        if (asked > 1 && parameters.Any) throw new SqlException("several statements cannot have parameters");
        SqlAnswer last = SqlAnswer.Nothing;
        bool outside = SqliteApi.sqlite3_get_autocommit(_db) != 0;
        try
        {
            foreach (SqliteStatement s in all)
            {
                var values = new List<object?>();
                string text = Write(s.Tokens, s.Made ? SqlParameters.None : parameters, values);
                try
                {
                    SqlAnswer answer = One(text, values);
                    if (!s.Made) last = answer;
                }
                catch (SqlException ex) when (s.MayExist && (ex.Message.StartsWith("duplicate column", StringComparison.Ordinal) || ex.Message.Contains("no such column", StringComparison.Ordinal))) { /* that is what it asked */ }
            }
        }
        catch when (outside && SqliteApi.sqlite3_get_autocommit(_db) == 0)
        {
            One("ROLLBACK", []);  // a query that opened a transaction and failed does not leave it open for the others
            throw;
        }
        return last;
    }

    private static string Write(List<SqlToken> tokens, SqlParameters parameters, List<object?> values)
    {
        var o = new StringBuilder();
        int next = 0;
        SqlToken before = default;
        foreach (SqlToken t in tokens)
        {
            if (o.Length > 0 && (t.Gap || before.Kind != SqlKind.Symbol && t.Kind != SqlKind.Symbol)) o.Append(' ');
            before = t;
            switch (t.Kind)
            {
                case SqlKind.Name: Name(o, t.Value); break;
                case SqlKind.Text when t.Value.Contains('\0'): o.Append("('").AppendJoin("'||char(0)||'", t.Value.Replace("'", "''").Split('\0')).Append("')"); break;
                case SqlKind.Text: o.Append('\'').Append(t.Value.Replace("'", "''")).Append('\''); break;
                case SqlKind.Parameter when t.Raw == "??": o.AppendJoin(", ", Many(parameters.Of(t, ref next)).Select(n => { var one = new StringBuilder(); Name(one, n?.ToString() ?? ""); return one; })); break;
                case SqlKind.Parameter: Hole(o, parameters.Of(t, ref next), values); break;
                default: o.Append(t.Raw); break;
            }
        }
        return o.ToString();
    }

    private static void Name(StringBuilder o, string name) => o.Append('"').Append(name.Replace("\"", "\"\"")).Append('"');
    private static IEnumerable<object?> Many(object? v) => v as IReadOnlyList<object?> ?? [v];

    /// <summary>A list is written as its values, for IN (?), and a map as column = value, for SET ?.</summary>
    private static void Hole(StringBuilder o, object? value, List<object?> values)
    {
        if (value is IReadOnlyList<object?> list)
        {
            if (list.Count == 0) { o.Append("NULL"); return; }
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) o.Append(", ");
                bool row = list[i] is IReadOnlyList<object?>;
                if (row) o.Append('(');
                Hole(o, list[i], values);
                if (row) o.Append(')');
            }
        }
        else if (value is IDictionary<string, object?> map)
        {
            int i = 0;
            foreach ((string key, object? one) in map) { if (i++ > 0) o.Append(", "); Name(o, key); o.Append(" = ?"); values.Add(SqlValue.Flat(one)); }
        }
        else { o.Append('?'); values.Add(value); }
    }

    private SqlAnswer One(string sql, List<object?> values)
    {
        byte[] code = Encoding.UTF8.GetBytes(sql + "\0");
        if (SqliteNative.sqlite3_prepare_v2(_db, code, code.Length, out IntPtr stmt, out _) != SqliteNative.SqliteOk) throw new SqlException(Error());
        if (stmt == IntPtr.Zero) return SqlAnswer.Nothing;
        try
        {
            for (int i = 0; i < values.Count; i++) if (Bind(stmt, i + 1, values[i]) != SqliteNative.SqliteOk) throw new SqlException(Error());
            int columns = SqliteNative.sqlite3_column_count(stmt);
            string[] names = new string[columns], types = new string[columns];
            for (int c = 0; c < columns; c++) (names[c], types[c]) = (SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_name(stmt, c)), SqliteNative.ReadUtf8(SqliteApi.sqlite3_column_decltype(stmt, c)).ToLowerInvariant());
            bool reads = SqliteApi.sqlite3_stmt_readonly(stmt) != 0;
            SqliteApi.sqlite3_set_last_insert_rowid(_db, 0);
            var rows = new List<object?[]>();
            int code_;
            while ((code_ = SqliteNative.sqlite3_step(stmt)) == SqliteNative.SqliteRow)
            {
                if (rows.Count >= MaxRows) throw new SqlException($"more than {MaxRows} rows: use LIMIT");
                var row = new object?[columns];
                for (int c = 0; c < columns; c++) row[c] = Cell(stmt, c, types[c]);
                rows.Add(row);
            }
            if (code_ != SqliteNative.SqliteDone) throw new SqlException(Error());
            // After a statement that changes nothing by itself, as CREATE, SQLite still tells the changes of the one before.
            bool writes = !reads && FirstWord(sql) is "INSERT" or "UPDATE" or "DELETE" or "REPLACE" or "WITH";
            return new SqlAnswer(columns > 0 ? names : null, rows, writes ? SqliteApi.sqlite3_changes(_db) : 0, writes ? SqliteApi.sqlite3_last_insert_rowid(_db) : 0);
        }
        finally { _ = SqliteNative.sqlite3_finalize(stmt); }
    }

    private static string FirstWord(string sql) => new(sql.TakeWhile(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

    private static object? Cell(IntPtr stmt, int c, string type)
    {
        switch (SqliteNative.sqlite3_column_type(stmt, c))
        {
            case SqliteApi.Null: return null;
            case SqliteApi.Integer:
                long n = SqliteNative.sqlite3_column_int64(stmt, c);
                return type is "tinyint(1)" or "bit(1)" ? n != 0 : n;
            case SqliteApi.Real: return SqliteApi.sqlite3_column_double(stmt, c);
            case var kind:
                byte[] raw = SqliteApi.Copy(SqliteApi.sqlite3_column_blob(stmt, c), SqliteApi.sqlite3_column_bytes(stmt, c));
                if (kind == SqliteApi.Blob) return raw;
                string text = Encoding.UTF8.GetString(raw);
                return (type.StartsWith("date", StringComparison.Ordinal) || type.StartsWith("timestamp", StringComparison.Ordinal)) && SqlValue.Milliseconds(text) is { } ms ? ms : text;
        }
    }

    private static int Bind(IntPtr stmt, int at, object? value)
    {
        switch (SqlValue.Flat(value))
        {
            case null: return SqliteNative.sqlite3_bind_null(stmt, at);
            case bool b: return SqliteNative.sqlite3_bind_int64(stmt, at, b ? 1 : 0);
            case long l: return SqliteNative.sqlite3_bind_int64(stmt, at, l);
            case double d: return SqliteApi.sqlite3_bind_double(stmt, at, d);
            case byte[] raw: return SqliteApi.sqlite3_bind_blob(stmt, at, raw.Length == 0 ? [0] : raw, raw.Length, SqliteNative.Transient);
            case var other:
                byte[] text = Encoding.UTF8.GetBytes((string)other);
                return SqliteNative.sqlite3_bind_text(stmt, at, text.Length == 0 ? [0] : text, text.Length, SqliteNative.Transient);
        }
    }

    private string Error() => _db == IntPtr.Zero ? "the database could not be opened" : SqliteNative.ReadUtf8(SqliteNative.sqlite3_errmsg(_db));

    public void Dispose()
    {
        if (_db == IntPtr.Zero) return;
        _ = SqliteNative.sqlite3_close_v2(_db);
        _db = IntPtr.Zero;
    }
}

/// <summary>How the values go in and out, the same with both databases.</summary>
internal static class SqlValue
{
    /// <summary>Something that a column can keep: what has parts goes as JSON.</summary>
    public static object? Flat(object? v) => v switch
    {
        null or bool or long or double or string or byte[] => v,
        int or uint or short or ushort or byte or sbyte => Convert.ToInt64(v),
        ulong u => u <= long.MaxValue ? (long)u : (double)u,
        float f => (double)f,
        _ => System.Text.Json.JsonSerializer.Serialize(v),
    };

    /// <summary>A date of the clock of the server, as the scripts of FiveM get it.</summary>
    public static long? Milliseconds(string text) => SqliteFunctions.Date(text) is { } d ? new DateTimeOffset(d).ToUnixTimeMilliseconds() : null;
}
