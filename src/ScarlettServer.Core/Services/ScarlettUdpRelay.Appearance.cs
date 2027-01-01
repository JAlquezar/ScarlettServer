using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, byte[]> _cachedOutfits = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<uint, byte[]> _cachedVehLooks = new();

    public void CacheAndBroadcastOutfit(string playerId, string packetText)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(packetText))
            return;

        string cleanId = playerId.Trim();
        byte[] bytes = Encoding.UTF8.GetBytes(packetText);
        _cachedOutfits[cleanId] = bytes;
        int sep = packetText.IndexOf('|');
        uint[] parsedItems = sep > 0 ? ParseHexItems(packetText[(sep + 1)..], ',') : [];
        Snet2AppearanceNode? apNode = _snet2?.Nodes.UpsertAppearanceItems(cleanId, parsedItems);

        if (!IsRunning || _udp is null || _peers.IsEmpty)
            return;

        if (_snet2 is not null && apNode is not null)
        {
            byte[] enc = Snet2NodeCodecs.EncodeAppearance(apNode);
            long nowMs = Environment.TickCount64;
            var sink = new UdpSnet2Sink(_udp, this);
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (!string.Equals(target.PlayerId, cleanId, StringComparison.OrdinalIgnoreCase))
                    _snet2.SendReliableToSession(target, sink, (byte)Snet2Tag.NodeAppearance, enc, nowMs);
            }
        }

        foreach (var kv in _peers)
        {
            if (!kv.Value.IsSnet2 && !string.Equals(kv.Value.PlayerId, cleanId, StringComparison.OrdinalIgnoreCase))
                _ = SendPacketSafeAsync(_udp, kv.Value.EndPoint, bytes, CancellationToken.None);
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
            uint[] parsedItems = ParseHexItems(payload[(sep + 1)..], ',');
            _snet2?.Nodes.UpsertAppearanceItems(playerId, parsedItems);
        }
        Line?.Invoke($"[outfit] {payload}");
    }

    private async Task HandleVehLookPacketAsync(
        UdpClient udp, PeerEntry sender, string payload, byte[] rawBytes, CancellationToken ct)
    {
        if (!ConsumeWindowQuota(ref sender.LookWindowStartUtc, ref sender.LooksInWindow, DateTimeOffset.UtcNow, 30))
            return;
        string[] parts = payload.Split('|');
        if (parts.Length < 3 || !TryParseHexOrUInt(parts[1], out uint vehNetId) || vehNetId == 0)
            return;
        // Only whoever moves a vehicle says how it is. It is repeated every few seconds, so whoever has just got in does not lose anything.
        if (_entities.TryGet(vehNetId, out EntityView e) &&
            (!string.Equals(e.Owner, sender.PlayerId, StringComparison.OrdinalIgnoreCase) || !_entities.SetLook(vehNetId, LookIn(parts))))
            return;

        byte[] copy = new byte[rawBytes.Length];
        Buffer.BlockCopy(rawBytes, 0, copy, 0, rawBytes.Length);
        if (_cachedVehLooks.Count > 256)
            _cachedVehLooks.Clear();
        _cachedVehLooks[vehNetId] = copy;

        foreach (var kv in _peers)
        {
            if (kv.Key != sender.Key && kv.Value.BucketId == sender.BucketId)
                await DeliverPeerDatagramAsync(udp, kv.Value, copy, ct, reliable: true);
        }
    }

    /// <summary>The look of a vehicle as the registry has it, from what its driver says. Empty when it makes no sense.</summary>
    private static byte[] LookIn(string[] parts)
    {
        if (!uint.TryParse(parts.Length > 3 ? parts[3] : "0", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint preset)) return [];
        byte[] first = BitConverter.GetBytes(preset);
        if (parts[2] is "none" or "") return first;
        if (!parts[2].StartsWith("b64:", StringComparison.Ordinal)) return [.. first, .. ParseHexItems(parts[2], '+').SelectMany(BitConverter.GetBytes)];
        byte[] items = new byte[Snet2EntityCodecs.MaxMetadataBytes];
        return Convert.TryFromBase64String(parts[2][4..], items, out int length) ? [.. first, .. items.AsSpan(0, length)] : [];
    }

    /// <summary>A script changes how a vehicle looks: the same as if its driver had been in a workshop, and also for the driver.</summary>
    public bool SetVehicleLook(uint netId, byte[] look)
    {
        if (!_entities.SetLook(netId, look) || !_entities.TryGet(netId, out EntityView e)) return false;
        string items = look.Length == 4 ? "none" : "b64:" + Convert.ToBase64String(look.AsSpan(4));
        byte[] told = Encoding.UTF8.GetBytes($"VEH_LOOK:{OfTheServer}|0x{netId:x8}|{items}|{BitConverter.ToUInt32(look):x}");
        _cachedVehLooks[netId] = told;
        if (_udp is not { } udp) return true;
        foreach (PeerEntry p in _peers.Values) if (p.BucketId == e.Bucket) _ = DeliverPeerDatagramAsync(udp, p, told, CancellationToken.None, reliable: true);
        return true;
    }

    /// <summary>Who says it when it is not a player. No identifier of a player is like this.</summary>
    private const string OfTheServer = "scarlett";

    private async Task SendCachedOutfitsToPeerAsync(UdpClient udp, IPEndPoint target, CancellationToken ct)
    {
        foreach (var kv in _cachedOutfits)
            await SendPacketSafeAsync(udp, target, kv.Value, ct);
        foreach (var kv in _cachedVehLooks)
            await SendPacketSafeAsync(udp, target, kv.Value, ct);
    }

    private async Task SendCachedExtrasToSnet2PeerAsync(UdpClient udp, PeerEntry target, CancellationToken ct)
    {
        foreach (var kv in _cachedOutfits)
        {
            if (string.Equals(kv.Key, target.PlayerId, StringComparison.OrdinalIgnoreCase)) continue;
            if (_snet2?.Nodes.HasAppearance(kv.Key) == true) continue;
            await DeliverPeerDatagramAsync(udp, target, kv.Value, ct, reliable: true);
        }
        foreach (var kv in _cachedVehLooks)
            await DeliverPeerDatagramAsync(udp, target, kv.Value, ct, reliable: true);
        if (target.IsSnet2)
        {
            Line?.Invoke(
                $"[snet2] cached extras -> {target.PlayerId} (looks={_cachedVehLooks.Count}, outfits={_cachedOutfits.Count})");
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

    private static uint[] ParseHexItems(string raw, char sep)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Equals("none", StringComparison.OrdinalIgnoreCase))
            return [];

        string[] tokens = raw.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<uint>(tokens.Length);
        foreach (string tok in tokens)
        {
            if (TryParseHexOrUInt(tok, out uint val) && val != 0)
                list.Add(val);
        }
        return [.. list];
    }

    private static bool TryParseHexOrUInt(string raw, out uint value)
    {
        string s = raw.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
