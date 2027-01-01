using System.Diagnostics;
using System.IO;
using ScarlettServer.Services.Database;

namespace ScarlettServer.Services.Storage;

/// <summary>
/// Copies of a database that is being used. Its file alone is not one: what was written last is in another file, and both change while
/// they are read. SQLite itself makes the copy, as it was in one moment, and whoever is writing goes on.
/// </summary>
internal static class SqliteCopy
{
    private const int Busy = 5, Locked = 6, ReadOnly = 1;
    private const string InUse = "it is being used";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string[] Companions = ["-wal", "-shm", "-journal"];

    public static bool IsDatabase(string file)
    {
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (f.Length == 0) return false;
        Span<byte> head = stackalloc byte[16];
        return f.ReadAtLeast(head, 16, throwOnEndOfStream: false) == 16 && head.SequenceEqual("SQLite format 3\0"u8) || file.EndsWith(".db", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The database that this file goes with, or null when it is not one of the files that SQLite keeps beside them.</summary>
    public static string? OwnerOf(string file) =>
        Companions.FirstOrDefault(c => file.EndsWith(c, StringComparison.OrdinalIgnoreCase)) is { } end && File.Exists(file[..^end.Length]) ? file[..^end.Length] : null;

    /// <summary>Everything of one goes into the other, that may be in use too, and the result is gone over. Null when it is right, or what is wrong.</summary>
    public static string? Make(string from, string to)
    {
        if (!SqliteNative.EnsureLoaded(out string why)) return why;
        IntPtr source = IntPtr.Zero, target = IntPtr.Zero;
        try
        {
            if (Open(from, SqliteNative.OpenReadWrite, out source) is not null && Open(from, ReadOnly, out source) is { } closed) return closed;
            if (Open(to, SqliteNative.OpenReadWrite | SqliteNative.OpenCreate, out target) is { } shut) return shut;
            IntPtr copy = SqliteNative.sqlite3_backup_init(target, SqliteApi.Utf8("main"), source, SqliteApi.Utf8("main"));
            if (copy == IntPtr.Zero) return Error(target);
            var time = Stopwatch.StartNew();
            int step;
            while ((step = SqliteNative.sqlite3_backup_step(copy, -1)) is Busy or Locked && time.Elapsed < Patience) Thread.Sleep(50);
            int end = SqliteNative.sqlite3_backup_finish(copy);
            if (step != SqliteNative.SqliteDone || end != SqliteNative.SqliteOk) return step is Busy or Locked ? InUse : Error(target);
            return Check(target);
        }
        finally
        {
            if (source != IntPtr.Zero) _ = SqliteNative.sqlite3_close_v2(source);
            if (target != IntPtr.Zero) _ = SqliteNative.sqlite3_close_v2(target);
        }
    }

    /// <summary>The same where there may be one that is damaged, that then goes away first.</summary>
    public static string? Replace(string from, string live)
    {
        if (Make(from, live) is not { } first) return null;
        if (first == InUse) return first;  // that one is not damaged: it can be tried again
        try
        {
            foreach (string file in Companions.Select(c => live + c).Append(live)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"{first}. With the server closed it can be done"; }
        return Make(from, live);
    }

    public static void Delete(string file)
    {
        foreach (string one in Companions.Select(c => file + c).Append(file)) File.Delete(one);
    }

    private static string? Check(IntPtr db)
    {
        byte[] ask = SqliteApi.Utf8("PRAGMA quick_check(1)");
        if (SqliteNative.sqlite3_prepare_v2(db, ask, ask.Length, out IntPtr stmt, out _) != SqliteNative.SqliteOk) return Error(db);
        try
        {
            if (SqliteNative.sqlite3_step(stmt) != SqliteNative.SqliteRow) return Error(db);
            string said = SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_text(stmt, 0));
            return said == "ok" ? null : said;
        }
        finally { _ = SqliteNative.sqlite3_finalize(stmt); }
    }

    private static string? Open(string file, int how, out IntPtr db)
    {
        int code = SqliteNative.sqlite3_open_v2(SqliteApi.Utf8(file), out db, how | SqliteNative.OpenFullMutex, IntPtr.Zero);
        if (code == SqliteNative.SqliteOk) { _ = SqliteNative.sqlite3_busy_timeout(db, 5000); return null; }
        string why = Error(db);
        if (db != IntPtr.Zero) _ = SqliteNative.sqlite3_close_v2(db);
        db = IntPtr.Zero;
        return why;
    }

    private static string Error(IntPtr db) => db == IntPtr.Zero ? "it could not be opened" : SqliteNative.ReadUtf8(SqliteNative.sqlite3_errmsg(db));
}
