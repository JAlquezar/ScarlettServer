using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Downloads;

/// <summary>The SHA-256 of the files that are sent. It is only counted again when the file changes: with pieces, the same one is asked for many times.</summary>
public sealed class FileDigests
{
    private readonly ConcurrentDictionary<string, (long Size, DateTime Written, string Sha)> _known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Of a file that is already open, and stays ready to be sent.</summary>
    public string Of(FileStream file)
    {
        (long size, DateTime written) = (file.Length, File.GetLastWriteTimeUtc(file.SafeFileHandle));
        // One that was just written may change again within the same tick of the clock of the disk.
        bool settled = DateTime.UtcNow - written > TimeSpan.FromSeconds(3);
        if (settled && _known.TryGetValue(file.Name, out var known) && known.Size == size && known.Written == written) return known.Sha;
        file.Position = 0;
        string sha = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        file.Position = 0;
        if (settled) _known[file.Name] = (size, written, sha);
        return sha;
    }

    public string Of(string path)
    {
        using FileStream file = Open(path);
        return Of(file);
    }

    /// <summary>A slow player does not stop the owner from saving the file. Who gets half of each one sees it in the digest, and asks again.</summary>
    public static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 17, FileOptions.Asynchronous | FileOptions.SequentialScan);
}
