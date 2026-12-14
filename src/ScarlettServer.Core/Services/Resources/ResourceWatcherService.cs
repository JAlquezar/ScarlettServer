using System.IO;

namespace ScarlettServer.Services.Resources;

/// <summary>
/// Debounced FileSystemWatcher over resources/ firing targeted per-resource hot-reload events.
/// </summary>
public sealed class ResourceWatcherService : IDisposable
{
    private readonly string _resourcesDir;
    private readonly Action<string> _onResourceChanged;
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _pending = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;

    public ResourceWatcherService(string resourcesDir, Action<string> onResourceChanged)
    {
        _resourcesDir = Path.GetFullPath(resourcesDir);
        _onResourceChanged = onResourceChanged;
    }

    public bool IsWatching => _watcher is { EnableRaisingEvents: true };

    public void Start()
    {
        Stop();
        Directory.CreateDirectory(_resourcesDir);
        _watcher = new FileSystemWatcher(_resourcesDir)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
        };
        _watcher.Changed += OnFsEvent;
        _watcher.Created += OnFsEvent;
        _watcher.Deleted += OnFsEvent;
        _watcher.Renamed += (_, e) => OnPathChanged(e.FullPath);
        _watcher.EnableRaisingEvents = true;
    }

    public void Stop()
    {
        _debounceTimer?.Dispose();
        _debounceTimer = null;
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
        lock (_gate) _pending.Clear();
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e) => OnPathChanged(e.FullPath);

    private void OnPathChanged(string fullPath)
    {
        string ext = Path.GetExtension(fullPath);
        if (ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase)) return;

        string rel = Path.GetRelativePath(_resourcesDir, fullPath);
        int sep = rel.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        string resourceFolder = sep > 0 ? rel[..sep] : rel;
        if (string.IsNullOrWhiteSpace(resourceFolder) || resourceFolder.StartsWith('.'))
            return;

        lock (_gate)
        {
            _pending[resourceFolder] = DateTimeOffset.UtcNow;
            _debounceTimer ??= new Timer(_ => FlushPending(), null, 350, Timeout.Infinite);
            _debounceTimer.Change(350, Timeout.Infinite);
        }
    }

    private void FlushPending()
    {
        List<string> due;
        lock (_gate)
        {
            due = _pending.Keys.ToList();
            _pending.Clear();
        }
        foreach (string folder in due)
        {
            try { _onResourceChanged(folder); }
            catch { /* keep watcher alive */ }
        }
    }

    public void Dispose() => Stop();
}
