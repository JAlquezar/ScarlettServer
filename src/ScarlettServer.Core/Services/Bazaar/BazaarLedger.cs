using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScarlettServer.Services.Bazaar;

/// <summary>What came from the bazaar, and how each of its files was then: it tells what the owner changed afterwards.</summary>
public sealed class InstalledResource
{
    public string Version { get; set; } = "";
    public string[] Needs { get; set; } = [];
    /// <summary>Path with '/', and SHA-256 of the one that the package brought.</summary>
    public Dictionary<string, string> Files { get; set; } = [];
}

/// <summary>resources/.bazaar/installed.json. A folder that begins with a dot is never taken for a resource.</summary>
public sealed class BazaarLedger(string file)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public Dictionary<string, InstalledResource> Read()
    {
        if (!File.Exists(file)) return new(StringComparer.OrdinalIgnoreCase);
        try { return new(JsonSerializer.Deserialize<Dictionary<string, InstalledResource>>(File.ReadAllText(file), Options) ?? [], StringComparer.OrdinalIgnoreCase); }
        catch (JsonException)
        {
            File.Move(file, file + ".broken", overwrite: true);  // the resources go on: only their updates are lost
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Write(Dictionary<string, InstalledResource> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(all, Options));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    public static Dictionary<string, string> FilesOf(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), Digest, StringComparer.OrdinalIgnoreCase);

    private static string Digest(string path)
    {
        using FileStream s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }
}
