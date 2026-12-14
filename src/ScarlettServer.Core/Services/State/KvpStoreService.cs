using System.Globalization;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.State;

/// <summary>
/// Namespaced Key-Value persistence (SetResourceKvp equivalent) backed by StructuredStorageService.
/// </summary>
public sealed class KvpStoreService
{
    private readonly StructuredStorageService _storage;

    public KvpStoreService(StructuredStorageService storage)
    {
        _storage = storage;
    }

    public void SetString(string ns, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(ns) || string.IsNullOrWhiteSpace(key)) return;
        _storage.UpsertKvp(ns.Trim(), key.Trim(), value ?? string.Empty, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public string? GetString(string ns, string key)
    {
        if (string.IsNullOrWhiteSpace(ns) || string.IsNullOrWhiteSpace(key)) return null;
        return _storage.GetKvp(ns.Trim(), key.Trim());
    }

    public void SetInt(string ns, string key, long value) =>
        SetString(ns, key, value.ToString(CultureInfo.InvariantCulture));

    public long? GetInt(string ns, string key) =>
        long.TryParse(GetString(ns, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : null;

    public void SetFloat(string ns, string key, double value) =>
        SetString(ns, key, value.ToString("R", CultureInfo.InvariantCulture));

    public double? GetFloat(string ns, string key) =>
        double.TryParse(GetString(ns, key), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    public bool Delete(string ns, string key)
    {
        if (string.IsNullOrWhiteSpace(ns) || string.IsNullOrWhiteSpace(key)) return false;
        return _storage.DeleteKvp(ns.Trim(), key.Trim());
    }

    public IReadOnlyList<StructuredKvpRow> FindPrefix(string ns, string prefix = "")
    {
        if (string.IsNullOrWhiteSpace(ns)) return Array.Empty<StructuredKvpRow>();
        return _storage.FindKvpByPrefix(ns.Trim(), prefix ?? string.Empty);
    }
}
