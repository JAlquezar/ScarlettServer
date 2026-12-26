using System.Collections.Concurrent;

namespace ScarlettServer.Services;

/// <summary>Players who watch another one: they also get what is around that one, wherever it is.</summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, string> _watching = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Both must be in the same instance of the world. With null, or when the other one leaves, it ends.</summary>
    public void Watch(string playerId, string? watched)
    {
        if (watched is null) _watching.TryRemove(playerId, out _); else _watching[playerId] = watched;
        _entities.Watch(playerId, watched);
        _pacer.Watch(playerId, watched);
    }

    private bool IsFar(PeerEntry sender, PeerEntry receiver, double maxSq)
    {
        if (!sender.HasPos || !receiver.HasPos || DistanceSq(sender, receiver) <= maxSq) return false;
        if (!_watching.TryGetValue(receiver.PlayerId, out string? id) || FindPeerByPlayerId(id) is not { HasPos: true } watched) return true;
        return watched.BucketId != receiver.BucketId || DistanceSq(sender, watched) > maxSq;
    }

    /// <summary>A resource is going to move this player: for a while, where they appear is not suspicious.</summary>
    public void AllowJumps(string playerId, int ms)
    {
        AntiCheat.AllowJumps(playerId, ms);
        if (_recording) Recorder.AllowJumps(playerId, Environment.TickCount64 + ms);
    }
}
