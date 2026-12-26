using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Resources;

public sealed record DependencyResolutionResult(
    IReadOnlyList<ParsedResourceManifest> StartOrder,
    IReadOnlyList<(string ResourceId, string MissingDependency)> MissingDependencies,
    IReadOnlyList<string> CyclicResources);

/// <summary>
/// Resolves resource startup order via deterministic Kahn topological sort across explicit
/// resource IDs and virtual 'provides' aliases, detecting missing dependencies and cycles.
/// </summary>
public static class ResourceGraphResolver
{
    public static DependencyResolutionResult ResolveStartOrder(IEnumerable<ParsedResourceManifest> manifests)
    {
        var list = manifests.Where(m => !string.IsNullOrWhiteSpace(m.Id)).ToList();
        var byId = new Dictionary<string, ParsedResourceManifest>(StringComparer.OrdinalIgnoreCase);
        var providerMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (ParsedResourceManifest m in list)
        {
            if (!byId.ContainsKey(m.Id)) byId[m.Id] = m;
            providerMap[m.Id] = m.Id;
            foreach (string prov in m.Provides)
            {
                if (!providerMap.ContainsKey(prov))
                    providerMap[prov] = m.Id;
            }
        }

        var inDegree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var edges = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in byId.Keys)
        {
            inDegree[id] = 0;
            edges[id] = new List<string>();
        }

        var missing = new List<(string ResourceId, string MissingDependency)>();
        foreach (ParsedResourceManifest m in byId.Values)
        {
            foreach (string rawDep in m.Dependencies)
            {
                string dep = rawDep.Trim();
                if (dep.StartsWith('/')) continue;  // "/server:5000" or "/onesync" ask for an artifact of FiveM, not for a resource
                if (!providerMap.TryGetValue(dep, out string? providerId))
                {
                    missing.Add((m.Id, dep));
                    continue;
                }
                if (string.Equals(providerId, m.Id, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!edges[providerId].Contains(m.Id, StringComparer.OrdinalIgnoreCase))
                {
                    edges[providerId].Add(m.Id);
                    inDegree[m.Id]++;
                }
            }
        }

        var ready = new List<string>(inDegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        ready.Sort(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<ParsedResourceManifest>(byId.Count);

        while (ready.Count > 0)
        {
            string cur = ready[0];
            ready.RemoveAt(0);
            ordered.Add(byId[cur]);

            foreach (string next in edges[cur])
            {
                inDegree[next]--;
                if (inDegree[next] == 0)
                {
                    ready.Add(next);
                    ready.Sort(StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        var cycles = inDegree.Where(kv => kv.Value > 0).Select(kv => kv.Key).OrderBy(x => x).ToList();
        return new DependencyResolutionResult(ordered, missing, cycles);
    }
}
