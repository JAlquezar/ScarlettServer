using System.IO;
using System.Reflection;

namespace ScarlettServer.Services.Resources;

/// <summary>
/// The resources that come inside the server: any server has them on without copying a file, also the ones that were installed before
/// they existed. One with the same name in the folder of the owner takes their place.
/// </summary>
public static class BaseResources
{
    private const string Prefix = "base/";

    private const string Phone = "scarlett-phone";
    /// <summary>The menus, the money, the bag and the places, that others use.</summary>
    private const string Core = "scarlett", City = "scarlett-city", Gestures = "scarlett-gestures", Heists = "scarlett-heists", Postals = "scarlett-postals";
    /// <summary>They do nothing until the owner puts a place for them.</summary>
    private static readonly string[] Zones = ["scarlett-safezones", "scarlett-territories", "scarlett-events"];
    /// <summary>It is not turned on or off by itself: it is there when the mode of the server is roleplay.</summary>
    public const string Roleplay = "scarlett-roleplay", RoleplayMode = "roleplay";

    /// <summary>What one name of /base and one line of the window turn on and off together.</summary>
    public sealed record Module(string Id, string[] Parts);
    public static IReadOnlyList<Module> Modules { get; } =
    [
        new("chat", ["chat"]), new("sounds", ["sounds"]), new("photos", ["photos"]), new("heldphones", ["heldphones"]), new("character", ["character"]), new("admin", ["admin"]), new("menus", [Core]), new("target", ["target"]), new("phone", [Phone, "scarlett-bank", "scarlett-contacts"]),
        new("city", [City, "scarlett-garage"]), new("activities", ["scarlett-races", "scarlett-groups"]), new("zones", Zones), new("gestures", [Gestures]), new("heists", [Heists]), new("postals", [Postals]), new("builder", ["scarlett-builder"]), new("roleplay", [Roleplay]),
    ];

    /// <summary>The ones that have no place without another one.</summary>
    private static readonly Dictionary<string, string> Needs = new(StringComparer.OrdinalIgnoreCase)
        { ["scarlett-bank"] = Phone, ["scarlett-contacts"] = Phone, [City] = Core, [Gestures] = Core, [Heists] = Core, [Postals] = Core, [Roleplay] = Core, [Zones[0]] = Core, [Zones[1]] = Core, [Zones[2]] = Core };

    /// <summary>The ones of the bazaar that every server has. The loading screen gives way to the one of the owner: see ScriptWorld.ChooseLoadScreen.</summary>
    private static readonly string[] FromBazaar = [.. Modules.SelectMany(m => m.Parts).Where(p => p.StartsWith("scarlett-", StringComparison.Ordinal)), "scarlett-loadscreen"];

    /// <summary>The ones for databases that people know are written for Node.js, that does not exist here: ours answers in their place.</summary>
    private static readonly string[] Databases = ["oxmysql", "mysql-async", "ghmattimysql"];

    public static IReadOnlyList<string> Names { get; } = [.. Files().Select(f => f.Path.Split('/')[0]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static IEnumerable<(string Resource, string Path)> Files() =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Select(n => (Name: n, Path: n.Replace('\\', '/')))
            .Where(n => n.Path.StartsWith(Prefix, StringComparison.Ordinal) || FromBazaar.Any(id => n.Path.StartsWith($"{Bazaar.OfficialResources.Prefix}{id}/", StringComparison.Ordinal)))
            .Select(n => (n.Name, n.Path[(n.Path.IndexOf('/') + 1)..]));

    /// <summary>Writes them in a folder where they are read as any other. What somebody changed there is lost: the note says where to do it.</summary>
    public static void WriteTo(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string old in Directory.EnumerateDirectories(folder))
            if (!Names.Contains(Path.GetFileName(old))) Directory.Delete(old, recursive: true);
        foreach ((string resource, string path) in Files())
        {
            using Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!;
            byte[] content = new byte[from.Length];
            from.ReadExactly(content);
            Write(Path.Combine(folder, path), content);
        }
        Write(Path.Combine(folder, "README.txt"), System.Text.Encoding.UTF8.GetBytes(
            "The server writes these resources again each time that it starts.\r\nTo change one: /base <name> copy. It leaves a copy in 'resources', that takes its place.\r\nTo turn one off: /base <name> off\r\n"));
    }

    private static void Write(string path, byte[] content)
    {
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(content)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    /// <summary>True for a database resource of FiveM that only has JavaScript for Node.js.</summary>
    public static bool Replaces(Scripting.ParsedResourceManifest theirs) =>
        Databases.Contains(theirs.Id, StringComparer.OrdinalIgnoreCase) && theirs.ServerScripts.Count > 0 && theirs.ServerScripts.All(s => s.EndsWith(".js", StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------- which ones are on: "" for all, "off" for none, or "-chat,-pvp"

    public static bool IsOff(string setting) => setting.Trim().Equals("off", StringComparison.OrdinalIgnoreCase);
    public static bool IsOn(string setting, string name) => !IsOff(setting) && !Off(setting).Contains(name) && (!Needs.TryGetValue(name, out string? other) || !Off(setting).Contains(other));
    public static bool IsOn(ServerConfig config, string name) => IsOn(config.BaseResources, name) && (!IsRoleplay(name) || RoleplayMode.Equals(config.GameMode, StringComparison.OrdinalIgnoreCase));
    public static bool IsRoleplay(string name) => Roleplay.Equals(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The resources of a name of /base: a module, or one of them. None if it is not known.</summary>
    public static IReadOnlyList<string> PartsOf(string name) =>
        Modules.FirstOrDefault(m => m.Id.Equals(name, StringComparison.OrdinalIgnoreCase))?.Parts ?? [.. Names.Where(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))];

    public static string With(string setting, string name, bool on)
    {
        HashSet<string> off = IsOff(setting) ? new(Names, StringComparer.OrdinalIgnoreCase) : Off(setting);
        if (on) { off.Remove(name); if (Needs.TryGetValue(name, out string? other)) off.Remove(other); } else off.Add(name);
        off.Remove(Roleplay);
        return string.Join(',', off.Order(StringComparer.Ordinal).Select(n => "-" + n));
    }

    /// <summary>Without the one of roleplay, whatever is written there: the mode says it.</summary>
    private static HashSet<string> Off(string setting) =>
        new(setting.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(p => p[0] == '-').Select(p => p[1..]).Where(p => !IsRoleplay(p)), StringComparer.OrdinalIgnoreCase);
}
