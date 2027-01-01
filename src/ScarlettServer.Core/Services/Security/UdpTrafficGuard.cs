using System.Net;
using ScarlettServer.Services.Meet;

namespace ScarlettServer.Services.Security;

/// <summary>
/// Token-bucket limits per source address, applied before any parsing. The table is bounded:
/// once full, unknown addresses share one bucket so a flood cannot grow memory.
/// </summary>
public sealed class UdpTrafficGuard
{
    public const int MaxDatagramBytes = 2048;
    public const int MaxTrackedAddresses = 4096;
    public const int PacketsPerSecond = 5000;
    public const int HandshakesPerSecond = 20;
    public const int HandshakeBurst = 60;
    private const long IdleMs = 10_000;

    private sealed class Entry(long nowMs)
    {
        public double Packets = PacketsPerSecond;
        public double Handshakes = HandshakeBurst;
        public long LastMs = nowMs;
    }

    private readonly object _gate = new();
    private readonly Dictionary<IPAddress, Entry> _entries = new();
    private readonly Entry _shared = new(0);
    private long _lastPruneMs;

    public long Dropped { get; private set; }
    public int TrackedAddresses { get { lock (_gate) return _entries.Count; } }

    public bool TryAccept(IPAddress source, int length, bool isHandshake, long nowMs)
    {
        lock (_gate)
        {
            if (length > MaxDatagramBytes)
            {
                Dropped++;
                return false;
            }

            Entry e = Resolve(Ipv6.House(source), nowMs);
            double elapsed = Math.Max(0, nowMs - e.LastMs) / 1000.0;
            e.LastMs = nowMs;
            e.Packets = Math.Min(PacketsPerSecond, e.Packets + elapsed * PacketsPerSecond);
            e.Handshakes = Math.Min(HandshakeBurst, e.Handshakes + elapsed * HandshakesPerSecond);

            if (e.Packets < 1 || (isHandshake && e.Handshakes < 1))
            {
                Dropped++;
                return false;
            }
            e.Packets -= 1;
            if (isHandshake) e.Handshakes -= 1;
            return true;
        }
    }

    private Entry Resolve(IPAddress source, long nowMs)
    {
        if (_entries.TryGetValue(source, out Entry? found)) return found;
        if (_entries.Count >= MaxTrackedAddresses && nowMs - _lastPruneMs >= 1000)
        {
            _lastPruneMs = nowMs;
            foreach (IPAddress stale in _entries.Where(kv => nowMs - kv.Value.LastMs > IdleMs).Select(kv => kv.Key).ToList())
                _entries.Remove(stale);
        }
        if (_entries.Count >= MaxTrackedAddresses) return _shared;
        var created = new Entry(nowMs);
        _entries[source] = created;
        return created;
    }
}
