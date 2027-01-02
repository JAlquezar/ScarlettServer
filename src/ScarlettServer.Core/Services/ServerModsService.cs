using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

public sealed class ServerModEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string FileName { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public bool Required { get; set; } = true;
}

/// <summary>
/// Manages local server mod packages inside <c>server-mods/</c> with SHA-256 verification
/// and path-traversal safe file resolution.
/// </summary>
public static class ServerModsService
{
    private static readonly string[] SupportedExts = [".zip", ".asi", ".dll", ".luau"];

    public static bool IsMod(string fileName) => SupportedExts.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    public static List<ServerModEntry> ScanLocalModsFolder(string modsDir, List<ServerModEntry> existing)
    {
        Directory.CreateDirectory(modsDir);

        // Keep URL-hosted entries and refresh/discover local file entries.
        var result = existing.Where(m => string.IsNullOrWhiteSpace(m.FileName)).ToList();

        foreach (string file in Directory.GetFiles(modsDir).OrderBy(f => f))
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (!SupportedExts.Contains(ext))
                continue;

            string fileName = Path.GetFileName(file);
            ServerModEntry? prior = existing.FirstOrDefault(m =>
                string.Equals(m.FileName, fileName, StringComparison.OrdinalIgnoreCase));

            var info = new FileInfo(file);
            string sha = ComputeSha256(file);
            string baseName = Path.GetFileNameWithoutExtension(fileName);
            string slug = Regex.Replace(baseName.ToLowerInvariant(), @"[^a-z0-9\-]+", "-").Trim('-');
            if (string.IsNullOrEmpty(slug)) slug = "server-mod";

            result.Add(new ServerModEntry
            {
                Id = prior is not null && !string.IsNullOrWhiteSpace(prior.Id) ? prior.Id : slug,
                Name = prior is not null && !string.IsNullOrWhiteSpace(prior.Name) ? prior.Name : baseName,
                Version = prior is not null && !string.IsNullOrWhiteSpace(prior.Version) ? prior.Version : "1.0.0",
                FileName = fileName,
                DownloadUrl = prior?.DownloadUrl ?? string.Empty,
                Sha256 = sha,
                SizeBytes = info.Length,
                Required = prior?.Required ?? true,
            });
        }

        return result;
    }

    public static string? ResolveSafeModFile(string modsDir, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        string cleanName = Path.GetFileName(fileName);
        if (!string.Equals(cleanName, fileName, StringComparison.Ordinal) || cleanName.Contains(".."))
            return null;

        string fullDir = Path.GetFullPath(modsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string fullFile = Path.GetFullPath(Path.Combine(fullDir, cleanName));

        if (!fullFile.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
            return null;

        return File.Exists(fullFile) ? fullFile : null;
    }

    private static string ComputeSha256(string filePath)
    {
        using FileStream fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
