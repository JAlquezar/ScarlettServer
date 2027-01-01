using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Database;

/// <summary>
/// A file of SQL that the owner imports: all of it or nothing. What the file says about transactions and locks is left out, because
/// one in the middle would keep half of it.
/// </summary>
public static partial class SqlImport
{
    private const string Nothing = "nothing of it was kept";
    private const int Shown = 60, MaxTold = 5;

    public static void Run(ISqlSession session, string sql)
    {
        List<List<SqlToken>> all;
        try { all = [.. SqlText.Split(sql).Where(s => !IsOfTransactions(s))]; }
        catch (SqlException ex) { throw new SqlException($"{ex.Message}: {Nothing}"); }
        if (all.Count == 0) throw new SqlException("there is no SQL in it");
        if (session is MySqlSession server) InMySql(server, all, KeysOff().IsMatch(sql));
        else InOneFile(session, all, KeysOff().IsMatch(sql));
    }

    /// <summary>The programs that save a database turn the keys off in a comment that only MySQL reads.</summary>
    [GeneratedRegex(@"\bFOREIGN_KEY_CHECKS\s*=\s*0", RegexOptions.IgnoreCase)]
    private static partial Regex KeysOff();

    private static bool IsOfTransactions(List<SqlToken> s)
    {
        if (s[0].Is("ROLLBACK")) throw new SqlException("it has a ROLLBACK, and a file goes in whole or not at all");
        return s[0].Is("BEGIN") || s[0].Is("START") || s[0].Is("COMMIT") || s[0].Is("LOCK") || s[0].Is("UNLOCK") || s[0].Is("SET") && s.Count > 1 && s[1].Is("AUTOCOMMIT");
    }

    public static string Text(IEnumerable<SqlToken> s) => string.Concat(s.Select(t => (t.Gap ? " " : "") + t.Raw)).Trim();
    private static string Short(IEnumerable<SqlToken> s) => Text(s.Take(40)) is { Length: > Shown } text ? text[..Shown] + "..." : Text(s.Take(40));

    // ---------------------------------------------------------------- SQLite undoes everything, also the tables

    private static void InOneFile(ISqlSession session, List<List<SqlToken>> all, bool keysOff)
    {
        // Inside a transaction it does nothing, so it goes before. With the keys on, they are looked at when all the rows are there.
        session.Run($"PRAGMA foreign_keys = {(keysOff ? 0 : 1)}", SqlParameters.None);
        try
        {
            session.Run($"BEGIN IMMEDIATE;\nPRAGMA defer_foreign_keys = 1;\n{string.Join(";\n", all.Select(Text))};\nCOMMIT", SqlParameters.None, several: true);
        }
        catch (SqlException ex) { throw new SqlException($"{ex.Message}: {Nothing}"); }
        finally { session.Run("PRAGMA foreign_keys = 1", SqlParameters.None); }
    }

    // ---------------------------------------------------------------- MySQL keeps by itself each change to its tables, and the rows before it

    private static void InMySql(MySqlSession session, List<List<SqlToken>> all, bool keysOff)
    {
        HashSet<string> before = Tables(session);
        int done = 0;
        try
        {
            session.Run("SET autocommit = 0", SqlParameters.None);
            if (keysOff) session.Run("SET FOREIGN_KEY_CHECKS = 0", SqlParameters.None);
            for (; done < all.Count; done++) session.Run(Text(all[done]), SqlParameters.None);
            session.Run("COMMIT", SqlParameters.None);
        }
        catch (SqlException ex)
        {
            string where = done < all.Count ? $"{ex.Message}, in: {Short(all[done])}" : ex.Message;
            if (!session.Alive) throw new SqlException($"{where}: a part of it may have been kept");
            throw new SqlException($"{where}: {Undo(session, all, done, before)}");
        }
        // Its settings were for the file: who asks next has a new conversation.
        finally { session.Dispose(); }
    }

    private static string Undo(MySqlSession session, List<List<SqlToken>> all, int done, HashSet<string> before)
    {
        session.Run("ROLLBACK", SqlParameters.None);
        session.Run("SET FOREIGN_KEY_CHECKS = 0", SqlParameters.None);
        HashSet<string> made = new(all.Take(done + 1).Where(IsTable).Select(s => NameAt(s, 2)), StringComparer.OrdinalIgnoreCase);
        foreach (string table in Tables(session).Where(t => made.Contains(t) && !before.Contains(t)))
            session.Run($"DROP TABLE `{table.Replace("`", "``")}`", SqlParameters.None);

        int last = all.FindLastIndex(Math.Min(done, all.Count - 1), ChangesTables);
        List<List<SqlToken>> kept = [.. all.Take(done).Where((s, i) => i <= last && Touches(s, before))];
        if (kept.Count == 0) return Nothing;
        string some = string.Join("; ", kept.Take(MaxTold).Select(Short));
        return $"the tables that it made are gone, but MySQL cannot undo {kept.Count} of its orders, over what was there before: {some}{(kept.Count > MaxTold ? "; ..." : "")}";
    }

    private static HashSet<string> Tables(ISqlSession session) =>
        new(session.Run("SHOW TABLES", SqlParameters.None).Rows.Select(r => r[0]?.ToString() ?? ""), StringComparer.OrdinalIgnoreCase);

    private static bool IsTable(List<SqlToken> s) => s.Count > 2 && s[0].Is("CREATE") && s[1].Is("TABLE");
    private static bool IsRows(List<SqlToken> s) => s[0].Is("INSERT") || s[0].Is("REPLACE") || s[0].Is("UPDATE") || s[0].Is("DELETE");
    private static bool ChangesTables(List<SqlToken> s) => !IsRows(s) && !s[0].Is("SET") && !s[0].Is("SELECT") && !s[0].Is("SHOW") && !s[0].Is("USE");

    /// <summary>Whether it changed something that was not of the file.</summary>
    private static bool Touches(List<SqlToken> s, HashSet<string> before)
    {
        if (IsRows(s)) return before.Contains(NameAt(s, 1));
        if (IsTable(s) || !ChangesTables(s)) return false;  // one that was there stays as it was
        bool whole = s[0].Is("CREATE") && !s.Exists(t => t.Is("INDEX") || t.Is("TRIGGER"));  // a view or a procedure goes with no table
        return whole || s.Exists(t => t.IsName && before.Contains(t.Value));
    }

    /// <summary>The name of the table that begins at that place, without the one of its database.</summary>
    private static string NameAt(List<SqlToken> s, int at)
    {
        while (at < s.Count && (s[at].Is("IF") || s[at].Is("NOT") || s[at].Is("EXISTS") || s[at].Is("INTO") || s[at].Is("IGNORE") || s[at].Is("FROM") || s[at].Is("DELAYED") || s[at].Is("LOW_PRIORITY"))) at++;
        if (at + 2 < s.Count && s[at + 1].Is('.')) at += 2;
        return at < s.Count ? s[at].Value : "";
    }
}
