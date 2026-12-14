using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class ResourceManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string EntryFile { get; set; } = "client.json";
    public bool AutoStart { get; set; } = true;
    public bool ClientDistribute { get; set; } = true;
}

public sealed record ResourceInfo(
    string Id,
    string Name,
    string Version,
    string Author,
    string Description,
    string FolderName,
    string EntryFile,
    string Sha256,
    long SizeBytes,
    bool ClientDistribute,
    bool Running);

/// <summary>
/// Discovers, verifies (SHA-256), hot-reloads, and safely serves modular resources from resources/&lt;id&gt;/manifest.json.
/// </summary>
public sealed class ResourcePackService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _resourcesDir;
    private readonly object _gate = new();
    private List<ResourceInfo> _resources = new();
    private readonly HashSet<string> _runningIds = new(StringComparer.OrdinalIgnoreCase);

    public ResourcePackService(string resourcesDir)
    {
        _resourcesDir = resourcesDir;
    }

    public string DirectoryPath => _resourcesDir;

    public IReadOnlyList<ResourceInfo> GetAll()
    {
        lock (_gate)
            return _resources.OrderBy(r => r.Name).ToList();
    }

    public IReadOnlyList<ResourceInfo> ScanAndReload()
    {
        Directory.CreateDirectory(_resourcesDir);
        ScarlettCoreEconomyService.EnsureDefaultResourceFiles(_resourcesDir);
        var discovered = new List<ResourceInfo>();

        foreach (string dir in Directory.EnumerateDirectories(_resourcesDir))
        {
            string manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                ResourceManifest? manifest = JsonSerializer.Deserialize<ResourceManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (manifest is null) continue;

                string folderName = Path.GetFileName(dir);
                string id = string.IsNullOrWhiteSpace(manifest.Id) ? folderName.ToLowerInvariant() : manifest.Id.Trim();
                string entryRel = string.IsNullOrWhiteSpace(manifest.EntryFile) ? "client.json" : manifest.EntryFile.Trim();
                string? entryPath = ResolveSafeFile(dir, entryRel);

                string sha = "";
                long size = 0;
                if (entryPath is not null && File.Exists(entryPath))
                {
                    size = new FileInfo(entryPath).Length;
                    using FileStream fs = File.OpenRead(entryPath);
                    sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                }

                lock (_gate)
                {
                    if (manifest.AutoStart && !_runningIds.Contains(id))
                        _runningIds.Add(id);

                    discovered.Add(new ResourceInfo(
                        id,
                        string.IsNullOrWhiteSpace(manifest.Name) ? folderName : manifest.Name.Trim(),
                        string.IsNullOrWhiteSpace(manifest.Version) ? "1.0.0" : manifest.Version.Trim(),
                        manifest.Author ?? "",
                        manifest.Description ?? "",
                        folderName,
                        entryRel,
                        sha,
                        size,
                        manifest.ClientDistribute,
                        _runningIds.Contains(id)));
                }
            }
            catch
            {
                // Skip invalid resource manifest without stopping reload.
            }
        }

        lock (_gate)
        {
            _resources = discovered;
            return _resources.OrderBy(r => r.Name).ToList();
        }
    }

    public bool IsRunning(string resourceId)
    {
        lock (_gate)
            return _resources.Any(r => r.Id.Equals(resourceId, StringComparison.OrdinalIgnoreCase) && r.Running);
    }

    public string? ResolveResourceFile(string resourceId, string relativeFile)
    {
        ResourceInfo? res;
        lock (_gate)
            res = _resources.FirstOrDefault(r => r.Id.Equals(resourceId, StringComparison.OrdinalIgnoreCase));

        if (res is null)
            return null;

        string resDir = Path.Combine(_resourcesDir, res.FolderName);
        return ResolveSafeFile(resDir, relativeFile);
    }

    public bool SetRunning(string resourceId, bool running)
    {
        lock (_gate)
        {
            int idx = _resources.FindIndex(r => r.Id.Equals(resourceId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return false;
            if (running) _runningIds.Add(_resources[idx].Id);
            else _runningIds.Remove(_resources[idx].Id);
            _resources[idx] = _resources[idx] with { Running = running };
            return true;
        }
    }

    public ResourceInfo CreateSampleResource()
    {
        Directory.CreateDirectory(_resourcesDir);
        string folder = Path.Combine(_resourcesDir, "welcome-banner");
        Directory.CreateDirectory(folder);

        var manifest = new ResourceManifest
        {
            Id = "welcome-banner",
            Name = "Welcome Banner Pack",
            Version = "1.0.0",
            Author = "Scarlett Server",
            Description = "Clean-room starter resource distributed with SHA-256 verification.",
            EntryFile = "client.json",
            AutoStart = true,
            ClientDistribute = true,
        };
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(manifest, JsonOptions));
        File.WriteAllText(Path.Combine(folder, "client.json"), JsonSerializer.Serialize(new
        {
            bannerText = "Welcome to Scarlett Server!",
            syncIntervalMs = 2000,
        }, JsonOptions));

        ScanAndReload();
        return GetAll().First(r => r.Id == "welcome-banner");
    }

    public string? ResolveDownloadPath(string resourceId, string relativeFile)
    {
        ResourceInfo? res;
        lock (_gate)
            res = _resources.FirstOrDefault(r => r.Id.Equals(resourceId, StringComparison.OrdinalIgnoreCase));

        if (res is null || !res.ClientDistribute)
            return null;

        string resDir = Path.Combine(_resourcesDir, res.FolderName);
        return ResolveSafeFile(resDir, relativeFile);
    }

    private static string? ResolveSafeFile(string baseDir, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return null;

        string fullBase = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string fullTarget = Path.GetFullPath(Path.Combine(fullBase, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullTarget.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
            return null;

        return File.Exists(fullTarget) ? fullTarget : null;
    }
}
