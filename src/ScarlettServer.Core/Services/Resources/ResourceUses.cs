using System.IO;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Resources;

/// <summary>
/// The resources that another one uses without saying it in its manifest: the ones whose files it runs, and the ones that it calls
/// while it loads. In FiveM the owner writes the order by hand in server.cfg; here it is read from the resource itself.
/// </summary>
public static partial class ResourceUses
{
    private const int MaxScriptBytes = 1 << 20;

    /// <summary>A line that is not inside a function calls when the file is read: exports['name']:Something() or exports.name.Something().</summary>
    [GeneratedRegex(@"^(?![ \t]|--)[^\n]*?\bexports(?:\s*\[\s*['""]([\w.-]+)['""]\s*\]|\.(\w+))\s*[:.\[]", RegexOptions.Multiline)]
    private static partial Regex CallWhileLoading();

    public static IReadOnlySet<string> Of(ParsedResourceManifest m, string directory)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string script in m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (ManifestParser.SplitForeign(script) is { } foreign) { used.Add(foreign.Resource); continue; }
            if (!script.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || ManifestParser.SafePath(directory, script) is not { } path) continue;
            try
            {
                if (new FileInfo(path).Length > MaxScriptBytes) continue;
                foreach (Match call in CallWhileLoading().Matches(File.ReadAllText(path))) used.Add(call.Groups[1].Success ? call.Groups[1].Value : call.Groups[2].Value);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* whoever starts it will say that it cannot be read */ }
        }
        used.Remove(m.Id);
        return used;
    }
}
