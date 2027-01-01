using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.Database;

/// <param name="Was">The name that the column had before the same order renamed it.</param>
/// <param name="Wanted">The column as MySQL writes it, its name first.</param>
/// <param name="MayLack">"IF EXISTS".</param>
public sealed record ColumnChange(SqlToken Table, string Was, List<SqlToken> Wanted, bool MayLack);

/// <summary>
/// MODIFY and CHANGE. SQLite cannot give another type to a column that is there, so the table is made again as it has to be and its rows
/// go to the new one, all or nothing. What points to the table, and its indexes, stay as they were.
/// </summary>
public sealed partial class SqliteSession
{
    private const string Meanwhile = "scarlett_change";

    private void Change(ColumnChange c)
    {
        object?[]? found = One("SELECT name, sql FROM main.sqlite_master WHERE type = 'table' AND name = ? COLLATE NOCASE", [c.Table.Value]).Rows.FirstOrDefault();
        if (found is null) throw new SqlException($"no such table: {c.Table.Value}");
        string table = (string)found[0]!;
        if (MySqlToSqlite.Changed(MySqlToSqlite.ReadOwn((string)found[1]!), c) is not { } made) return;  // it is already so
        string touched = MySqlToSqlite.TouchName(table, c.Wanted[0].Value), before = MySqlToSqlite.TouchName(table, c.Was);
        List<string> rest = [.. One("SELECT name, sql FROM main.sqlite_master WHERE tbl_name = ? COLLATE NOCASE AND type IN ('index', 'trigger') AND sql IS NOT NULL", [table]).Rows
            .Where(r => (string)r[0]! != touched && (string)r[0]! != before).Select(r => (string)r[1]!)];
        List<SqlToken> columns = [];
        foreach (object?[] r in One("SELECT name FROM pragma_table_info(?)", [table]).Rows)
        {
            if (columns.Count > 0) columns.Add(SqlToken.Sign(","));
            columns.Add(new SqlToken(SqlKind.Name, "", (string)r[0]!, true));
        }
        bool counted = One("SELECT 1 FROM main.sqlite_master WHERE name = 'sqlite_sequence'", []).Rows.Count > 0;
        object? counter = counted ? One("SELECT seq FROM sqlite_sequence WHERE name = ?", [table]).Rows.FirstOrDefault()?[0] : null;
        string names = Write(columns, SqlParameters.None, []), own = Write([new SqlToken(SqlKind.Name, "", table, false)], SqlParameters.None, []);

        // As in MySQL, a change of a table closes the transaction that was open. And the keys of the others cannot look while the table is not there.
        bool inside = SqliteApi.sqlite3_get_autocommit(_db) == 0;
        if (inside) One("COMMIT", []);
        bool keys = One("PRAGMA foreign_keys", []).Rows[0][0] is 1L;
        try
        {
            One("PRAGMA foreign_keys = OFF", []);
            One("PRAGMA legacy_alter_table = ON", []);
            One("BEGIN IMMEDIATE", []);
            One(Write(made, SqlParameters.None, []), []);
            One($"INSERT INTO {Meanwhile} ({names}) SELECT {names} FROM {own}", []);
            One($"DROP TABLE {own}", []);
            One($"ALTER TABLE {Meanwhile} RENAME TO {own}", []);
            foreach (string sql in rest) One(sql, []);
            if (MySqlToSqlite.Touches(c.Wanted)) One(Write(MySqlToSqlite.Touch(c.Table with { Value = table }, c.Wanted[0]).Tokens, SqlParameters.None, []), []);
            if (counter is not null) One("UPDATE sqlite_sequence SET seq = ? WHERE name = ? AND seq < ?", [counter, table, counter]);
            One("COMMIT", []);
        }
        catch (SqlException ex)
        {
            if (SqliteApi.sqlite3_get_autocommit(_db) == 0) One("ROLLBACK", []);
            throw new SqlException(ex.Message.Replace(Meanwhile, table));
        }
        finally
        {
            One("PRAGMA legacy_alter_table = OFF", []);
            if (keys) One("PRAGMA foreign_keys = ON", []);
            if (inside) One("BEGIN", []);
        }
    }
}
