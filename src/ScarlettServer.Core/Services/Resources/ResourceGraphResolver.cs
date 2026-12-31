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
    /// <param name="uses">What a resource uses without declaring it. It goes after them when it is possible: two that use each other start anyway.</param>
    /// <param name="turn">Who goes first among the ones that can start, from low to high. With the same turn, by their names.</param>
    public static DependencyResolutionResult ResolveStartOrder(
        IEnumerable<ParsedResourceManifest> manifests, Func<ParsedResourceManifest, IEnumerable<string>>? uses = null, Func<string, int>? turn = null)
    {
        var byId = new Dictionary<string, ParsedResourceManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (ParsedResourceManifest m in manifests.Where(m => !string.IsNullOrWhiteSpace(m.Id))) byId.TryAdd(m.Id, m);
        var providers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in byId.Keys) providers[id] = id;
        foreach (ParsedResourceManifest m in byId.Values) foreach (string name in m.Provides) providers.TryAdd(name, m.Id);

        var needs = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var wishes = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<(string ResourceId, string MissingDependency)>();
        foreach (ParsedResourceManifest m in byId.Values)
        {
            HashSet<string> need = needs[m.Id] = new(StringComparer.OrdinalIgnoreCase), wish = wishes[m.Id] = new(StringComparer.OrdinalIgnoreCase);
            // "/server:5000" or "/onesync" ask for an artifact of FiveM, not for a resource.
            foreach (string name in m.Dependencies.Select(d => d.Trim()).Where(d => !d.StartsWith('/')))
            {
                if (providers.TryGetValue(name, out string? who)) need.Add(who);
                else missing.Add((m.Id, name));
            }
            foreach (string name in uses?.Invoke(m) ?? []) if (providers.TryGetValue(name, out string? who)) wish.Add(who);
            need.Remove(m.Id);
            wish.Remove(m.Id);
        }

        List<string> left = [.. byId.Keys.OrderBy(id => turn?.Invoke(id) ?? 0).ThenBy(id => id, StringComparer.OrdinalIgnoreCase)];
        var ordered = new List<ParsedResourceManifest>(byId.Count);
        while (left.Count > 0)
        {
            List<string> able = left.Where(id => needs[id].Count == 0).ToList();
            if (able.Count == 0) break;
            // When everybody waits for a wish, they wait for each other: the one with the fewest goes first.
            string next = able.Find(id => wishes[id].Count == 0) ?? able.MinBy(id => wishes[id].Count)!;
            ordered.Add(byId[next]);
            left.Remove(next);
            foreach (string id in left) { needs[id].Remove(next); wishes[id].Remove(next); }
        }
        return new DependencyResolutionResult(ordered, missing, left.OrderBy(x => x).ToList());
    }
}
