using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Storage;

public sealed record StructuredKvpRow(string Ns, string Key, string Value, long UpdatedMs);

public sealed record StructuredBagRow(string BagName, string Key, string ValueJson, bool Replicated, long Version, long UpdatedMs);

internal sealed class FallbackStorageFile
{
    public List<StructuredKvpRow> Kvp { get; set; } = new();
    public List<StructuredBagRow> Bags { get; set; } = new();
}

/// <summary>
/// Thread-safe structured persistence backed by native OS SQLite3 (WAL mode) with automatic
/// migrations and a transparent atomic JSON fallback when native SQLite is unavailable.
/// </summary>
public sealed class StructuredStorageService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly string _dbPath;
    private readonly string _fallbackPath;
    private IntPtr _db;
    private FallbackStorageFile _fallback = new();

    public string BackendName { get; }
    public string DbPath => _dbPath;

    public StructuredStorageService(string dataDir, bool forceFallback = false)
    {
        Directory.CreateDirectory(dataDir);
        _dbPath = Path.Combine(dataDir, "scarlett.db");
        _fallbackPath = Path.Combine(dataDir, "scarlett_storage_fallback.json");

        if (!forceFallback && SqliteNative.EnsureLoaded(out _))
        {
            BackendName = "sqlite3";
        }
        else
        {
            BackendName = "json-fallback";
            LoadFallbackUnlocked();
        }
    }

    public void EnsureInitialized()
    {
        if (BackendName != "sqlite3") return;
        lock (_gate)
        {
            EnsureOpenUnlocked();
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            if (_db != IntPtr.Zero)
            {
                SqliteNative.sqlite3_close_v2(_db);
                _db = IntPtr.Zero;
            }
        }
    }

    public int ExecuteNonQuery(string sql, params object?[] parameters)
    {
        lock (_gate)
        {
            if (BackendName != "sqlite3" || !EnsureOpenUnlocked())
                throw new InvalidOperationException("SQLite backend is inactive (using json-fallback).");

            return ExecuteNonQueryUnlocked(sql, parameters);
        }
    }

    public List<Dictionary<string, object?>> Query(string sql, params object?[] parameters)
    {
        lock (_gate)
        {
            if (BackendName != "sqlite3" || !EnsureOpenUnlocked())
                throw new InvalidOperationException("SQLite backend is inactive (using json-fallback).");

            var rows = new List<Dictionary<string, object?>>();
            IntPtr stmt = PrepareAndBindUnlocked(sql, parameters);
            try
            {
                int colCount = SqliteNative.sqlite3_column_count(stmt);
                while (true)
                {
                    int rc = SqliteNative.sqlite3_step(stmt);
                    if (rc == SqliteNative.SqliteDone) break;
                    if (rc != SqliteNative.SqliteRow)
                        throw new InvalidOperationException($"sqlite3_step error {rc}: {SqliteNative.ReadUtf8(SqliteNative.sqlite3_errmsg(_db))}");

                    var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < colCount; i++)
                    {
                        string name = SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_name(stmt, i));
                        int type = SqliteNative.sqlite3_column_type(stmt, i);
                        row[name] = type switch
                        {
                            5 => null,
                            1 => SqliteNative.sqlite3_column_int64(stmt, i),
                            _ => SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_text(stmt, i)),
                        };
                    }
                    rows.Add(row);
                }
            }
            finally
            {
                SqliteNative.sqlite3_finalize(stmt);
            }
            return rows;
        }
    }

    public void UpsertKvp(string ns, string key, string value, long updatedMs)
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3" && EnsureOpenUnlocked())
            {
                ExecuteNonQueryUnlocked(
                    "INSERT INTO kvp_store (ns, k, v, updated_ms) VALUES (?1, ?2, ?3, ?4) ON CONFLICT(ns, k) DO UPDATE SET v=excluded.v, updated_ms=excluded.updated_ms;",
                    ns, key, value, updatedMs);
                return;
            }

            _fallback.Kvp.RemoveAll(r => r.Ns.Equals(ns, StringComparison.OrdinalIgnoreCase) && r.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            _fallback.Kvp.Add(new StructuredKvpRow(ns, key, value, updatedMs));
            SaveFallbackUnlocked();
        }
    }

    public string? GetKvp(string ns, string key)
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3" && EnsureOpenUnlocked())
            {
                var rows = QueryUnlocked("SELECT v FROM kvp_store WHERE ns = ?1 AND k = ?2 LIMIT 1;", ns, key);
                return rows.Count > 0 ? rows[0]["v"]?.ToString() : null;
            }
            return _fallback.Kvp.FirstOrDefault(r => r.Ns.Equals(ns, StringComparison.OrdinalIgnoreCase) && r.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value;
        }
    }

    public bool DeleteKvp(string ns, string key)
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3" && EnsureOpenUnlocked())
            {
                var existing = QueryUnlocked("SELECT 1 FROM kvp_store WHERE ns = ?1 AND k = ?2 LIMIT 1;", ns, key);
                if (existing.Count == 0) return false;
                ExecuteNonQueryUnlocked("DELETE FROM kvp_store WHERE ns = ?1 AND k = ?2;", ns, key);
                return true;
            }
            int removed = _fallback.Kvp.RemoveAll(r => r.Ns.Equals(ns, StringComparison.OrdinalIgnoreCase) && r.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveFallbackUnlocked();
            return removed > 0;
        }
    }

    public IReadOnlyList<StructuredKvpRow> FindKvpByPrefix(string ns, string prefix)
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3" && EnsureOpenUnlocked())
            {
                var all = QueryUnlocked("SELECT ns, k, v, updated_ms FROM kvp_store WHERE ns = ?1 ORDER BY k ASC;", ns);
                return all
                    .Select(r => new StructuredKvpRow(r["ns"]?.ToString() ?? ns, r["k"]?.ToString() ?? "", r["v"]?.ToString() ?? "", Convert.ToInt64(r["updated_ms"] ?? 0L, CultureInfo.InvariantCulture)))
                    .Where(r => string.IsNullOrEmpty(prefix) || r.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            return _fallback.Kvp
                .Where(r => r.Ns.Equals(ns, StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(prefix) || r.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public void UpsertStateBag(StructuredBagRow row)
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3" && EnsureOpenUnlocked())
            {
                ExecuteNonQueryUnlocked(
                    "INSERT INTO state_bags (bag, k, value_json, replicated, version, updated_ms) VALUES (?1, ?2, ?3, ?4, ?5, ?6) ON CONFLICT(bag, k) DO UPDATE SET value_json=excluded.value_json, replicated=excluded.replicated, version=excluded.version, updated_ms=excluded.updated_ms;",
                    row.BagName, row.Key, row.ValueJson, row.Replicated ? 1L : 0L, row.Version, row.UpdatedMs);
                return;
            }

            _fallback.Bags.RemoveAll(b => b.BagName.Equals(row.BagName, StringComparison.OrdinalIgnoreCase) && b.Key.Equals(row.Key, StringComparison.OrdinalIgnoreCase));
            _fallback.Bags.Add(row);
            SaveFallbackUnlocked();
        }
    }

    public IReadOnlyList<StructuredBagRow> LoadAllStateBags()
    {
        lock (_gate)
        {
            if (BackendName == "sqlite3")
            {
                if (!File.Exists(_dbPath)) return Array.Empty<StructuredBagRow>();
                if (!EnsureOpenUnlocked()) return Array.Empty<StructuredBagRow>();
                var rows = QueryUnlocked("SELECT bag, k, value_json, replicated, version, updated_ms FROM state_bags;");
                return rows.Select(r => new StructuredBagRow(
                    r["bag"]?.ToString() ?? "",
                    r["k"]?.ToString() ?? "",
                    r["value_json"]?.ToString() ?? "null",
                    Convert.ToInt64(r["replicated"] ?? 1L, CultureInfo.InvariantCulture) != 0,
                    Convert.ToInt64(r["version"] ?? 1L, CultureInfo.InvariantCulture),
                    Convert.ToInt64(r["updated_ms"] ?? 0L, CultureInfo.InvariantCulture))).ToList();
            }
            return _fallback.Bags.ToList();
        }
    }

    private bool EnsureOpenUnlocked()
    {
        if (_db != IntPtr.Zero) return true;
        if (BackendName != "sqlite3") return false;
        if (!TryOpenSqlite(out IntPtr handle)) return false;
        _db = handle;
        InitializeSchemaUnlocked();
        return true;
    }

    private bool TryOpenSqlite(out IntPtr handle)
    {
        handle = IntPtr.Zero;
        byte[] pathBytes = Encoding.UTF8.GetBytes(_dbPath + "\0");
        int rc = SqliteNative.sqlite3_open_v2(
            pathBytes,
            out IntPtr db,
            SqliteNative.OpenReadWrite | SqliteNative.OpenCreate | SqliteNative.OpenFullMutex,
            IntPtr.Zero);

        if (rc != SqliteNative.SqliteOk || db == IntPtr.Zero)
        {
            if (db != IntPtr.Zero) SqliteNative.sqlite3_close_v2(db);
            return false;
        }

        SqliteNative.sqlite3_busy_timeout(db, 5000);
        handle = db;
        return true;
    }

    private void InitializeSchemaUnlocked()
    {
        ExecuteNonQueryUnlocked("PRAGMA journal_mode=WAL;");
        ExecuteNonQueryUnlocked("PRAGMA synchronous=NORMAL;");
        ExecuteNonQueryUnlocked("PRAGMA foreign_keys=ON;");
        ExecuteNonQueryUnlocked("CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY, applied_utc TEXT NOT NULL);");
        ExecuteNonQueryUnlocked("CREATE TABLE IF NOT EXISTS kvp_store (ns TEXT NOT NULL, k TEXT NOT NULL, v TEXT NOT NULL, updated_ms INTEGER NOT NULL, PRIMARY KEY (ns, k));");
        ExecuteNonQueryUnlocked("CREATE TABLE IF NOT EXISTS state_bags (bag TEXT NOT NULL, k TEXT NOT NULL, value_json TEXT NOT NULL, replicated INTEGER NOT NULL, version INTEGER NOT NULL, updated_ms INTEGER NOT NULL, PRIMARY KEY (bag, k));");
        ExecuteNonQueryUnlocked("INSERT OR IGNORE INTO schema_migrations (version, applied_utc) VALUES (1, ?1);", DateTimeOffset.UtcNow.ToString("O"));
    }

    private List<Dictionary<string, object?>> QueryUnlocked(string sql, params object?[] parameters)
    {
        var rows = new List<Dictionary<string, object?>>();
        IntPtr stmt = PrepareAndBindUnlocked(sql, parameters);
        try
        {
            int colCount = SqliteNative.sqlite3_column_count(stmt);
            while (true)
            {
                int rc = SqliteNative.sqlite3_step(stmt);
                if (rc == SqliteNative.SqliteDone) break;
                if (rc != SqliteNative.SqliteRow)
                    throw new InvalidOperationException($"sqlite3_step error {rc}");
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < colCount; i++)
                {
                    string name = SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_name(stmt, i));
                    int type = SqliteNative.sqlite3_column_type(stmt, i);
                    row[name] = type == 5 ? null : (type == 1 ? SqliteNative.sqlite3_column_int64(stmt, i) : SqliteNative.ReadUtf8(SqliteNative.sqlite3_column_text(stmt, i)));
                }
                rows.Add(row);
            }
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
        return rows;
    }

    private int ExecuteNonQueryUnlocked(string sql, params object?[] parameters)
    {
        IntPtr stmt = PrepareAndBindUnlocked(sql, parameters);
        try
        {
            int rc;
            do { rc = SqliteNative.sqlite3_step(stmt); }
            while (rc == SqliteNative.SqliteRow);
            if (rc != SqliteNative.SqliteDone && rc != SqliteNative.SqliteOk)
                throw new InvalidOperationException($"sqlite3_step failed ({rc}): {SqliteNative.ReadUtf8(SqliteNative.sqlite3_errmsg(_db))}");
            return 0;
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
    }

    private IntPtr PrepareAndBindUnlocked(string sql, params object?[] parameters)
    {
        byte[] sqlBytes = Encoding.UTF8.GetBytes(sql);
        int rc = SqliteNative.sqlite3_prepare_v2(_db, sqlBytes, sqlBytes.Length, out IntPtr stmt, out _);
        if (rc != SqliteNative.SqliteOk || stmt == IntPtr.Zero)
            throw new InvalidOperationException($"sqlite3_prepare_v2 failed ({rc}): {SqliteNative.ReadUtf8(SqliteNative.sqlite3_errmsg(_db))}");

        try
        {
            for (int i = 0; i < parameters.Length; i++)
            {
                object? p = parameters[i];
                int idx = i + 1;
                int brc = p switch
                {
                    null => SqliteNative.sqlite3_bind_null(stmt, idx),
                    int iv => SqliteNative.sqlite3_bind_int64(stmt, idx, iv),
                    long lv => SqliteNative.sqlite3_bind_int64(stmt, idx, lv),
                    bool bv => SqliteNative.sqlite3_bind_int64(stmt, idx, bv ? 1L : 0L),
                    _ => BindText(stmt, idx, Convert.ToString(p, CultureInfo.InvariantCulture) ?? ""),
                };
                if (brc != SqliteNative.SqliteOk)
                    throw new InvalidOperationException($"sqlite3_bind failed at {idx}: {brc}");
            }
            return stmt;
        }
        catch
        {
            SqliteNative.sqlite3_finalize(stmt);
            throw;
        }
    }

    private static int BindText(IntPtr stmt, int idx, string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        return SqliteNative.sqlite3_bind_text(stmt, idx, utf8, utf8.Length, SqliteNative.Transient);
    }

    private void LoadFallbackUnlocked()
    {
        try
        {
            if (File.Exists(_fallbackPath))
                _fallback = JsonSerializer.Deserialize<FallbackStorageFile>(File.ReadAllText(_fallbackPath), JsonOptions) ?? new();
        }
        catch { _fallback = new(); }
    }

    private void SaveFallbackUnlocked()
    {
        string tmp = _fallbackPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_fallback, JsonOptions));
        File.Move(tmp, _fallbackPath, overwrite: true);
    }

    public void Dispose() => Close();
}
