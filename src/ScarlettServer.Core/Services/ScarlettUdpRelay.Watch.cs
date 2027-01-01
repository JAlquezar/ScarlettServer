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

    /// <summary>A part of the world where nobody is.</summary>
    private const int Nowhere = int.MinValue;
    private readonly ConcurrentDictionary<string, bool> _hidden = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The rest does not see this player, nor hears it near, nor is hurt by it: for the other games it is not there. It sees everybody.</summary>
    public void Hide(string playerId, bool hidden)
    {
        if (!hidden) { _hidden.TryRemove(playerId, out _); return; }
        if (FindPeerByPlayerId(playerId) is not { } peer || !_hidden.TryAdd(playerId, true) || _udp is not { } udp) return;
        foreach (PeerEntry other in _peers.Values)
            if (other.BucketId == peer.BucketId && !ReferenceEquals(other, peer) && other.PlayerId.Length != 0) Part(udp, other, peer);
    }

    public bool IsHidden(string playerId) => _hidden.ContainsKey(playerId);

    /// <summary>Where the rest finds it.</summary>
    private int SeenIn(PeerEntry peer) => IsHidden(peer.PlayerId) ? Nowhere : peer.BucketId;

    /// <summary>A resource is going to move this player: for a while, where they appear is not suspicious.</summary>
    public void AllowJumps(string playerId, int ms)
    {
        AntiCheat.AllowJumps(playerId, ms);
        if (_recording) Recorder.AllowJumps(playerId, Environment.TickCount64 + ms);
    }
}
