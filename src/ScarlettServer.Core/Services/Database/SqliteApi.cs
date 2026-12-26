using System.Runtime.InteropServices;
using System.Text;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.Database;

/// <summary>What the database of the resources needs from the SQLite library of the system, besides <see cref="SqliteNative"/>.</summary>
internal static class SqliteApi
{
    private const string Lib = "scarlett_sqlite3";
    public const int Integer = 1, Real = 2, Blob = 4, Null = 5;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Judge(IntPtr user, int action, IntPtr first, IntPtr second, IntPtr database, IntPtr trigger);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_create_function_v2(IntPtr db, byte[] name, int count, int flags, IntPtr user, SqliteFunctions.Callback call, IntPtr step, IntPtr final, IntPtr destroy);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_set_authorizer(IntPtr db, Judge? judge, IntPtr user);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_limit(IntPtr db, int id, int value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_bind_blob(IntPtr stmt, int index, byte[] value, int length, IntPtr destructor);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern double sqlite3_column_double(IntPtr stmt, int column);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_column_blob(IntPtr stmt, int column);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_column_bytes(IntPtr stmt, int column);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_column_decltype(IntPtr stmt, int column);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_changes(IntPtr db);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern long sqlite3_last_insert_rowid(IntPtr db);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void sqlite3_set_last_insert_rowid(IntPtr db, long id);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_get_autocommit(IntPtr db);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_stmt_readonly(IntPtr stmt);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_value_type(IntPtr value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern long sqlite3_value_int64(IntPtr value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern double sqlite3_value_double(IntPtr value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr sqlite3_value_blob(IntPtr value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_value_bytes(IntPtr value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void sqlite3_result_null(IntPtr context);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void sqlite3_result_int64(IntPtr context, long value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void sqlite3_result_double(IntPtr context, double value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void sqlite3_result_text(IntPtr context, byte[] value, int length, IntPtr destructor);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void sqlite3_result_error(IntPtr context, byte[] text, int length);

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    public static object? ReadValue(IntPtr v) => sqlite3_value_type(v) switch
    {
        Integer => sqlite3_value_int64(v), Real => sqlite3_value_double(v), Null => null,
        // Text is asked as bytes too: it may have a zero inside.
        Blob => Copy(sqlite3_value_blob(v), sqlite3_value_bytes(v)),
        _ => Encoding.UTF8.GetString(Copy(sqlite3_value_blob(v), sqlite3_value_bytes(v))),
    };

    public static byte[] Copy(IntPtr from, int length)
    {
        if (from == IntPtr.Zero || length <= 0) return [];
        byte[] to = new byte[length];
        Marshal.Copy(from, to, 0, length);
        return to;
    }

    public static void Give(IntPtr context, object? v)
    {
        switch (v)
        {
            case null: sqlite3_result_null(context); break;
            case int i: sqlite3_result_int64(context, i); break;
            case long l: sqlite3_result_int64(context, l); break;
            case double d: sqlite3_result_double(context, d); break;
            default:
                byte[] text = v as byte[] ?? Encoding.UTF8.GetBytes(v.ToString() ?? "");
                sqlite3_result_text(context, text.Length == 0 ? [0] : text, text.Length, SqliteNative.Transient);
                break;
        }
    }
}
