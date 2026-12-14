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
/// </summary>
public sealed class ServerLogService
{
    private const int MaxBufferedEntries = 1000;
    private readonly object _gate = new();
    private readonly List<LogEntry> _buffer = new();

    public ServerLogService(string baseDir)
    {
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
                _buffer.RemoveAt(0);

            try
            {
                Directory.CreateDirectory(LogsDirectory);
                string file = Path.Combine(LogsDirectory, $"server-{entry.Timestamp:yyyy-MM-dd}.log");
                File.AppendAllText(file, $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff}] [{normLevel}] [{category}] {message}{Environment.NewLine}", Encoding.UTF8);
            }
            catch
            {
                // Never crash server if disk log write is temporarily locked.
            }
        }

        return entry;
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
                File.AppendAllText(Path.Combine(LogsDirectory, "audit.log"), line + Environment.NewLine, Encoding.UTF8);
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

    public void ClearBuffer()
    {
        lock (_gate) _buffer.Clear();
    }

    public string ReadRecentAudit(int maxLines = 120)
    {
        string path = Path.Combine(LogsDirectory, "audit.log");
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
