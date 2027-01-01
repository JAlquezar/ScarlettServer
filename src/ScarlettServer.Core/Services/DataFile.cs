using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

/// <summary>
/// The lists that the server keeps in JSON: bans, roles, players... One that cannot be read is never written over: it is kept
/// beside it with another name, and the console says so when the server starts.
/// </summary>
public static class DataFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>The ones that are still in their place without having been read, with the reason.</summary>
    private static readonly ConcurrentDictionary<string, string> Unread = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, string> Notices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Nothing when there is no file, and also when it cannot be read.</summary>
    public static T? Read<T>(string path) where T : class
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) return null;
        try
        {
            T? found = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            if (Unread.TryRemove(path, out _)) Notices.TryRemove(path, out _);  // it was only for a moment
            return found;
        }
        catch (JsonException ex) { Damaged(path, Where(ex)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { NotOpened(path, ex.Message); }
        return null;
    }

    public static void Write<T>(string path, T value)
    {
        path = Path.GetFullPath(path);
        BeforeWriting(path);
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Keeps what could not be read. If it cannot be kept either, this fails, and nothing is written over it.</summary>
    public static void BeforeWriting(string path)
    {
        path = Path.GetFullPath(path);
        if (!Unread.TryGetValue(path, out string? why)) return;
        if (File.Exists(path)) SetAside(path, why, copy: true);
        Unread.TryRemove(path, out _);
    }

    /// <summary>What is inside makes no sense. With <paramref name="copy"/>, the file also stays where it was.</summary>
    public static void Damaged(string path, string why, bool copy = false)
    {
        path = Path.GetFullPath(path);
        try { SetAside(path, why, copy); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { NotOpened(path, why); }
    }

    /// <summary>It may be fine: another program has it, or there is no permission.</summary>
    public static void NotOpened(string path, string why)
    {
        path = Path.GetFullPath(path);
        Unread[path] = why;
        Notices[path] = $"'{Path.GetFileName(path)}' could not be read ({why}), and the server goes on without what it says.";
    }

    /// <summary>What has to be said about the files of a folder, once.</summary>
    public static IReadOnlyList<string> TakeNotices(string folder)
    {
        string inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        var all = new List<string>();
        foreach (string path in Notices.Keys.Where(p => p.StartsWith(inside, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))
            if (Notices.TryRemove(path, out string? text)) all.Add(text);
        return all;
    }

    public static string Where(JsonException ex) => ex.LineNumber is { } line ? $"line {line + 1}" : "it is not JSON";

    private static void SetAside(string path, string why, bool copy)
    {
        string aside = path + ".bad";
        for (int n = 2; File.Exists(aside); n++)
        {
            if (copy && Same(path, aside)) break;
            aside = $"{path}.bad{n}";
        }
        if (!copy) File.Move(path, aside);
        else if (!File.Exists(aside)) File.Copy(path, aside);
        string name = Path.GetFileName(path), kept = Path.GetFileName(aside);
        Notices[path] = $"'{name}' is damaged ({why}) and is kept as '{kept}'. The server goes on without what it said. To have it back: stop the server, repair '{kept}' and call it '{name}' again, or restore a copy of 'backups'.";
    }

    private static bool Same(string a, string b) =>
        new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
}
