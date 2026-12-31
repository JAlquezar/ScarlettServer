using System.IO;

namespace ScarlettServer.Services.Resources;

/// <summary>
/// Where the resources are. A folder whose name is between brackets only groups others, as in FiveM, and may hold more groups.
/// One that has no manifest and has resources inside counts as a group too: it is what comes out of the ZIP of a set, like the one of ESX.
/// </summary>
public static class ResourceFolders
{
    private const int MaxDepth = 8;

    public static bool IsGroup(string name) => name.Length > 2 && name[0] == '[' && name[^1] == ']';

    private static bool HasManifest(string dir) => File.Exists(Path.Combine(dir, "fxmanifest.lua")) || File.Exists(Path.Combine(dir, "__resource.lua"));

    /// <summary>A folder with no manifest that has groups or resources inside, two folders down at most.</summary>
    private static bool Wraps(string dir, int deep = 2)
    {
        if (deep == 0 || HasManifest(dir)) return false;
        try { return Directory.EnumerateDirectories(dir).Any(d => IsGroup(Path.GetFileName(d)) || HasManifest(d) || Wraps(d, deep - 1)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }  // it stays as one that has no manifest
    }

    /// <summary>Every folder that may be a resource, always in the same order.</summary>
    public static IEnumerable<string> Enumerate(string root, int depth = 0)
    {
        if (!Directory.Exists(root) || depth > MaxDepth) yield break;
        foreach (string dir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith('.')) continue;
            if (!IsGroup(name) && !Wraps(dir)) yield return dir;
            else foreach (string inside in Enumerate(dir, depth + 1)) yield return inside;
        }
    }

    /// <summary>The folder of the resource to which something inside belongs, from the folder of all of them. Empty for none.</summary>
    /// <param name="root">The folder of all of them, to know which ones wrap others. Without it only the brackets count.</param>
    public static string FolderOf(string relativePath, string? root = null)
    {
        string[] parts = relativePath.Split('/', '\\');
        for (int own = 0; own < parts.Length && parts[own].Length > 0 && !parts[own].StartsWith('.'); own++)
        {
            string here = string.Join('/', parts[..(own + 1)]);
            if (!IsGroup(parts[own]) && (root is null || !Wraps(Path.Combine(root, here)))) return here;
        }
        return "";
    }

    /// <summary>True when the folder of a resource hangs from that group.</summary>
    public static bool IsIn(string folder, string group) => folder.Split('/', '\\')[..^1].Contains(group, StringComparer.OrdinalIgnoreCase);
}
