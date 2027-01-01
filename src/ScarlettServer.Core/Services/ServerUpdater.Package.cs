using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;

namespace ScarlettServer.Services;

public static partial class ServerUpdater
{
    /// <summary>What the signature says of the package, or null while this version has no key to ask for one.</summary>
    private static async Task<SignedFile?> RequireSignatureAsync(HostReleaseInfo release, HttpClient http, IReadOnlyList<byte[]> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return null;
        string? signed = null;
        string url = $"{RepoUrl}/releases/download/{Uri.EscapeDataString(release.Tag)}/{ReleaseSignature.FileName}";
        using (HttpResponseMessage res = await http.GetAsync(url, ct))
        {
            if (res.StatusCode != HttpStatusCode.NotFound)
                signed = await res.EnsureSuccessStatusCode().Content.ReadAsStringAsync(ct);
        }

        return ReleaseSignature.Check(signed, keys, RepoName, release.Tag, CurrentTag, release.AssetName, out SignedFile? file) switch
        {
            SignatureVerdict.Good => file,
            SignatureVerdict.Missing => throw new InvalidDataException(I18n.T("str.srv.update_why_unsigned")),
            _ => throw new InvalidDataException(I18n.T("str.srv.update_why_bad_signature")),
        };
    }

    private static async Task DownloadFileAsync(
        HttpClient http,
        string url,
        string destinationPath,
        long knownTotalBytes,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        using HttpResponseMessage res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();

        long total = res.Content.Headers.ContentLength ?? knownTotalBytes;
        await using Stream src = await res.Content.ReadAsStreamAsync(ct);
        await using FileStream dst = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        byte[] buffer = new byte[81920];
        long downloaded = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            downloaded += read;
            if (total > 0)
                progress?.Report(Math.Clamp((double)downloaded / total, 0.0, 1.0));
        }

        if (total <= 0)
            progress?.Report(1.0);
    }

    private static void ExtractSafely(string zipPath, string stageDir)
    {
        string root = Path.GetFullPath(stageDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string target = Path.GetFullPath(Path.Combine(stageDir, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && !target.Equals(root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Entrada zip fuera de destino: {entry.FullName}");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    private static string FindPayloadRoot(string stageDir)
    {
        if (File.Exists(Path.Combine(stageDir, ExeFileName)))
            return stageDir;

        var candidates = Directory.EnumerateFiles(stageDir, ExeFileName, SearchOption.AllDirectories)
            .Select(Path.GetDirectoryName)
            .Where(d => d is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 1 && candidates[0] is string dir)
            return dir;

        throw new InvalidDataException($"El paquete de actualización no contiene {ExeFileName}.");
    }

    private static void SwapDirectoryWithRollback(string payloadRoot, string installDir, IProgress<string>? log)
    {
        Directory.CreateDirectory(installDir);
        var renamed = new List<(string Target, string Backup)>();
        var created = new List<string>();

        try
        {
            foreach (string sourceFile in Directory.EnumerateFiles(payloadRoot, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(payloadRoot, sourceFile);
                string target = Path.Combine(installDir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);

                if (File.Exists(target))
                {
                    string backup = target + BackupSuffix;
                    if (File.Exists(backup))
                        File.Delete(backup);

                    File.Move(target, backup);
                    renamed.Add((target, backup));
                }

                created.Add(target); // before: a copy that fails halfway leaves a file to undo too
                File.Copy(sourceFile, target, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            log?.Report($"[updater] error aplicando actualización ({ex.Message}); revirtiendo...");
            Rollback(created, renamed);
            throw;
        }
    }

    private static void Rollback(IEnumerable<string> created, List<(string Target, string Backup)> renamed)
    {
        foreach (string file in created)
            TryDeleteFile(file);

        for (int i = renamed.Count - 1; i >= 0; i--)
        {
            (string target, string backup) = renamed[i];
            try
            {
                if (File.Exists(backup) && !File.Exists(target))
                    File.Move(backup, target);
            }
            catch { /* best-effort rollback */ }
        }
    }
}
