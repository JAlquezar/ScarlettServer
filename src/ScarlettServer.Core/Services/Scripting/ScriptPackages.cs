using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Downloads;

namespace ScarlettServer.Services.Scripting;

/// <param name="Text">The list of what the client has to run and may read. Its SHA-256 is the digest of the resource.</param>
public sealed record ScriptPackage(string Id, byte[] Text, byte[] Digest, bool HasScripts);

/// <summary>
/// What each resource sends to the clients. Everything is asked for by its SHA-256, so a client never names a path,
/// and only what the manifest declares for the client can be asked for.
/// </summary>
public sealed class ScriptPackages
{
    public const int MaxFiles = 1024;
    public const long MaxBytes = 64L << 20, MaxScriptBytes = 16L << 20;

    /// <summary>Of the manifest, and already in the list of files.</summary>
    private static readonly HashSet<string> Listed = new(StringComparer.OrdinalIgnoreCase) { "file", MapFile.Setting, SoundFile.Setting, PictureFile.Setting, ModelFile.Setting };

    private sealed record Blob(byte[]? Bytes, string? Path);
    private readonly ConcurrentDictionary<string, Dictionary<string, Blob>> _blobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, List<(string File, double Seconds)>> _sounds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The sounds that a running resource sends, as they were when it started, and how long each one is.</summary>
    public IReadOnlyList<(string File, double Seconds)> SoundsOf(string resourceId) => _sounds.TryGetValue(resourceId, out List<(string File, double Seconds)>? all) ? all : [];

    public static string Sha(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>Null when the resource has nothing for the client.</summary>
    public ScriptPackage? Build(ParsedResourceManifest m, string directory, Action<string> warn, Func<string, (ParsedResourceManifest Manifest, string Directory)?>? others = null, ScriptDialect dialect = ScriptDialect.FiveM, bool javaScript = true)
    {
        Forget(m.Id);
        if (!m.ClientDistribute) return null;
        List<string> scripts = m.SharedScripts.Concat(m.ClientScripts).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string other in scripts.Where(p => !IsScript(p)).ToList()) { warn($"{other}: only Lua and JavaScript run on the client"); scripts.Remove(other); }
        if (!javaScript) scripts.RemoveAll(IsJs);
        // The pages go although the manifest forgot them in its files.
        List<string> files = m.Files.Where(f => !scripts.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
        foreach (string? page in new[] { ManifestParser.PageFile(m), ManifestParser.LoadScreenFile(m) })
            if (page is not null && !files.Contains(page, StringComparer.OrdinalIgnoreCase)) files.Add(page);
        ModelsToSend models = ModelsToSend.Of(m, directory, warn);
        files.AddRange(m.Maps.Concat(m.Sounds).Concat(m.Pictures).Concat(models.Pictures).Except(files, StringComparer.OrdinalIgnoreCase).ToList());
        files.RemoveAll(f => m.Models.Contains(f, StringComparer.OrdinalIgnoreCase));
        files.AddRange(models.Good);
        if (scripts.Count == 0 && files.Count == 0) return null;

        var blobs = new Dictionary<string, Blob>(StringComparer.Ordinal);
        var sounds = new List<(string File, double Seconds)>();
        var text = new StringBuilder("scarlett-package 1\n");
        Line("id", m.Id);
        Line("version", m.Version);
        long total = 0;
        int count = 0;
        bool any = false;
        foreach ((string path, bool script) in scripts.Select(p => (p, true)).Concat(files.Select(p => (p, false))))
        {
            if (Locate(path) is not { } full) continue;
            byte[] data = File.ReadAllBytes(full);
            total += data.Length;
            if (++count > MaxFiles || total > MaxBytes || (script && data.Length > MaxScriptBytes))
            {
                warn($"{path}: over the limit of {MaxFiles} files and {MaxBytes >> 20} MB for each resource, or {MaxScriptBytes >> 20} MB for each script");
                return null;
            }
            string sha = Sha(data);
            bool map = !script && m.Maps.Contains(path, StringComparer.OrdinalIgnoreCase);
            if (map && !IsMap(path, data)) continue;
            SoundFile.Found? sound = !script && m.Sounds.Contains(path, StringComparer.OrdinalIgnoreCase) ? SoundFile.Check(data) : null;
            string why = script ? "" : sound is not null ? sound.Why : m.Pictures.Contains(path, StringComparer.OrdinalIgnoreCase) ? PictureFile.Why(data) : "";
            if (why.Length == 0 && !script && models.Pictures.Contains(path, StringComparer.OrdinalIgnoreCase)) why = ModelFile.WhyPicture(data);
            if (why.Length > 0) { warn($"{path}: {why}. It is not sent"); continue; }
            // Scripts and maps are kept as they were when the resource started: editing the file must not leave the players that join halfway.
            blobs[sha] = script || map ? new Blob(data, null) : new Blob(null, full);
            Line(script ? "script" : "file", $"{sha} {data.Length} {path.Replace('\\', '/')}");
            if (map) Line("meta", $"{MapFile.Setting} {path.Replace('\\', '/')}");
            if (!script && models.Good.Contains(path, StringComparer.OrdinalIgnoreCase)) Line("meta", $"{ModelFile.Setting} {path.Replace('\\', '/')}");
            any |= script;
            if (sound is not null) sounds.Add((path.Replace('\\', '/'), sound.Seconds));
        }
        foreach (string name in m.Exports) Line("export", name);
        Line("meta", $"{ResourceDialect.Setting} {ResourceDialect.NameOf(dialect)}");  // the first one is the one that counts
        // The names of the server scripts stay here, and the files are already in the list.
        foreach ((string key, string value) in m.Metadata)
            if (!key.StartsWith("server_", StringComparison.OrdinalIgnoreCase) && !Listed.Contains(key)) Line("meta", $"{key} {value}");

        byte[] bytes = Encoding.UTF8.GetBytes(text.ToString());
        blobs[Sha(bytes)] = new Blob(bytes, null);
        _blobs[m.Id] = blobs;
        if (sounds.Count > 0) _sounds[m.Id] = sounds;
        return new ScriptPackage(m.Id, bytes, SHA256.HashData(bytes), any);

        // What is wrong in a map is told here, where its owner reads it. The lines that are right go on.
        bool IsMap(string path, byte[] data)
        {
            MapFile.Found found = MapFile.Check(data);
            foreach (MapFile.Wrong w in found.Wrong) warn($"{path}: {w}");
            if (!found.IsMap) warn($"{path}: it is not sent");
            return found.IsMap;
        }

        // Another resource only lends what it already gives to the clients.
        string? Locate(string path)
        {
            (string Resource, string File)? foreign = ManifestParser.SplitForeign(path);
            (ParsedResourceManifest Manifest, string Directory)? owner = foreign is { } f ? others?.Invoke(f.Resource) : (m, directory);
            string file = foreign?.File ?? path;
            if (owner is null) { warn($"{path}: there is no resource '{foreign!.Value.Resource}'"); return null; }
            bool ofModel = foreign is null && models.Pictures.Contains(file, StringComparer.OrdinalIgnoreCase);  // no list names it: its model does
            if (!ofModel && !ManifestParser.IsForClient(owner.Value.Manifest, file))
            {
                warn(foreign is null ? $"{path}: it is a server file and is not sent" : $"{path}: '{foreign.Value.Resource}' does not have it in its files, and it is not sent");
                return null;
            }
            string? full = ManifestParser.SafePath(owner.Value.Directory, file);
            if (full is null) warn($"{path}: not found");
            return full;
        }

        // One line for each thing: nothing written in a manifest may add another one.
        void Line(string kind, string value) => text.Append(kind).Append(' ').Append(new string(value.Where(c => !char.IsControl(c)).ToArray())).Append('\n');
    }

    /// <summary>
    /// A resource is about to change this file, and some rewrite their lists as they start. Who joins later still gets what there was when the
    /// resource started, as the list of the package says.
    /// </summary>
    public void Keep(string path)
    {
        foreach ((string id, Dictionary<string, Blob> blobs) in _blobs)
        {
            string[] of = [.. blobs.Where(b => path.Equals(b.Value.Path, StringComparison.OrdinalIgnoreCase)).Select(b => b.Key)];
            if (of.Length == 0 || !File.Exists(path)) continue;
            byte[] now = File.ReadAllBytes(path);
            if (Sha(now) is var sha && of.Contains(sha)) _blobs[id] = new Dictionary<string, Blob>(blobs, StringComparer.Ordinal) { [sha] = new Blob(now, null) };
        }
    }

    public void Forget(string resourceId)
    {
        _blobs.TryRemove(resourceId, out _);
        _sounds.TryRemove(resourceId, out _);
    }

    public void Clear()
    {
        _blobs.Clear();
        _sounds.Clear();
    }

    /// <summary>The content with that digest, if some running resource offers it and the file is still the same.</summary>
    public Stream? Open(string sha, FileDigests digests)
    {
        foreach (Dictionary<string, Blob> blobs in _blobs.Values)
        {
            if (!blobs.TryGetValue(sha, out Blob? blob)) continue;
            if (blob.Bytes is not null) return new MemoryStream(blob.Bytes, writable: false);
            try
            {
                FileStream file = FileDigests.Open(blob.Path!);
                if (digests.Of(file) == sha) return file;
                file.Dispose();
            }
            catch (IOException) { /* being written: somebody else may have it, or the client asks again */ }
        }
        return null;
    }

    public static bool IsLua(string path) => path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase);
    /// <summary>The same endings as in resource_vm.cpp.</summary>
    public static bool IsJs(string path) => new[] { ".js", ".mjs", ".cjs" }.Any(end => path.EndsWith(end, StringComparison.OrdinalIgnoreCase));
    public static bool IsScript(string path) => IsLua(path) || IsJs(path);
}
