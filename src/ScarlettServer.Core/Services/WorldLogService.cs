using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Writes the log of the world, <c>logs/world-yyyyMMdd-HHmmss.jsonl</c>: what appears, changes hands and goes away, one line each.
/// There are hundreds of lines per second with a few players on a highway, so whoever writes only leaves them in a queue and they
/// go to the disk twice per second. Nothing is created, not even the timer, until there is something to write.
/// </summary>
public sealed class WorldLogService
{
    public const string FilePattern = "world-*.jsonl";
    private const int FlushMs = 500, MostWaiting = 200_000;

    private readonly string _dir;
    private readonly long _mostBytes;
    private readonly int _filesKept;
    private readonly ConcurrentQueue<string> _waiting = new();
    private readonly object _fileGate = new();
    private readonly Timer _timer;
    private FileStream? _file;
    private int _ticking, _inSecond;
    private string _second = "";

    public WorldLogService(string logsDirectory, long mostBytes = 48L * 1024 * 1024, int filesKept = 8)
    {
        (_dir, _mostBytes, _filesKept) = (logsDirectory, mostBytes, filesKept);
        _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public bool Enabled { get; set; } = true;
    /// <summary>Why the last write failed. Null while everything goes well.</summary>
    public string? Problem { get; private set; }
    public string? CurrentFile { get; private set; }

    public void Write(string line)
    {
        if (!Enabled || _waiting.Count >= MostWaiting) return;
        _waiting.Enqueue(line);
        if (Interlocked.Exchange(ref _ticking, 1) == 0) _timer.Change(FlushMs, FlushMs);
    }

    public void Flush()
    {
        lock (_fileGate)
        {
            if (_waiting.IsEmpty) return;
            var text = new StringBuilder();
            while (_waiting.TryDequeue(out string? line)) text.Append(line).Append('\n');
            try
            {
                _file ??= Open();
                _file.Write(Encoding.UTF8.GetBytes(text.ToString()));
                _file.Flush();
                Problem = null;
                if (_file.Length >= _mostBytes) CloseFile();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A full disk or a locked folder must not stop the server. It tries again with the next lines.
                Problem = ex.Message;
                CloseFile();
            }
        }
    }

    /// <summary>The server stops. If it starts again, it goes on in the same file.</summary>
    public void Close()
    {
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        Interlocked.Exchange(ref _ticking, 0);
        Flush();
        lock (_fileGate) CloseFile();
    }

    public string Format() => (Enabled ? "ON" : "OFF") + (CurrentFile is null ? "" : $" {CurrentFile}") + (Problem is null ? "" : $" problem: {Problem}");

    private FileStream Open()
    {
        Directory.CreateDirectory(_dir);
        if (CurrentFile is not null && File.Exists(CurrentFile) && new FileInfo(CurrentFile).Length < _mostBytes)
            return new FileStream(CurrentFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        string second = $"{DateTime.Now:yyyyMMdd-HHmmss}", path;
        (_second, _inSecond) = (second, second == _second ? _inSecond + 1 : 0);
        // '_' goes after '.', so the order of the names is always the order of the files.
        while (File.Exists(path = Path.Combine(_dir, $"world-{second}{(_inSecond == 0 ? "" : $"_{_inSecond:000}")}.jsonl"))) _inSecond++;
        CurrentFile = path;
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        foreach (string old in Directory.EnumerateFiles(_dir, FilePattern).OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(_filesKept).ToList())
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Problem = ex.Message; }  // somebody is reading it: the next time
        return file;
    }

    private void CloseFile()
    {
        _file?.Dispose();
        _file = null;
    }
}
