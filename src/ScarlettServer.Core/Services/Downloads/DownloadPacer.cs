using System.Net;

namespace ScarlettServer.Services.Downloads;

/// <param name="Total">Bytes each second for everybody together. 0 is no limit.</param>
/// <param name="Each">Bytes each second for one address.</param>
public readonly record struct DownloadLimits(double Total, double Each)
{
    private const double BytesInMegabit = 125_000;

    /// <param name="somebodyPlays">The line is shared with the game, and then the downloads leave it room.</param>
    public static DownloadLimits Of(ServerConfig config, bool somebodyPlays)
    {
        double part = somebodyPlays ? Math.Clamp(config.DownloadPlayingPercent, 5, 100) / 100.0 : 1;
        return new(Math.Max(0, config.DownloadTotalMbps) * BytesInMegabit * part, Math.Max(0, config.DownloadClientMbps) * BytesInMegabit * part);
    }
}

/// <summary>
/// Tells each download when its next piece may go. Each address has its own line and there is another one for all, and a piece leaves when
/// both have room. The limits are read again for each piece, so that one that started in an empty server slows down when people begin to play.
/// </summary>
public sealed class DownloadPacer(Func<DownloadLimits> limits, TimeProvider? clock = null)
{
    /// <summary>What may go at once after a rest. Without it a small file would wait for nothing.</summary>
    private static readonly TimeSpan Burst = TimeSpan.FromMilliseconds(250);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<IPAddress, DateTimeOffset> _each = [];
    private DateTimeOffset _all;

    /// <summary>Takes the turn of a piece, and says how long it has to wait for it.</summary>
    public TimeSpan Take(IPAddress who, int bytes)
    {
        DownloadLimits limit = limits();
        lock (_gate)
        {
            DateTimeOffset now = _clock.GetUtcNow(), start = now - Burst;
            if (_each.Count > 256) foreach (IPAddress old in _each.Where(e => e.Value < start).Select(e => e.Key).ToList()) _each.Remove(old);
            _each[who] = Later(_each.GetValueOrDefault(who), limit.Each);
            _all = Later(_all, limit.Total);
            TimeSpan wait = (_each[who] > _all ? _each[who] : _all) - now;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;

            DateTimeOffset Later(DateTimeOffset free, double perSecond) => perSecond <= 0 ? start : (free > start ? free : start) + TimeSpan.FromSeconds(bytes / perSecond);
        }
    }
}
