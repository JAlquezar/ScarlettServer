using System.Buffers.Binary;

namespace ScarlettServer.Services.Net;

/// <summary>What a game says each second of its line.</summary>
/// <param name="LossPermille">Packets of each thousand that did not arrive.</param>
/// <param name="RttMs">Time to the server and back, now.</param>
/// <param name="LeastRttMs">The best of this connection: what is over it is a queue.</param>
public readonly record struct LinkReport(ushort LossPermille, ushort RttMs, ushort LeastRttMs, uint BytesPerSecond)
{
    public byte[] Encode()
    {
        byte[] b = new byte[10];
        BinaryPrimitives.WriteUInt16LittleEndian(b, LossPermille);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), RttMs);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), LeastRttMs);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(6), BytesPerSecond);
        return b;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LinkReport r)
    {
        bool ok = b.Length >= 10;
        r = ok ? new LinkReport(BinaryPrimitives.ReadUInt16LittleEndian(b), BinaryPrimitives.ReadUInt16LittleEndian(b[2..]), BinaryPrimitives.ReadUInt16LittleEndian(b[4..]), BinaryPrimitives.ReadUInt32LittleEndian(b[6..])) : default;
        return ok && r.LossPermille <= 1000;
    }
}

/// <summary>
/// How much may be sent to one player. It grows little by little while there is more to say and the line takes it, and shrinks at once when
/// a queue grows on the way: with a queue everything arrives, but late, which in a game is worse than not arriving.
/// Packets that are lost without a queue are of the wifi, and sending less does not bring them back.
/// </summary>
public sealed class LinkBudget(int first)
{
    public const int Least = 24_000, Most = 600_000;
    private const int QueueMs = 60, LongQueueMs = 250, ManyLost = 120, CalmReports = 3;
    private const long EachMs = 800;

    private long _nextMs;
    private int _calm = CalmReports;

    public int BytesPerSecond { get; private set; } = first;

    /// <param name="wanted">Something had to wait since the last time: with more, more would have been sent.</param>
    public int Hear(LinkReport r, bool wanted, long nowMs)
    {
        if (nowMs < _nextMs) return BytesPerSecond;  // a game does not decide by insisting
        _nextMs = nowMs + EachMs;
        int queueMs = r.RttMs - r.LeastRttMs;
        if (queueMs > QueueMs || r.LossPermille > ManyLost)
        {
            // What really arrived is the best measure of what fits. With a long queue, less than that for a moment: it has to empty too.
            double less = BytesPerSecond * 0.8;
            if (queueMs > QueueMs && r.BytesPerSecond > 0) less = Math.Min(less, r.BytesPerSecond * (queueMs > LongQueueMs ? 0.5 : 0.85));
            BytesPerSecond = (int)Math.Clamp(less, Least, Most);
            _calm = 0;
        }
        else if (wanted && ++_calm > CalmReports) BytesPerSecond = (int)Math.Min(BytesPerSecond * 1.08 + 1000, Most);
        return BytesPerSecond;
    }
}
