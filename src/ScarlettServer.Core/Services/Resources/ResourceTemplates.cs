using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Bazaar;

namespace ScarlettServer.Services.Resources;

/// <summary>/resource new: a resource that already works, to change it. The files are in templates/, and the kit of the phone in bazaar/scarlett-bank.</summary>
public static partial class ResourceTemplates
{
    private const string Prefix = "templates/", Placeholder = "my-resource", Kit = "official/scarlett-bank/";
    private static readonly string[] KitFiles = ["kit.lua", "kit_server.lua", "html/kit.js", "html/kit.css", "html/kit.woff2"];

    public static IReadOnlyList<string> Kinds { get; } = ["empty", "page", "phone"];
    /// <summary>The ones that can also be written in JavaScript.</summary>
    public static bool HasJs(string kind) => kind is "empty" or "page";

    // Windows keeps some names for itself, and a folder with one of them cannot be deleted afterwards.
    [GeneratedRegex(@"^(?!(?:con|prn|aux|nul|com\d|lpt\d)$)[a-z][a-z0-9_-]{1,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex GoodName();

    /// <summary>The files of a kind, by their place in the resource.</summary>
    public static IReadOnlyDictionary<string, byte[]> Files(string kind, string name, bool js)
    {
        Assembly here = Assembly.GetExecutingAssembly();
        var all = here.GetManifestResourceNames().ToDictionary(n => n.Replace('\\', '/'), StringComparer.Ordinal);
        string[] from = kind == "phone" ? [$"{Prefix}phone/"] : [$"{Prefix}{kind}/both/", $"{Prefix}{kind}/{(js ? "js" : "lua")}/"];
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string folder in from)
            foreach ((string path, string resource) in all.Where(n => n.Key.StartsWith(folder, StringComparison.Ordinal))) files[path[folder.Length..]] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Bytes(resource)).Replace(Placeholder, name));
        if (kind == "phone") foreach (string file in KitFiles) files[file] = Bytes(all[Kit + file]);
        return files;

        byte[] Bytes(string resource)
        {
            using Stream from = here.GetManifestResourceStream(resource)!;
            byte[] content = new byte[from.Length];
            from.ReadExactly(content);
            return content;
        }
    }

    /// <summary>Null when it was made. If not, why not. It never writes over anything.</summary>
    public static string? Create(string resources, string kind, string name, bool js)
    {
        if (!Kinds.Contains(kind)) return $"There is no '{kind}'. It can be: {string.Join(", ", Kinds)}";
        if (js && !HasJs(kind)) return $"'{kind}' is only in Lua";
        if (!GoodName().IsMatch(name)) return "The name has from 2 to 40 small letters, numbers, - and _, and begins with a letter";
        if (BaseResources.Names.Contains(name) || OfficialResources.Names.Contains(name)) return $"'{name}' is the name of one of Scarlett. Choose another one";
        if (ResourceFolders.Enumerate(resources).Any(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase))) return $"There is already a resource called '{name}'";
        string to = Path.Combine(resources, name), making = Path.Combine(resources, $".new-{name}");  // the ones that begin with a dot are not read
        if (Path.Exists(to)) return $"There is already a folder called '{name}'";
        try
        {
            if (Directory.Exists(making)) Directory.Delete(making, recursive: true);
            foreach ((string path, byte[] content) in Files(kind, name, js))
            {
                string file = Path.Combine(making, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, content);
            }
            Directory.Move(making, to);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"It could not be written: {ex.Message}"; }
    }
}
