
namespace ScarlettServer.Services.Mcp;

/// <summary>What the server said, with a number for each line. Old lines go away, and the keys of the server are not shown.</summary>
public sealed class ServerLines
{
    public const int Most = 5000, Longest = 2000;
    private readonly Queue<(long Number, string Text)> _lines = new();
    private long _last, _lastMs;

    /// <summary>What must not be read, and it changes when the settings do.</summary>
    public Func<IEnumerable<string>> Secrets { get; set; } = () => [];

    public long Last { get { lock (_lines) return _last; } }

    public void Add(string text)
    {
        foreach (string secret in Secrets().Where(s => s.Length >= 4)) text = text.Replace(secret, "[hidden]", StringComparison.Ordinal);
        lock (_lines)
        {
            foreach (string line in text.Split('\n'))
            {
                string clean = line.TrimEnd('\r');
                _lines.Enqueue((++_last, clean.Length > Longest ? clean[..Longest] + "..." : clean));
                if (_lines.Count > Most) _lines.Dequeue();
            }
            _lastMs = Environment.TickCount64;
        }
    }

    public IReadOnlyList<(long Number, string Text)> After(long number, Func<string, bool>? which = null)
    {
        lock (_lines) return [.. _lines.Where(l => l.Number > number && (which is null || which(l.Text)))];
    }

    /// <summary>What an order prints may come a little later: until it has been quiet for a moment.</summary>
    public async Task QuietAsync(long since, TimeSpan quiet, TimeSpan most, CancellationToken ct)
    {
        long end = Environment.TickCount64 + (long)most.TotalMilliseconds, began = Environment.TickCount64;
        while (Environment.TickCount64 < end)
        {
            await Task.Delay(50, ct).ConfigureAwait(false);
            long said;
            lock (_lines) said = _last > since ? _lastMs : began;
            if (Environment.TickCount64 - said >= quiet.TotalMilliseconds) return;
        }
    }

    public static bool IsTrouble(string line) => line.Contains("WARN", StringComparison.Ordinal) || line.Contains("ERROR", StringComparison.Ordinal);
}

/// <summary>So that nothing but the protocol goes to the output: what the program writes goes with the lines of the server.</summary>
public sealed class LinesWriter(ServerLines lines) : StringWriter
{
    public override void WriteLine(string? value) => lines.Add(value ?? "");
    public override void Write(char value) { }
    public override void Write(string? value) { if (!string.IsNullOrWhiteSpace(value)) lines.Add(value.TrimEnd()); }
}
