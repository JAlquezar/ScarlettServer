using System.Collections.Concurrent;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Who went to another dimension leaves the games of the ones that stayed, and the other way round.</summary>
public sealed partial class ScarlettUdpRelay
{
    /// <summary>A race takes its players one after another: the ones that arrive together never stop seeing each other.</summary>
    private const int PartAfterMs = 400;
    private readonly ConcurrentDictionary<string, long> _moved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A game keeps whoever it does not hear of for half a minute, and they would be standing in the middle of the track.</summary>
    private void PumpPartings(long nowMs)
    {
        if (_moved.IsEmpty || _udp is not { } udp) return;
        string[] movers = [.. _moved.Where(m => nowMs - m.Value >= PartAfterMs).Select(m => m.Key)];
        foreach (string id in movers)
        {
            _moved.TryRemove(id, out _);
            PeerEntry? mover = _peers.Values.FirstOrDefault(p => string.Equals(p.PlayerId, id, StringComparison.OrdinalIgnoreCase));
            if (mover is null) continue;
            foreach (PeerEntry other in _peers.Values)
            {
                // Two that moved at the same time are told once.
                if (ReferenceEquals(other, mover) || other.PlayerId.Length == 0 || other.BucketId == mover.BucketId || _moved.ContainsKey(other.PlayerId)) continue;
                Part(udp, mover, other);
                Part(udp, other, mover);
            }
        }
    }

    /// <summary>The game of `from` takes away its copy of `who`. When they meet again it has to be dressed again.</summary>
    private void Part(System.Net.Sockets.UdpClient udp, PeerEntry from, PeerEntry who)
    {
        _looks.Unlearn(from.PlayerId, who.PlayerId);
        _dents.Unlearn(from.PlayerId, who.PlayerId);
        _ = DeliverPeerDatagramAsync(udp, from, Encoding.UTF8.GetBytes(FormatPeerLeft(who.PlayerId)), CancellationToken.None, reliable: true);
    }
}
