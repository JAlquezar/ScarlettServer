using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private async Task AreaHostLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMilliseconds(1000), ct); }
            catch (OperationCanceledException) { break; }

            if (_udp is null || _peers.IsEmpty)
                continue;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            var samples = new List<AreaPeerSample>(_peers.Count);
            foreach (var kv in _peers)
            {
                PeerEntry p = kv.Value;
                if (p.HasPos && !string.IsNullOrWhiteSpace(p.PlayerId))
                    samples.Add(new AreaPeerSample(p.PlayerId, p.X, p.Y, p.Z, p.LastSeenUtc, p.Seat, p.VehicleNetId, p.BucketId));
            }

            IReadOnlyDictionary<string, AreaHostAssignment> assignments = _areaHost.Evaluate(samples, now);
            if (_worldSync is { SharedAmbient: false } || assignments.Count == 0)
                continue;

            foreach (var kv in _peers)
            {
                PeerEntry p = kv.Value;
                if (string.IsNullOrWhiteSpace(p.PlayerId))
                    continue;
                if (!assignments.TryGetValue(p.PlayerId, out AreaHostAssignment? a))
                    continue;

                string msg = string.Create(
                    CultureInfo.InvariantCulture,
                    $"AREAHOST:{(a.IsHost ? 1 : 0)}|{a.HostPlayerId}|{a.FollowerCount}|{a.Epoch}");
                await DeliverPeerDatagramAsync(_udp, p, Encoding.UTF8.GetBytes(msg), ct);
            }
        }
    }

    private async Task HandleAmbientOrDamagePacketAsync(
        UdpClient udp,
        string senderKey,
        string ctrlKind,
        string payload,
        byte[] buffer,
        CancellationToken ct)
    {
        if (!_peers.TryGetValue(senderKey, out PeerEntry? sender))
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        sender.LastSeenUtc = now;
        if (string.IsNullOrWhiteSpace(sender.PlayerId))
            return;

        switch (ctrlKind)
        {
            case "AMB_VEH":
            case "AMB_PED":
            {
                if (_worldSync is { SharedAmbient: false })
                    return;
                if (!ConsumeWindowQuota(ref sender.AmbWindowStartUtc, ref sender.AmbPacketsInWindow, now, 80))
                    return;
                if (!_areaHost.TryGetAssignment(sender.PlayerId, out AreaHostAssignment senderAssign) || !senderAssign.IsHost)
                    return;

                foreach (var kv in _peers)
                {
                    if (kv.Key == senderKey || string.IsNullOrWhiteSpace(kv.Value.PlayerId))
                        continue;
                    if (_areaHost.TryGetAssignment(kv.Value.PlayerId, out AreaHostAssignment targetAssign) &&
                        !targetAssign.IsHost &&
                        string.Equals(targetAssign.HostPlayerId, sender.PlayerId, StringComparison.Ordinal))
                    {
                        await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
                    }
                }
                return;
            }

            case "AMB_HIT":
            {
                if (!ConsumeWindowQuota(ref sender.AmbHitWindowStartUtc, ref sender.AmbHitsInWindow, now, 20))
                    return;
                string[] parts = payload.Split('|');
                if (parts.Length < 5)
                    return;

                await ForwardToClusterPeersAsync(udp, senderKey, sender.PlayerId, buffer, ct);
                return;
            }

            case "AMB_CLAIM":
            {
                string[] parts = payload.Split('|');
                if (parts.Length < 2)
                    return;

                await ForwardToClusterPeersAsync(udp, senderKey, sender.PlayerId, buffer, ct);
                return;
            }

            case "VEHDMG":
            {
                if (!ConsumeWindowQuota(ref sender.VehDmgWindowStartUtc, ref sender.VehDmgInWindow, now, 15))
                    return;

                double radius = _worldSync?.ScopeRadiusMeters ?? 350.0;
                double radiusSq = radius > 0 ? radius * radius : double.MaxValue;
                foreach (var kv in _peers)
                {
                    if (kv.Key == senderKey || kv.Value.BucketId != sender.BucketId)
                        continue;
                    if (sender.HasPos && kv.Value.HasPos && DistanceSq(sender, kv.Value) > radiusSq)
                        continue;
                    await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
                }
                return;
            }
        }
    }

    private async Task ForwardToClusterPeersAsync(
        UdpClient udp,
        string senderKey,
        string senderPlayerId,
        byte[] buffer,
        CancellationToken ct)
    {
        if (_areaHost.TryGetAssignment(senderPlayerId, out AreaHostAssignment senderAssign))
        {
            foreach (var kv in _peers)
            {
                if (kv.Key == senderKey || string.IsNullOrWhiteSpace(kv.Value.PlayerId))
                    continue;
                if (_areaHost.TryGetAssignment(kv.Value.PlayerId, out AreaHostAssignment peerAssign) &&
                    string.Equals(peerAssign.HostPlayerId, senderAssign.HostPlayerId, StringComparison.Ordinal))
                {
                    await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
                }
            }
            return;
        }

        // Fallback when AreaHost hasn't evaluated yet: forward within 350 m scope.
        _peers.TryGetValue(senderKey, out PeerEntry? sender);
        double maxSq = 350.0 * 350.0;
        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey || (sender is not null && kv.Value.BucketId != sender.BucketId))
                continue;
            if (sender is { HasPos: true } && kv.Value.HasPos && DistanceSq(sender, kv.Value) > maxSq)
                continue;
            await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private static bool ConsumeWindowQuota(
        ref DateTimeOffset windowStart,
        ref int counter,
        DateTimeOffset now,
        int maxPerSecond)
    {
        if ((now - windowStart).TotalSeconds >= 1.0)
        {
            windowStart = now;
            counter = 0;
        }
        return ++counter <= maxPerSecond;
    }

    private static readonly (string Prefix, string Kind)[] ControlPrefixes =
    [
        ("HELLO:", "HELLO"), ("SYNC:", "SYNC"), ("SHOT:", "SHOT"), ("HIT:", "HIT"), ("OUTFIT:", "OUTFIT"), ("REVIVE:", "REVIVE"),
        ("CHAT:", "CHAT"), ("EVENT:", "EVENT"), ("AMB_VEH:", "AMB_VEH"), ("AMB_PED:", "AMB_PED"),
        ("AMB_HIT:", "AMB_HIT"), ("AMB_CLAIM:", "AMB_CLAIM"), ("VEHDMG:", "VEHDMG"), ("VOICE:", "VOICE"),
    ];

    private static bool IsControlPacket(byte[] buffer, out string kind, out string payload)
    {
        kind = string.Empty;
        payload = string.Empty;
        if (buffer.Length < 4 || buffer.Length > 1450) return false;

        string text = Encoding.UTF8.GetString(buffer);
        if (text.Equals("PING", StringComparison.OrdinalIgnoreCase)) { kind = "PING"; return true; }
        foreach ((string pfx, string k) in ControlPrefixes)
        {
            if (text.StartsWith(pfx, StringComparison.Ordinal))
            {
                kind = k;
                payload = text[pfx.Length..].Trim();
                return true;
            }
        }
        return false;
    }
}
