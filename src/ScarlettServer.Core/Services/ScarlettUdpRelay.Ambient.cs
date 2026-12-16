using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private int _lastLoggedAreaHostEpoch;
    private DateTimeOffset _lastSyncStatsLogUtc = DateTimeOffset.MinValue;
    private long _ambVehForwarded;
    private long _ambPedForwarded;
    private long _ambQuotaDropped;
    private long _vehDmgForwarded;
    private readonly ConcurrentDictionary<uint, int> _lastDmgMasksByVeh = new();

    private void ResetAmbientTelemetry()
    {
        _lastDmgMasksByVeh.Clear();
        _lastLoggedAreaHostEpoch = 0;
        _lastSyncStatsLogUtc = DateTimeOffset.MinValue;
        Interlocked.Exchange(ref _ambVehForwarded, 0);
        Interlocked.Exchange(ref _ambPedForwarded, 0);
        Interlocked.Exchange(ref _ambQuotaDropped, 0);
        Interlocked.Exchange(ref _vehDmgForwarded, 0);
    }

    private void RecordSnet2VehicleDamageTelemetry(string playerId, Snet2VehicleDamageNode vd)
    {
        Interlocked.Increment(ref _vehDmgForwarded);
        int maskPack = vd.TyreMask | (vd.DoorMask << 8) | (vd.WindowMask << 16);
        if (!_lastDmgMasksByVeh.TryGetValue(vd.VehNetId, out int prevMask) || prevMask != maskPack)
        {
            _lastDmgMasksByVeh[vd.VehNetId] = maskPack;
            Line?.Invoke(string.Create(
                CultureInfo.InvariantCulture,
                $"[veh-dmg] {playerId} net=0x{vd.VehNetId:x8} eng={vd.EngineHp} body={vd.BodyHp} tyres=0x{vd.TyreMask:x2} doors=0x{vd.DoorMask:x2} wins=0x{vd.WindowMask:x2}"));
        }
    }

    private async Task AreaHostLoopAsync(CancellationToken ct)
    {
        var previousAssignments = new Dictionary<string, AreaHostAssignment>(StringComparer.Ordinal);
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMilliseconds(500), ct); }
            catch (OperationCanceledException) { break; }

            if (_udp is null || _peers.IsEmpty)
                continue;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            var samples = new List<AreaPeerSample>(_peers.Count);
            foreach (var kv in _peers)
            {
                PeerEntry p = kv.Value;
                if (p.HasPos && !string.IsNullOrWhiteSpace(p.PlayerId))
                {
                    double latencyMs = 0.0;
                    if (_snet2 is not null &&
                        _snet2.TryGetSessionByPlayerId(p.PlayerId, out Snet2ServerSession? sess) &&
                        sess is not null)
                    {
                        latencyMs = sess.Lane0.SrttMs;
                    }
                    samples.Add(new AreaPeerSample(p.PlayerId, p.X, p.Y, p.Z, p.LastSeenUtc, p.BucketId, latencyMs));
                }
            }

            IReadOnlyDictionary<string, AreaHostAssignment> assignments = _areaHost.Evaluate(samples, now);
            int curEpoch = _areaHost.CurrentEpoch;
            // AreaHost has an 8 s stale window, while PruneStalePeers used 60 s. Do not
            // leave ownership on a vanished peer for almost a minute: remove it from the
            // entity registry as soon as the assignment disappears.
            if (_entityRegistry is not null)
            {
                foreach (string gonePeer in previousAssignments.Keys)
                {
                    if (assignments.ContainsKey(gonePeer)) continue;
                    EntityOutboundBatch removedBatch =
                        _entityRegistry.RemovePeer(gonePeer, Environment.TickCount64);
                    DispatchEntityBatch(removedBatch);
                    Line?.Invoke($"[ENTREG] PEER_REMOVE player={gonePeer} reason=areahost-stale");
                }
            }
            bool assignmentsChanged = assignments.Count != previousAssignments.Count;
            if (!assignmentsChanged)
            {
                foreach (var kv in assignments)
                {
                    if (!previousAssignments.TryGetValue(kv.Key, out AreaHostAssignment? prev) ||
                        !string.Equals(prev.HostPlayerId, kv.Value.HostPlayerId, StringComparison.Ordinal) ||
                        prev.IsHost != kv.Value.IsHost)
                    {
                        assignmentsChanged = true;
                        break;
                    }
                }
            }
            string areaHostReason = previousAssignments.Count == 0 ? "initial" : "zone";
            if (assignmentsChanged)
            {
                bool disconnect = false;
                bool latency = false;
                foreach (var kv in previousAssignments)
                {
                    if (!assignments.TryGetValue(kv.Key, out AreaHostAssignment? cur))
                    {
                        if (kv.Value.IsHost) disconnect = true;
                        continue;
                    }
                    if (!string.Equals(kv.Value.HostPlayerId, cur.HostPlayerId, StringComparison.Ordinal))
                    {
                        AreaPeerSample? oldHost = samples.FirstOrDefault(s =>
                            string.Equals(s.PlayerId, kv.Value.HostPlayerId, StringComparison.OrdinalIgnoreCase));
                        if (oldHost is null) disconnect = true;
                        else if (oldHost.LatencyMs >= AreaHostCoordinator.HostLatencyHardLimitMs) latency = true;
                    }
                }
                if (disconnect) areaHostReason = "disconnect";
                else if (latency) areaHostReason = "latency";
                else if (areaHostReason != "initial") areaHostReason = "zone";
                Line?.Invoke(string.Create(
                    CultureInfo.InvariantCulture,
                    $"[ENTREG] AREAHOST change epoch={curEpoch} peers={assignments.Count} " +
                    $"reason={areaHostReason} {_areaHost.FormatSummary()}"));
                previousAssignments = assignments.ToDictionary(
                    kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            }
            if (curEpoch != _lastLoggedAreaHostEpoch)
            {
                _lastLoggedAreaHostEpoch = curEpoch;
                Line?.Invoke($"[areahost] {_areaHost.FormatSummary()}");
            }
            if ((now - _lastSyncStatsLogUtc).TotalSeconds >= 30.0 && _peers.Count >= 2)
            {
                _lastSyncStatsLogUtc = now;
                Line?.Invoke(string.Create(
                    CultureInfo.InvariantCulture,
                    $"[sync-stats] ambV={Interlocked.Read(ref _ambVehForwarded)} ambP={Interlocked.Read(ref _ambPedForwarded)} ambDrop={Interlocked.Read(ref _ambQuotaDropped)} vehDmg={Interlocked.Read(ref _vehDmgForwarded)} | {FormatSnet2Stats()}"));
            }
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
                    $"AREAHOST:{(a.IsHost ? 1 : 0)}|{a.HostPlayerId}|{a.FollowerCount}|{a.Epoch}|{areaHostReason}");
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
        // A session that negotiated EntityRegistryV1 is authoritative through
        // ENTITY_* only. Its legacy ambient/vehicle packets must not be forwarded
        // or processed a second time.
        if (IsEntityRegistrySession(sender) &&
            ctrlKind is "AMB_VEH" or "AMB_PED" or "AMB_HIT" or "AMB_CLAIM" or "VEHDMG")
            return;

        switch (ctrlKind)
        {
            case "AMB_VEH":
            case "AMB_PED":
            {
                if (_worldSync is { SharedAmbient: false })
                    return;
                // Up to 32 vehicle customization items per ambient car can split a sample
                // into more packets than the old 4-cars-per-packet layout. Keep the host
                // quota generous enough that the full sampled traffic still fits.
                if (!ConsumeWindowQuota(ref sender.AmbWindowStartUtc, ref sender.AmbPacketsInWindow, now, 720))
                {
                    Interlocked.Increment(ref _ambQuotaDropped);
                    return;
                }
                if (!_areaHost.TryGetAssignment(sender.PlayerId, out AreaHostAssignment senderAssign) || !senderAssign.IsHost)
                    return;

                foreach (var kv in _peers)
                {
                    if (kv.Key == senderKey || string.IsNullOrWhiteSpace(kv.Value.PlayerId))
                        continue;
                    if (IsEntityRegistrySession(kv.Value))
                        continue;
                    if (_areaHost.TryGetAssignment(kv.Value.PlayerId, out AreaHostAssignment targetAssign) &&
                        !targetAssign.IsHost &&
                        string.Equals(targetAssign.HostPlayerId, sender.PlayerId, StringComparison.Ordinal))
                    {
                        if (ctrlKind == "AMB_VEH") Interlocked.Increment(ref _ambVehForwarded);
                        else Interlocked.Increment(ref _ambPedForwarded);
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
                if (IsEntityRegistrySession(kv.Value))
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
                if (IsEntityRegistrySession(kv.Value))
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
            if (IsEntityRegistrySession(kv.Value))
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
        ("AMB_HIT:", "AMB_HIT"), ("AMB_CLAIM:", "AMB_CLAIM"), ("VEHDMG:", "VEHDMG"), ("VEH_LOOK:", "VEH_LOOK"), ("VOICE:", "VOICE"),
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
