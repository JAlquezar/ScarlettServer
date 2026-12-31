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
    /// <summary>What a phone always has. Without the phone they have no place.</summary>
    private static readonly string[] InThePhone = ["scarlett-bank", "scarlett-contacts"];
    /// <summary>The ones of the bazaar that every server has. The loading screen gives way to the one of the owner: see ScriptWorld.ChooseLoadScreen.</summary>
    private static readonly string[] FromBazaar = [Phone, .. InThePhone, "scarlett-loadscreen"];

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
            "The server writes these resources again each time that it starts.\r\nTo change one, copy its folder to 'resources': the copy takes its place.\r\nTo turn one off: /base <name> off\r\n"));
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
    public static bool IsOn(string setting, string name) => !IsOff(setting) && !Off(setting).Contains(name) && !(NeedsThePhone(name) && Off(setting).Contains(Phone));
    private static bool NeedsThePhone(string name) => InThePhone.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static string With(string setting, string name, bool on)
    {
        HashSet<string> off = IsOff(setting) ? new(Names, StringComparer.OrdinalIgnoreCase) : Off(setting);
        if (on) off.Remove(name); else off.Add(name);
        return string.Join(',', off.Order(StringComparer.Ordinal).Select(n => "-" + n));
    }

    private static HashSet<string> Off(string setting) =>
        new(setting.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(p => p[0] == '-').Select(p => p[1..]), StringComparer.OrdinalIgnoreCase);
}
