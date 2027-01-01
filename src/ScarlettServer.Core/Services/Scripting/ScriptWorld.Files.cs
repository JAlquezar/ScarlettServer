using System.IO;

namespace ScarlettServer.Services.Scripting;

/// <summary>The files that a resource reads and writes. Everybody may look in any resource, and only change what is in its own.</summary>
public sealed partial class ScriptWorld
{
    private const int MaxSavedBytes = 16 << 20, MaxListedFiles = 4096;

    private void DefineFiles()
    {
        Define("GetResourcePath", (ResourceVm _, ref MpReader a) => MpWriter.One(FolderOf(a.ReadString())?.Replace('\\', '/')));
        Define("SaveResourceFile", (ResourceVm vm, ref MpReader a) =>
        {
            string id = a.ReadString(), file = a.ReadString();
            ReadOnlySpan<byte> data = a.ReadBytes();
            long length = a.End || a.NextIsNil ? -1 : a.ReadInt();
            if (length >= 0 && length < data.Length) data = data[..(int)length];
            if (data.Length > MaxSavedBytes) throw new ScriptCallException($"a file may have up to {MaxSavedBytes >> 20} MB");
            return MpWriter.One(MayChange(vm, id, "SaveResourceFile") && FolderOf(id) is { } directory && SaveFile(vm, directory, file, data));
        });
        // ListResourceFiles(resource [, folder]): what there is in it, folders with a "/" at the end. Nothing when there is no such folder.
        Define("ListResourceFiles", (ResourceVm _, ref MpReader a) =>
        {
            string id = a.ReadString(), folder = a.End || a.NextIsNil ? "" : a.ReadString();
            return Names(FolderOf(id) is { } root ? InsideOf(root, folder) : null, marks: true);
        });
        // ScarlettGetSounds([resource]): { file, seconds } of each one of its scarlett_sounds that can be heard, by name.
        Define("ScarlettGetSounds", (ResourceVm vm, ref MpReader a) =>
        {
            var all = Packages.SoundsOf(a.End || a.NextIsNil ? vm.Name : a.ReadString()).OrderBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToArray();
            var w = new MpWriter().Array(1).Array(all.Length);
            foreach ((string file, double seconds) in all) w.Map(2).Text("file").Text(file).Text("seconds").Number(seconds);
            return w.ToArray();
        });
        // The same by its whole path, or by "@resource/folder", for io.readdir.
        Define("ScarlettListFolder", (ResourceVm _, ref MpReader a) => Names(FolderAt(a.ReadString()), marks: false));
        Define("DeleteResourceFile", (ResourceVm vm, ref MpReader a) =>
        {
            string id = a.ReadString(), file = a.ReadString();
            return MpWriter.One(MayChange(vm, id, "DeleteResourceFile") && Change(vm, $"DeleteResourceFile('{file}')", id, [file], paths => File.Delete(paths[0])));
        });
        Define("RenameResourceFile", (ResourceVm vm, ref MpReader a) =>
        {
            string id = a.ReadString(), from = a.ReadString(), to = a.ReadString();
            return MpWriter.One(MayChange(vm, id, "RenameResourceFile") && Change(vm, $"RenameResourceFile('{from}')", id, [from, to], paths =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(paths[1])!);
                File.Move(paths[0], paths[1], overwrite: false);
            }));
        });
    }

    private string? FolderOf(string id) => Find(id)?.Directory ?? _s.FindResource(id)?.Directory;

    private bool MayChange(ResourceVm vm, string id, string what)
    {
        if (Find(id)?.Vm.Instance == vm.Instance || _s.Ace.IsAllowed($"resource.{vm.Name}", $"files.{id}")) return true;
        _s.Log("WARN", $"script:{vm.Name}", $"{what} in another resource needs: add_ace resource.{vm.Name} files.{id} allow");
        return false;
    }

    private static byte[] Names(string? folder, bool marks)
    {
        if (folder is null || !Directory.Exists(folder)) return MpWriter.OneRaw(MpWriter.Nil);
        List<string> names = [];
        foreach (FileSystemInfo one in new DirectoryInfo(folder).EnumerateFileSystemInfos().Take(MaxListedFiles))
            names.Add(one.Name + (marks && one is DirectoryInfo ? "/" : ""));
        names.Sort(StringComparer.OrdinalIgnoreCase);
        var w = new MpWriter().Array(1).Array(names.Count);
        foreach (string name in names) w.Text(name);
        return w.ToArray();
    }

    /// <summary>A folder inside of a resource, wherever the text says: nothing outside of them can be looked at.</summary>
    private string? FolderAt(string path)
    {
        if (ManifestParser.SplitForeign(path.TrimEnd('/') + "/.") is { } there) return FolderOf(there.Resource) is { } root ? InsideOf(root, there.File) : null;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        foreach (string id in _running.Select(r => r.Vm.Name).Concat(_s.ResourceNames()).ToArray())
            if (FolderOf(id) is { } root && Path.GetRelativePath(root, full) is var inside && InsideOf(root, inside) is { } found) return found;
        return null;
    }

    /// <summary>The whole path of something that is, or would be, in that folder. Null when the text leads out of it, also through a link.</summary>
    private static string? InsideOf(string directory, string relative)
    {
        string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        relative = relative.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        if (relative.Contains(':') || relative.Contains('\0') || Path.IsPathRooted(relative)) return null;
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (!(path + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        for (string? up = path; up is not null && up.Length >= root.Length; up = Path.GetDirectoryName(up))
            if ((File.Exists(up) || Directory.Exists(up)) && (File.GetAttributes(up) & FileAttributes.ReparsePoint) != 0) return null;
        return path;
    }

    private bool SaveFile(ResourceVm vm, string directory, string file, ReadOnlySpan<byte> data)
    {
        byte[] bytes = data.ToArray();
        return Change(vm, $"SaveResourceFile('{file}')", directory, file, path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + ".tmp", bytes);
            File.Move(path + ".tmp", path, overwrite: true);
        });
    }

    private bool Change(ResourceVm vm, string what, string id, string[] files, Action<string[]> how)
    {
        if (FolderOf(id) is not { } directory) return false;
        string?[] paths = [.. files.Select(f => f.Length == 0 ? null : InsideOf(directory, f))];
        // The manifest is the one thing that a resource does not rewrite by deleting or moving.
        if (paths.Any(p => p is null || Path.GetFileName(p).Equals("fxmanifest.lua", StringComparison.OrdinalIgnoreCase)) || !File.Exists(paths[0])) return false;
        return Try(vm, what, () => { foreach (string? p in paths) AboutToChange(p!); how(paths!); });
    }

    private bool Change(ResourceVm vm, string what, string directory, string file, Action<string> how) =>
        file.Length > 0 && InsideOf(directory, file) is { } path && Try(vm, what, () => { AboutToChange(path); how(path); });

    private void AboutToChange(string path) { _s.OwnWrite(path); Packages.Keep(path); }

    private bool Try(ResourceVm vm, string what, Action how)
    {
        try { how(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _s.Log("WARN", $"script:{vm.Name}", $"{what}: {ex.Message}");
            return false;
        }
    }
}
