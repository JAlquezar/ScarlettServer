using System.Collections.Concurrent;

namespace ScarlettServer.Services.Security;

/// <summary>Who tries keys until one works. After some that are wrong, that address waits, and meanwhile the right one does not work either.</summary>
public sealed class FailedTries(int most = 5, int waitSeconds = 60)
{
    private sealed class Tries
    {
        public int Count;
        public DateTimeOffset Last, Until;
    }

    private const int MostPeople = 10_000;
    private readonly ConcurrentDictionary<string, Tries> _who = new(StringComparer.Ordinal);

    public int WaitSeconds => waitSeconds;

    public bool IsLocked(string who, DateTimeOffset? at = null)
    {
        if (!_who.TryGetValue(who, out Tries? t)) return false;
        lock (t) return t.Until > (at ?? DateTimeOffset.UtcNow);
    }

    /// <returns>True when from now on it has to wait.</returns>
    public bool Failed(string who, DateTimeOffset? at = null)
    {
        DateTimeOffset now = at ?? DateTimeOffset.UtcNow;
        if (_who.Count >= MostPeople) Forget(now);
        Tries t = _who.GetOrAdd(who, _ => new Tries());
        lock (t)
        {
            if (now - t.Last > TimeSpan.FromSeconds(waitSeconds)) t.Count = 0;  // one wrong each day is a slip
            t.Last = now;
            if (++t.Count < most) return false;
            t.Until = now.AddSeconds(waitSeconds);
            t.Count = 0;
            return true;
        }
    }

    public void Passed(string who) => _who.TryRemove(who, out _);

    private void Forget(DateTimeOffset now)
    {
        foreach ((string who, Tries t) in _who)
            if (now - t.Last > TimeSpan.FromSeconds(waitSeconds) && t.Until <= now) _who.TryRemove(who, out _);
    }
}
