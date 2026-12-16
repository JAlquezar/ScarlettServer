using System.Reflection;
using System.Runtime.InteropServices;

namespace ScarlettServer.Services.Storage;

/// <summary>
/// Zero-NuGet clean P/Invoke binding to the host OS public-domain SQLite3 shared library
/// (winsqlite3.dll on Windows, libsqlite3.so.0 on Linux, libsqlite3.dylib on macOS).
/// </summary>
internal static partial class SqliteNative
{
    public const int SqliteOk = 0;
    public const int SqliteRow = 100;
    public const int SqliteDone = 101;
    public const int SqliteBusy = 5;
    public const int SqliteLocked = 6;
    public const int OpenReadWrite = 0x00000002;
    public const int OpenCreate = 0x00000004;
    public const int OpenFullMutex = 0x00010000;
    public static readonly IntPtr Transient = new(-1);

    private const string LibName = "scarlett_sqlite3";
    private static int _resolverRegistered;
    private static IntPtr _loadedHandle;

    public static bool EnsureLoaded(out string loadedPathOrError)
    {
        if (Interlocked.CompareExchange(ref _resolverRegistered, 1, 0) == 0)
        {
            NativeLibraryRegistry.Register(LibName, (_, _) => ResolveLibrary(LibName, typeof(SqliteNative).Assembly, null));
        }

        if (_loadedHandle != IntPtr.Zero)
        {
            loadedPathOrError = "loaded";
            return true;
        }

        string[] candidates = GetPlatformCandidates();
        foreach (string candidate in candidates)
        {
            if (NativeLibrary.TryLoad(candidate, out IntPtr handle))
            {
                _loadedHandle = handle;
                loadedPathOrError = candidate;
                return true;
            }
        }

        loadedPathOrError = $"No SQLite3 library found ({string.Join(", ", candidates)})";
        return false;
    }

    private static IntPtr ResolveLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, LibName, StringComparison.Ordinal))
            return IntPtr.Zero;

        if (_loadedHandle != IntPtr.Zero)
            return _loadedHandle;

        foreach (string candidate in GetPlatformCandidates())
        {
            if (NativeLibrary.TryLoad(candidate, assembly, searchPath, out IntPtr handle))
            {
                _loadedHandle = handle;
                return handle;
            }
        }
        return IntPtr.Zero;
    }

    private static string[] GetPlatformCandidates()
    {
        if (OperatingSystem.IsWindows())
            return ["winsqlite3.dll", "sqlite3.dll"];
        if (OperatingSystem.IsMacOS())
            return ["/usr/lib/libsqlite3.dylib", "libsqlite3.dylib"];
        return ["libsqlite3.so.0", "libsqlite3.so"];
    }

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_open_v2(byte[] filenameUtf8, out IntPtr db, int flags, IntPtr zVfs);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_close_v2(IntPtr db);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_busy_timeout(IntPtr db, int ms);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sqlUtf8, int nByte, out IntPtr stmt, out IntPtr tail);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_step(IntPtr stmt);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_finalize(IntPtr stmt);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_bind_null(IntPtr stmt, int index);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] valueUtf8, int len, IntPtr destructor);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_column_count(IntPtr stmt);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_column_name(IntPtr stmt, int col);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_column_type(IntPtr stmt, int col);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern long sqlite3_column_int64(IntPtr stmt, int col);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_errmsg(IntPtr db);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern IntPtr sqlite3_backup_init(IntPtr destDb, byte[] destName, IntPtr sourceDb, byte[] sourceName);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_backup_step(IntPtr backup, int pages);

    [DllImport(LibName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int sqlite3_backup_finish(IntPtr backup);

    /// <summary>
    /// Online SQLite backup (sqlite3_backup_*): safe while the source connection has
    /// the database open in WAL mode. This is the zero-NuGet equivalent of
    /// SqliteConnection.BackupDatabase.
    /// </summary>
    public static bool BackupDatabase(string sourcePath, string destPath, out string error)
    {
        error = "";
        if (!EnsureLoaded(out string loadError))
        {
            error = loadError;
            return false;
        }
        IntPtr source = IntPtr.Zero;
        IntPtr dest = IntPtr.Zero;
        IntPtr backup = IntPtr.Zero;
        try
        {
            if (File.Exists(destPath)) File.Delete(destPath);
            byte[] sourceBytes = System.Text.Encoding.UTF8.GetBytes(sourcePath + "\0");
            byte[] destBytes = System.Text.Encoding.UTF8.GetBytes(destPath + "\0");
            int rc = sqlite3_open_v2(
                sourceBytes, out source,
                OpenReadWrite | OpenFullMutex, IntPtr.Zero);
            if (rc != SqliteOk || source == IntPtr.Zero)
            {
                error = $"sqlite3_open source rc={rc}";
                return false;
            }
            rc = sqlite3_open_v2(
                destBytes, out dest,
                OpenReadWrite | OpenCreate | OpenFullMutex, IntPtr.Zero);
            if (rc != SqliteOk || dest == IntPtr.Zero)
            {
                error = $"sqlite3_open dest rc={rc}";
                return false;
            }
            sqlite3_busy_timeout(source, 5000);
            sqlite3_busy_timeout(dest, 5000);
            backup = sqlite3_backup_init(dest, "main\0"u8.ToArray(), source, "main\0"u8.ToArray());
            if (backup == IntPtr.Zero)
            {
                error = "sqlite3_backup_init returned null: " + ReadUtf8(sqlite3_errmsg(dest));
                return false;
            }
            for (int attempt = 0; attempt < 20; attempt++)
            {
                rc = sqlite3_backup_step(backup, 128);
                if (rc == SqliteDone) break;
                if (rc == SqliteOk) continue;
                if (rc == SqliteBusy || rc == SqliteLocked)
                {
                    Thread.Sleep(25);
                    continue;
                }
                error = $"sqlite3_backup_step rc={rc}: " + ReadUtf8(sqlite3_errmsg(dest));
                return false;
            }
            if (rc != SqliteDone)
            {
                error = $"sqlite3_backup incomplete rc={rc}";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (backup != IntPtr.Zero) sqlite3_backup_finish(backup);
            if (source != IntPtr.Zero) sqlite3_close_v2(source);
            if (dest != IntPtr.Zero) sqlite3_close_v2(dest);
        }
    }

    public static string ReadUtf8(IntPtr ptr) =>
        ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUTF8(ptr) ?? string.Empty);
}
