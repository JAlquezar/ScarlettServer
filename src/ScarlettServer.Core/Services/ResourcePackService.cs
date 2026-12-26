using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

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
    private Dictionary<string, ParsedResourceManifest> _parsed = new(StringComparer.OrdinalIgnoreCase);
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

    public IReadOnlyList<ParsedResourceManifest> GetParsedManifests()
    {
        lock (_gate) return _parsed.Values.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public ParsedResourceManifest? GetParsedManifest(string resourceId)
    {
        lock (_gate) return _parsed.TryGetValue(resourceId, out var m) ? m : null;
    }

    public IReadOnlyList<ResourceInfo> ScanAndReload()
    {
        Directory.CreateDirectory(_resourcesDir);
        ScarlettCoreEconomyService.EnsureDefaultResourceFiles(_resourcesDir);
        var discovered = new List<ResourceInfo>();
        var parsedMap = new Dictionary<string, ParsedResourceManifest>(StringComparer.OrdinalIgnoreCase);

        foreach (string dir in ResourceFolders.Enumerate(_resourcesDir))
        {
            ParsedResourceManifest? parsed = ManifestParser.LoadFromFolder(dir);
            if (parsed is null)
                continue;

            try
            {
                string folderName = Path.GetRelativePath(_resourcesDir, dir).Replace('\\', '/');
                string id = parsed.Id;
                if (parsedMap.ContainsKey(id)) continue;  // two folders with the same name: the first one stays, and the validation says it
                string entryRel = parsed.Files.FirstOrDefault()
                    ?? parsed.ClientScripts.FirstOrDefault()
                    ?? parsed.SharedScripts.FirstOrDefault()
                    ?? "client.json";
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
                    if (parsed.AutoStart && !_runningIds.Contains(id))
                        _runningIds.Add(id);

                    parsedMap[id] = parsed;
                    discovered.Add(new ResourceInfo(
                        id,
                        parsed.Name,
                        parsed.Version,
                        parsed.Author,
                        parsed.Description,
                        folderName,
                        entryRel,
                        sha,
                        size,
                        parsed.ClientDistribute,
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
            _parsed = parsedMap;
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

    /// <summary>Folder and manifest of a resource, whether it is running or not. Also by a name that it provides.</summary>
    public (ParsedResourceManifest Manifest, string Directory)? Find(string resourceId)
    {
        lock (_gate)
        {
            ResourceInfo? r = _resources.FirstOrDefault(x => x.Id.Equals(resourceId, StringComparison.OrdinalIgnoreCase))
                ?? _resources.FirstOrDefault(x => _parsed.TryGetValue(x.Id, out ParsedResourceManifest? p) && p.Provides.Contains(resourceId, StringComparer.OrdinalIgnoreCase));
            return r is not null && _parsed.TryGetValue(r.Id, out ParsedResourceManifest? m) ? (m, Path.Combine(_resourcesDir, r.FolderName)) : null;
        }
    }

    /// <summary>The resources of a group, "[name]", or the one with that name.</summary>
    public IReadOnlyList<string> Named(string name)
    {
        if (!ResourceFolders.IsGroup(name)) return Find(name) is { } one ? [one.Manifest.Id] : [];
        lock (_gate) return _resources.Where(r => ResourceFolders.IsIn(r.FolderName, name)).Select(r => r.Id).ToList();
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

        if (GetParsedManifest(res.Id) is not { } manifest || !ManifestParser.IsForClient(manifest, relativeFile))
            return null;

        string resDir = Path.Combine(_resourcesDir, res.FolderName);
        return ResolveSafeFile(resDir, relativeFile);
    }

    private static string? ResolveSafeFile(string baseDir, string relativePath)
    {
        return ManifestParser.SafePath(baseDir, relativePath);
    }
}
