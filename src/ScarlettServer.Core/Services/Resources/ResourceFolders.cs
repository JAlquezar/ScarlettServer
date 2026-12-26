using System.IO;

namespace ScarlettServer.Services.Resources;

/// <summary>
/// Where the resources are. A folder whose name is between brackets only groups others, as in FiveM, and may hold more groups.
/// </summary>
public static class ResourceFolders
{
    private const int MaxDepth = 8;

    public static bool IsGroup(string name) => name.Length > 2 && name[0] == '[' && name[^1] == ']';

    /// <summary>Every folder that may be a resource, always in the same order.</summary>
    public static IEnumerable<string> Enumerate(string root, int depth = 0)
    {
        if (!Directory.Exists(root) || depth > MaxDepth) yield break;
        foreach (string dir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith('.')) continue;
            if (!IsGroup(name)) yield return dir;
            else foreach (string inside in Enumerate(dir, depth + 1)) yield return inside;
        }
    }

    /// <summary>The folder of the resource to which something inside belongs, from the folder of all of them. Empty for none.</summary>
    public static string FolderOf(string relativePath)
    {
        string[] parts = relativePath.Split('/', '\\');
        int own = Array.FindIndex(parts, p => !IsGroup(p));
        return own < 0 || parts[own].Length == 0 || parts[own].StartsWith('.') ? "" : string.Join('/', parts[..(own + 1)]);
    }

    /// <summary>True when the folder of a resource hangs from that group.</summary>
    public static bool IsIn(string folder, string group) => folder.Split('/', '\\')[..^1].Contains(group, StringComparer.OrdinalIgnoreCase);
}
