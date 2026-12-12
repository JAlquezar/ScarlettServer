using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record SaveTemplateInfo(
    bool HasTemplate,
    string FileName,
    string Sha256,
    long SizeBytes,
    DateTimeOffset? UpdatedUtc);

public sealed class ServerSaveTemplateService
{
    private const long MaxTemplateBytes = 64L * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly object _gate = new();
    private readonly string _dir;
    private readonly string _zipPath;
    private readonly string _metaPath;
    private SaveTemplateInfo _info;

    public ServerSaveTemplateService(string dataDir)
    {
        _dir = Path.Combine(dataDir, "online-save");
        Directory.CreateDirectory(_dir);
        _zipPath = Path.Combine(_dir, "online-save-template.zip");
        _metaPath = Path.Combine(_dir, "online-save-meta.json");
        _info = LoadOrRepair();
    }

    public SaveTemplateInfo GetInfo()
    {
        lock (_gate) return _info;
    }

    public bool TryGetTemplatePath(out string path, out SaveTemplateInfo info)
    {
        lock (_gate)
        {
            path = _zipPath;
            info = _info;
            return _info.HasTemplate && File.Exists(_zipPath);
        }
    }

    public (bool Ok, string Message, SaveTemplateInfo Info) SetTemplateFromFile(string sourceZipPath)
    {
        if (string.IsNullOrWhiteSpace(sourceZipPath) || !File.Exists(sourceZipPath))
            return (false, "Source zip file does not exist.", GetInfo());

        var fi = new FileInfo(sourceZipPath);
        if (fi.Length < 128 || fi.Length > MaxTemplateBytes)
            return (false, "Zip size must be between 128 bytes and 64 MB.", GetInfo());

        byte[] bytes = File.ReadAllBytes(sourceZipPath);
        if (!IsValidSaveZip(bytes))
            return (false, "Invalid save zip: expected saves/, storage/, 0009, or SARC entries.", GetInfo());

        string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string safeName = Path.GetFileName(sourceZipPath);

        lock (_gate)
        {
            string tmp = _zipPath + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, _zipPath, overwrite: true);
            _info = new SaveTemplateInfo(true, safeName, sha, bytes.LongLength, DateTimeOffset.UtcNow);
            File.WriteAllText(_metaPath, JsonSerializer.Serialize(_info, JsonOptions));
            return (true, $"Online save template active ({bytes.LongLength / 1024} KB).", _info);
        }
    }

    public SaveTemplateInfo ClearTemplate()
    {
        lock (_gate)
        {
            if (File.Exists(_zipPath)) File.Delete(_zipPath);
            _info = new SaveTemplateInfo(false, "", "", 0, null);
            File.WriteAllText(_metaPath, JsonSerializer.Serialize(_info, JsonOptions));
            return _info;
        }
    }

    private SaveTemplateInfo LoadOrRepair()
    {
        SaveTemplateInfo empty = new(false, "", "", 0, null);
        try
        {
            if (File.Exists(_metaPath))
            {
                SaveTemplateInfo? loaded = JsonSerializer.Deserialize<SaveTemplateInfo>(File.ReadAllText(_metaPath), JsonOptions);
                if (loaded is not null) empty = loaded;
            }
        }
        catch { /* fallback below */ }

        bool exists = File.Exists(_zipPath);
        if (empty.HasTemplate != exists)
        {
            empty = exists
                ? new SaveTemplateInfo(true, string.IsNullOrWhiteSpace(empty.FileName) ? "online-save-template.zip" : empty.FileName,
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_zipPath))).ToLowerInvariant(),
                    new FileInfo(_zipPath).Length, DateTimeOffset.UtcNow)
                : new SaveTemplateInfo(false, "", "", 0, null);
        }
        return empty;
    }

    private static bool IsValidSaveZip(byte[] zipBytes)
    {
        try
        {
            using var ms = new MemoryStream(zipBytes, writable: false);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string norm = entry.FullName.Replace('\\', '/');
                if (norm.Contains("saves/", StringComparison.OrdinalIgnoreCase) ||
                    norm.Contains("storage/", StringComparison.OrdinalIgnoreCase) ||
                    norm.Contains("0009", StringComparison.OrdinalIgnoreCase) ||
                    norm.Contains("SARC", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
        catch { return false; }
    }
}
