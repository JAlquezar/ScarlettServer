namespace ScarlettServer.Services.Restart;

/// <summary>When the server restarts, and when the players hear about it. It is told the time, so that a test does not wait for it.</summary>
public sealed class RestartPlan
{
    /// <summary>Seconds before it.</summary>
    private static readonly int[] Notices = [600, 300, 60, 30, 10];

    private readonly object _gate = new();
    private DateTimeOffset? _at;
    private int _every;
    private int _told = int.MaxValue;

    public DateTimeOffset? At { get { lock (_gate) return _at; } }

    /// <summary>Each so many minutes, from the start or from when it changes: a shorter time than the one that the server has been open is not "now".</summary>
    public void Every(int minutes, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (minutes == _every) return;
            _every = minutes;
            Set(minutes > 0 ? now.AddMinutes(minutes) : null);
        }
    }

    /// <summary>One that somebody asks for. It takes the place of the one that was planned.</summary>
    public void In(TimeSpan wait, DateTimeOffset now)
    {
        lock (_gate) Set(now + wait);
    }

    /// <summary>The next one does not happen. With one each so often, the one after it does.</summary>
    /// <returns>False when there was none.</returns>
    public bool Cancel()
    {
        lock (_gate)
        {
            if (_at is not { } at) return false;
            Set(_every > 0 ? at.AddMinutes(_every) : null);
            return true;
        }
    }

    /// <summary>The server has just opened: whatever was planned before is done.</summary>
    public void Forget()
    {
        lock (_gate) { _every = 0; Set(null); }
    }

    /// <returns>The seconds left when it is time to say them, zero when it is time to restart, and null the rest of the time.</returns>
    public int? Tick(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_at is not { } at) return null;
            int left = (int)Math.Ceiling((at - now).TotalSeconds);
            if (left <= 0) { Set(null); return 0; }
            int notice = Notices.LastOrDefault(n => n >= left);
            if (notice == 0 || notice >= _told) return null;
            _told = notice;
            return notice - left <= 2 ? notice : left;  // a turn of the clock that comes late is still "60 seconds"
        }
    }

    private void Set(DateTimeOffset? at) => (_at, _told) = (at, int.MaxValue);
}
