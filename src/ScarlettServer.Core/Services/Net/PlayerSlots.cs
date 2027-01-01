namespace ScarlettServer.Services.Net;

/// <summary>
/// A short number for each player, for what is said of them many times each second. It is never zero, and the one of somebody who
/// left is not given again until all the others were used: an old message does not name somebody else.
/// </summary>
public sealed class PlayerSlots
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ushort> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ushort> _used = [];
    private ushort _last;

    public ushort Of(string playerId)
    {
        lock (_gate)
        {
            if (_slots.TryGetValue(playerId, out ushort known)) return known;
            do _last = _last == ushort.MaxValue ? (ushort)1 : (ushort)(_last + 1);
            while (!_used.Add(_last));
            return _slots[playerId] = _last;
        }
    }

    public void Forget(string playerId)
    {
        lock (_gate)
            if (_slots.Remove(playerId, out ushort free)) _used.Remove(free);
    }
}
