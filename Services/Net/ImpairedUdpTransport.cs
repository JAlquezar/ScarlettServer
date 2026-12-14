using System.Net;

namespace ScarlettServer.Services.Net;

public sealed record ImpairedUdpProfile(
    int BaseLatencyMs = 25,
    int JitterMs = 15,
    double LossRate = 0.04,
    double ReorderRate = 0.05,
    double DuplicateRate = 0.03,
    int MaxMtuBytes = 1400,
    int Seed = 1337);

public readonly record struct QueuedDatagram(
    IPEndPoint Source,
    IPEndPoint Destination,
    byte[] Payload,
    long DeliverAtMs);

/// <summary>
/// Deterministic in-memory degraded UDP network simulator (latency, jitter, loss,
/// packet reordering, duplication, and MTU enforcement) for zero-flake SNET2 CI tests.
/// </summary>
public sealed class ImpairedUdpTransport
{
    private readonly ImpairedUdpProfile _profile;
    private readonly Random _rng;
    private readonly List<QueuedDatagram> _inFlight = new();

    public long SentPackets { get; private set; }
    public long DroppedPackets { get; private set; }
    public long DuplicatedPackets { get; private set; }
    public long ReorderedPackets { get; private set; }

    public ImpairedUdpTransport(ImpairedUdpProfile? profile = null)
    {
        _profile = profile ?? new ImpairedUdpProfile();
        _rng = new Random(_profile.Seed);
    }

    public void Enqueue(IPEndPoint src, IPEndPoint dst, ReadOnlySpan<byte> payload, long nowMs)
    {
        SentPackets++;
        if (payload.Length > _profile.MaxMtuBytes || _rng.NextDouble() < _profile.LossRate)
        {
            DroppedPackets++;
            return;
        }

        int jitter = _profile.JitterMs > 0 ? _rng.Next(0, _profile.JitterMs + 1) : 0;
        int reorderExtra = 0;
        if (_rng.NextDouble() < _profile.ReorderRate)
        {
            reorderExtra = 18 + _rng.Next(0, 22);
            ReorderedPackets++;
        }

        long deliverAt = nowMs + _profile.BaseLatencyMs + jitter + reorderExtra;
        byte[] copy = payload.ToArray();
        _inFlight.Add(new QueuedDatagram(src, dst, copy, deliverAt));

        if (_rng.NextDouble() < _profile.DuplicateRate)
        {
            DuplicatedPackets++;
            _inFlight.Add(new QueuedDatagram(src, dst, copy.ToArray(), deliverAt + 5));
        }
    }

    public List<QueuedDatagram> DrainDue(IPEndPoint targetEndPoint, long nowMs)
    {
        var ready = new List<QueuedDatagram>();
        for (int i = _inFlight.Count - 1; i >= 0; i--)
        {
            if (_inFlight[i].Destination.Equals(targetEndPoint) && _inFlight[i].DeliverAtMs <= nowMs)
            {
                ready.Add(_inFlight[i]);
                _inFlight.RemoveAt(i);
            }
        }
        ready.Sort(static (a, b) => a.DeliverAtMs.CompareTo(b.DeliverAtMs));
        return ready;
    }

    public int PendingCount => _inFlight.Count;
}
