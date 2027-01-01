namespace ScarlettServer.Services.Net;

/// <summary>
/// The clothes of each player, told once to whoever gets near enough to see them. Before they went to everybody, again every fifteen seconds,
/// and whoever arrived between two of those times saw the others with the wrong ones. It is repeated once a minute, because a game forgets
/// whoever it did not hear of for a while. The dents of the car that each one drives go in another book, which does not repeat them.
/// </summary>
public sealed class AppearanceBook(long againMs = 60_000)
{

    private sealed class Entry { public byte[] Payload = []; public int Version; }

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _looks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, (int Version, long AtMs)>> _told = new(StringComparer.OrdinalIgnoreCase);

    public void Say(string playerId, byte[] payload)
    {
        lock (_gate)
        {
            if (!_looks.TryGetValue(playerId, out Entry? e)) _looks[playerId] = e = new Entry();
            if (e.Version != 0 && e.Payload.AsSpan().SequenceEqual(payload)) return;
            e.Payload = payload;
            e.Version++;
        }
    }

    /// <summary>What that player wears, as its game said it.</summary>
    public byte[]? Of(string playerId)
    {
        lock (_gate) return _looks.TryGetValue(playerId, out Entry? e) && e.Version != 0 ? e.Payload : null;
    }

    /// <summary>The player left, or opened another connection and has to hear everything again.</summary>
    public void Forget(string playerId, bool left)
    {
        lock (_gate)
        {
            _told.Remove(playerId);
            if (!left) return;
            _looks.Remove(playerId);
            foreach (Dictionary<string, (int, long)> told in _told.Values) told.Remove(playerId);
        }
    }

    /// <summary>That game has taken away the copy of the other one, with its clothes.</summary>
    public void Unlearn(string receiver, string of)
    {
        lock (_gate) if (_told.TryGetValue(receiver, out Dictionary<string, (int, long)>? told)) told.Remove(of);
    }

    /// <summary>What `receiver` still does not know of the ones it can see.</summary>
    public List<byte[]> Missing(string receiver, IEnumerable<string> seen, long nowMs)
    {
        var missing = new List<byte[]>();
        lock (_gate)
        {
            foreach (string id in seen)
            {
                if (!_looks.TryGetValue(id, out Entry? e) || string.Equals(id, receiver, StringComparison.OrdinalIgnoreCase)) continue;
                if (!_told.TryGetValue(receiver, out Dictionary<string, (int Version, long AtMs)>? told)) _told[receiver] = told = new(StringComparer.OrdinalIgnoreCase);
                if (told.TryGetValue(id, out var last) && last.Version == e.Version && nowMs - last.AtMs < againMs) continue;
                told[id] = (e.Version, nowMs);
                missing.Add(e.Payload);
            }
        }
        return missing;
    }
}
