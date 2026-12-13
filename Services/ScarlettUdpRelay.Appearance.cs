using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, byte[]> _cachedOutfits = new(StringComparer.OrdinalIgnoreCase);

    public void CacheAndBroadcastOutfit(string playerId, string packetText)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(packetText))
            return;

        byte[] bytes = Encoding.UTF8.GetBytes(packetText);
        _cachedOutfits[playerId.Trim()] = bytes;
        if (IsRunning && _udp is not null && !_peers.IsEmpty)
        {
            foreach (var kv in _peers)
            {
                if (!string.Equals(kv.Value.PlayerId, playerId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    try { _ = _udp.SendAsync(bytes, kv.Value.EndPoint); Interlocked.Increment(ref _packetsForwarded); }
                    catch { /* transient peer send error */ }
                }
            }
        }
    }

    private void CacheOutfitPacket(string payload, byte[] rawBytes)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return;

        int sep = payload.IndexOf('|');
        string playerId = sep > 0 ? payload[..sep].Trim() : string.Empty;
        if (!string.IsNullOrEmpty(playerId))
        {
            byte[] copy = new byte[rawBytes.Length];
            Buffer.BlockCopy(rawBytes, 0, copy, 0, rawBytes.Length);
            _cachedOutfits[playerId] = copy;
        }
        Line?.Invoke($"[outfit] {payload}");
    }

    private async Task SendCachedOutfitsToPeerAsync(UdpClient udp, IPEndPoint target, CancellationToken ct)
    {
        foreach (var kv in _cachedOutfits)
        {
            await SendPacketSafeAsync(udp, target, kv.Value, ct);
        }
    }

    private void RemoveCachedOutfitIfOrphaned(string? playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return;

        bool stillOnline = _peers.Values.Any(p => string.Equals(p.PlayerId, playerId, StringComparison.OrdinalIgnoreCase));
        if (!stillOnline)
            _cachedOutfits.TryRemove(playerId, out _);
    }
}
