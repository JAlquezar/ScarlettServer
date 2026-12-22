using System.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Simulated network cut. When the game and the server share a computer, unplugging the network changes nothing between them.
/// </summary>
public sealed partial class ScarlettUdpRelay
{
    public const int MaxNetCutSeconds = 120;

    private volatile HashSet<IPEndPoint> _uncut = [];
    private long _cutUntilMs;

    /// <summary>For a while the server neither hears nor answers the players. Bots stay connected.</summary>
    public void CutNetwork(TimeSpan duration)
    {
        _uncut = _peers.Values.Where(p => BotSimulatorService.IsBotId(p.PlayerId)).Select(p => p.EndPoint).ToHashSet();
        Interlocked.Exchange(ref _cutUntilMs, Environment.TickCount64 + (long)duration.TotalMilliseconds);
    }

    private bool IsCut(IPEndPoint remote)
    {
        long until = Interlocked.Read(ref _cutUntilMs);
        return until != 0 && Environment.TickCount64 < until && !_uncut.Contains(remote);
    }
}
