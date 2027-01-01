namespace ScarlettServer.Services.LoadTest;

/// <summary>
/// The connection of a player that is not good: it loses packets, makes them wait and carries only so much. What does not fit waits in a
/// queue, as in the router of a house, and what does not fit in the queue is lost.
/// </summary>
public sealed class BadLine(double lossPercent, int delayMs, int jitterMs, int bytesPerSecond, int seed)
{
    private const double QueueMs = 1500;
    private readonly Random _random = new(seed);
    private double _freeAtMs;

    /// <summary>False when it is lost. Otherwise, when it arrives.</summary>
    public bool TryPass(int bytes, double nowMs, out double atMs)
    {
        atMs = nowMs;
        if (_random.NextDouble() * 100 < lossPercent) return false;
        if (bytesPerSecond > 0)
        {
            double start = Math.Max(nowMs, _freeAtMs);
            if (start - nowMs > QueueMs) return false;
            _freeAtMs = atMs = start + bytes * 1000.0 / bytesPerSecond;
        }
        atMs += delayMs + _random.NextDouble() * jitterMs;
        return true;
    }
}
