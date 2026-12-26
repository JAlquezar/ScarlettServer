using System.IO;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Resources;

public sealed record ResourceIssue(string Severity, string ResourceId, string Code, string Message);

public sealed record ResourceValidationReport(bool Ok, int ResourceCount, IReadOnlyList<ResourceIssue> Issues);

/// <summary>
/// Validates resource directories for duplicate IDs, colliding provides, missing/cyclic
/// dependencies, missing scripts, colliding stream .z* asset names, and duplicate exports.
/// </summary>
public static class ResourceConflictDetector
{
    public static ResourceValidationReport ValidateDirectory(string resourcesDir)
    {
        var manifests = new List<(string Folder, ParsedResourceManifest Manifest)>();
        var issues = new List<ResourceIssue>();

        if (!Directory.Exists(resourcesDir))
            return new ResourceValidationReport(true, 0, issues);

        foreach (string dir in ResourceFolders.Enumerate(resourcesDir))
        {
            ParsedResourceManifest? m = ManifestParser.LoadFromFolder(dir);
            if (m is null) continue;
            manifests.Add((dir, m));
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenProvides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seenStreamNames = new Dictionary<string, (string ResId, string Sha)>(StringComparer.OrdinalIgnoreCase);
        var seenExports = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach ((string folder, ParsedResourceManifest m) in manifests)
        {
            if (!seenIds.Add(m.Id))
                issues.Add(new ResourceIssue("ERROR", m.Id, "duplicate_id", $"Duplicate resource ID '{m.Id}' in '{Path.GetFileName(folder)}'."));

            foreach (string problem in m.Problems) issues.Add(new ResourceIssue("WARN", m.Id, "manifest", problem));

            foreach (string p in m.Provides)
            {
                if (seenProvides.TryGetValue(p, out string? existingOwner) && !existingOwner.Equals(m.Id, StringComparison.OrdinalIgnoreCase))
                    issues.Add(new ResourceIssue("ERROR", m.Id, "provide_conflict", $"Virtual provide '{p}' collides with '{existingOwner}'."));
                else
                    seenProvides[p] = m.Id;
            }

            foreach (string script in m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts))
            {
                if (ManifestParser.SplitForeign(script) is not null) continue;
                string full = Path.Combine(folder, script.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full))
                    issues.Add(new ResourceIssue("ERROR", m.Id, "missing_script", $"Missing script '{script}'."));
            }

            foreach (StreamAssetEntry asset in m.StreamAssets)
            {
                if (seenStreamNames.TryGetValue(asset.FileName, out var prev) &&
                    !prev.ResId.Equals(m.Id, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ResourceIssue("WARN", m.Id, "stream_collision",
                        $"Stream asset '{asset.FileName}' collides with resource '{prev.ResId}'."));
                }
                else
                {
                    seenStreamNames[asset.FileName] = (m.Id, asset.Sha256);
                }
            }

            foreach (string exp in m.Exports.Concat(m.ServerExports))
            {
                string key = $"{m.Id}.{exp}";
                if (!seenExports.TryAdd(key, m.Id))
                    issues.Add(new ResourceIssue("WARN", m.Id, "duplicate_export", $"Duplicate export '{exp}' inside '{m.Id}'."));
            }
        }

        DependencyResolutionResult graph = ResourceGraphResolver.ResolveStartOrder(manifests.Select(x => x.Manifest));
        foreach ((string resId, string missing) in graph.MissingDependencies)
            issues.Add(new ResourceIssue("ERROR", resId, "missing_dependency", $"Missing dependency '{missing}'."));
        foreach (string cyc in graph.CyclicResources)
            issues.Add(new ResourceIssue("ERROR", cyc, "dependency_cycle", $"Dependency cycle involving '{cyc}'."));

        bool ok = !issues.Any(i => i.Severity == "ERROR");
        return new ResourceValidationReport(ok, manifests.Count, issues);
    }
}
