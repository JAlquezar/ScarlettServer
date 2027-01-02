using System.IO;
using System.Text;

namespace ScarlettServer.Services;

public sealed record LogEntry(DateTime Timestamp, string Level, string Category, string Message)
{
    public string Formatted => $"[{Timestamp:HH:mm:ss}] [{Level}] {Message}";
}

/// <summary>
/// Writes daily rotated server logs (<c>logs/server-yyyy-MM-dd.log</c>) and a persistent
/// administrative audit trail (<c>logs/audit.log</c>), keeping a filtered in-memory ring buffer.
/// What is older than a month is deleted, and a resource that writes without rest cannot fill the disk.
/// </summary>
public sealed class ServerLogService
{
    private const int MaxBufferedEntries = 1000, DaysKept = 30;
    private const string FilePattern = "server-*.log", AuditFile = "audit.log", OldAuditFile = "audit-old.log";
    private readonly object _gate = new();
    private readonly List<LogEntry> _buffer = new();
    private readonly long _mostBytesOfAFile, _mostBytes;
    private long _forgotten;  // the ones that are not in the buffer any more: with it each line has a number
    private string _file = "";
    private long _fileBytes;

    public ServerLogService(string baseDir, long mostBytesOfAFile = 32L << 20, long mostBytes = 256L << 20)
    {
        (_mostBytesOfAFile, _mostBytes) = (mostBytesOfAFile, mostBytes);
        LogsDirectory = Path.Combine(baseDir, "logs");
        Directory.CreateDirectory(LogsDirectory);
    }

    public string LogsDirectory { get; }

    public LogEntry WriteLog(string level, string category, string message)
    {
        string normLevel = (level ?? "INFO").Trim().ToUpperInvariant();
        var entry = new LogEntry(DateTime.Now, normLevel, category, message);

        lock (_gate)
        {
            _buffer.Add(entry);
            if (_buffer.Count > MaxBufferedEntries)
            {
                _buffer.RemoveAt(0);
                _forgotten++;
            }

            try
            {
                Directory.CreateDirectory(LogsDirectory);
                MakeRoom(Path.Combine(LogsDirectory, $"server-{entry.Timestamp:yyyy-MM-dd}.log"));
                string line = $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff}] [{normLevel}] [{category}] {message}{Environment.NewLine}";
                File.AppendAllText(_file, line, Encoding.UTF8);
                _fileBytes += Encoding.UTF8.GetByteCount(line);
            }
            catch
            {
                // Never crash server if disk log write is temporarily locked.
            }
        }

        return entry;
    }

    /// <summary>Another day, or a file that is full: what was written is set aside, and the oldest goes away.</summary>
    private void MakeRoom(string file)
    {
        bool another = file != _file;
        if (another) (_file, _fileBytes) = (file, File.Exists(file) ? new FileInfo(file).Length : 0);
        if (_fileBytes >= _mostBytesOfAFile)
        {
            _fileBytes = 0;  // if somebody is reading it and it cannot be moved, it goes on in the same one and tries again after as many bytes
            another = true;
            string day = Path.GetFileNameWithoutExtension(file);
            int last = Directory.EnumerateFiles(LogsDirectory, $"{day}_*.log").Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[(day.Length + 1)..], out int n) ? n : 0).DefaultIfEmpty().Max();
            TryTo(() => File.Move(file, Path.Combine(LogsDirectory, $"{day}_{last + 1:00000}.log")));
        }
        if (!another) return;

        long kept = 0;
        foreach (FileInfo old in new DirectoryInfo(LogsDirectory).EnumerateFiles(FilePattern).Where(f => f.Name != Path.GetFileName(file))
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.Ordinal).ToList())
            if ((kept += old.Length) > _mostBytes || old.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-DaysKept)) TryTo(old.Delete);
    }

    private static void TryTo(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* somebody is reading it: the next time */ }
    }

    public void WriteAudit(string actor, string action, string target, string details = "")
    {
        string cleanDetails = string.IsNullOrWhiteSpace(details) ? "" : $" | {details.Trim()}";
        string line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC] actor={actor} action={action} target={target}{cleanDetails}";

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(LogsDirectory);
                string file = Path.Combine(LogsDirectory, AuditFile);
                if (File.Exists(file) && new FileInfo(file).Length >= _mostBytesOfAFile) TryTo(() => File.Move(file, Path.Combine(LogsDirectory, OldAuditFile), overwrite: true));
                File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Ignore disk lock errors.
            }
        }

        WriteLog("ADMIN", "audit", $"{actor} -> {action} ({target}){cleanDetails}");
    }

    public string GetFilteredText(string levelFilter)
    {
        string filter = (levelFilter ?? "ALL").Trim().ToUpperInvariant();
        lock (_gate)
        {
            IEnumerable<LogEntry> query = filter == "ALL"
                ? _buffer
                : _buffer.Where(e => e.Level.Equals(filter, StringComparison.OrdinalIgnoreCase));
            return string.Join(Environment.NewLine, query.Select(e => e.Formatted));
        }
    }

    public IReadOnlyList<LogEntry> GetRecentEntries(int maxCount = 10)
    {
        int count = Math.Max(1, maxCount);
        lock (_gate)
        {
            int start = Math.Max(0, _buffer.Count - count);
            return _buffer.GetRange(start, _buffer.Count - start).ToList();
        }
    }

    /// <summary>The ones after that number, and the number of the last one. One from before the server opened again is as none.</summary>
    public (IReadOnlyList<LogEntry> Lines, long Last) Since(long after, int most)
    {
        lock (_gate)
        {
            long last = _forgotten + _buffer.Count;
            if (after > last) after = 0;
            int from = (int)Math.Clamp(Math.Max(after - _forgotten, _buffer.Count - most), 0, _buffer.Count);
            return (_buffer.GetRange(from, _buffer.Count - from), last);
        }
    }

    public void ClearBuffer()
    {
        lock (_gate)
        {
            _forgotten += _buffer.Count;
            _buffer.Clear();
        }
    }

    public string ReadRecentAudit(int maxLines = 120)
    {
        string path = Path.Combine(LogsDirectory, AuditFile);
        lock (_gate)
        {
            if (!File.Exists(path))
                return string.Empty;

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                int start = Math.Max(0, lines.Length - maxLines);
                return string.Join(Environment.NewLine, lines[start..]);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
