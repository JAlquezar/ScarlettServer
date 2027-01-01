using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

/// <summary>The routes that were recorded, one file each.</summary>
public sealed partial class BotRoutes(string folder)
{
    private const string Extension = ".route";

    /// <summary>As it is written in the file: small letters, numbers, a hyphen or a low line.</summary>
    public static string? NameOf(string? asked)
    {
        string name = (asked ?? "").Trim().ToLowerInvariant();
        return Plain().IsMatch(name) ? name : null;
    }

    public IReadOnlyList<(string Name, long Bytes)> All() => Directory.Exists(folder)
        ? new DirectoryInfo(folder).GetFiles("*" + Extension).Select(f => (Path.GetFileNameWithoutExtension(f.Name), f.Length))
            .Where(f => NameOf(f.Item1) == f.Item1).OrderBy(f => f.Item1, StringComparer.Ordinal).ToList()
        : [];

    public long Save(string name, BotRoute route)
    {
        Directory.CreateDirectory(folder);
        string path = PathOf(name), coming = path + ".new";
        using (FileStream to = File.Create(coming)) route.Save(to);
        File.Move(coming, path, overwrite: true);
        return new FileInfo(path).Length;
    }

    public bool Has(string name) => File.Exists(PathOf(name));

    public BotRoute? Load(string name)
    {
        if (!Has(name)) return null;
        using FileStream from = File.OpenRead(PathOf(name));
        return BotRoute.Load(from);
    }

    public bool Delete(string name)
    {
        if (!Has(name)) return false;
        File.Delete(PathOf(name));
        return true;
    }

    private string PathOf(string name) => Path.Combine(folder, name + Extension);

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,39}$")]
    private static partial Regex Plain();
}
