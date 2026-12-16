using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private sealed class UdpSnet2Sink(UdpClient udp, ScarlettUdpRelay owner) : ISnet2PacketSink
    {
        public void SendRaw(IPEndPoint remote, ReadOnlyMemory<byte> datagram)
        {
            try
            {
                _ = udp.SendAsync(datagram.ToArray(), datagram.Length, remote);
                Interlocked.Increment(ref owner._packetsForwarded);
            }
            catch { /* Ignore transient UDP send error */ }
        }
    }

    private Snet2ServerTransport? _snet2;

    public Snet2ServerTransport? Snet2Transport => _snet2;

    private void InitSnet2(string baseDir)
    {
        string keyPath = Path.Combine(baseDir, "data", "server_identity.key");
        _snet2 = new Snet2ServerTransport(keyPath);
    }

    private void ShutdownSnet2() => _snet2 = null;

    public string FormatSnet2Stats()
    {
        if (_snet2 is null) return "SNET2: not active";
        Snet2NodeStore n = _snet2.Nodes;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"SNET2: sessions={_snet2.ActiveSessionCount} handshakes={Interlocked.Read(ref _snet2.HandshakesCompleted)} aeadFail={Interlocked.Read(ref _snet2.AeadDecryptFailures)} replayDrop={Interlocked.Read(ref _snet2.ReplayRejected)} cookieDrop={Interlocked.Read(ref _snet2.CookiesRejected)} parkedSkip={n.ParkedThrottleSkips} egressDrop={n.EgressDrops}");
    }

    public bool SetPlayerRoutingBucket(string playerId, int bucketId, string weather = "", short hour = -1, short minute = -1)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return false;
        string cleanId = playerId.Trim();
        var assign = new Snet2BucketAssign(bucketId, weather ?? "", hour, minute);

        foreach (var kv in _peers)
        {
            if (string.Equals(kv.Value.PlayerId, cleanId, StringComparison.OrdinalIgnoreCase))
                kv.Value.BucketId = bucketId;
        }

        if (_snet2 is not null && _udp is not null)
        {
            _snet2.Nodes.SetPlayerBucket(cleanId, assign);
            if (_snet2.TryGetSessionByPlayerId(cleanId, out Snet2ServerSession? sess) && sess is not null)
            {
                sess.BucketId = bucketId;
                var sink = new UdpSnet2Sink(_udp, this);
                long nowMs = Environment.TickCount64;
                _snet2.SendReliableToSession(sess, sink, (byte)Snet2Tag.BucketAssign, Snet2NodeCodecs.EncodeBucketAssign(assign), nowMs);
                foreach (var snap in _snet2.Nodes.QueueJoinSnapshots(cleanId, bucketId))
                    _snet2.SendToSession(sess, sink, [new Snet2Tlv(snap.Tag, snap.Payload)], nowMs, critical: false);
            }
        }
        return true;
    }

    private async Task HandleSnet2DatagramAsync(UdpClient udp, IPEndPoint remote, byte[] raw, CancellationToken ct)
    {
        if (_snet2 is null) return;
        var sink = new UdpSnet2Sink(udp, this);
        long nowMs = Environment.TickCount64;
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;

        if (!_snet2.TryHandlePacket(remote, raw, sink, nowMs, nowUtc, out Snet2InboundDispatch? dispatch) || dispatch is null)
            return;

        PeerEntry peer = _peers.GetOrAdd(dispatch.SenderKey, _ => new PeerEntry { EndPoint = remote });
        peer.EndPoint = remote;
        peer.PlayerId = dispatch.PlayerId;
        peer.IsSnet2 = true;
        peer.BucketId = dispatch.BucketId;
        peer.LastSeenUtc = nowUtc;

        // Send the cached outfits/vehicle looks once per SNET2 session. The previous
        // condition also fired on every empty ACK datagram, creating a reliable-lane
        // feedback loop: VEH_LOOK -> ACK -> all cached VEH_LOOK -> ACK -> ...
        if (peer.CachedExtrasSessionId != dispatch.SessionId)
        {
            await SendCachedExtrasToSnet2PeerAsync(udp, peer, ct);
            peer.CachedExtrasSessionId = dispatch.SessionId;
        }

        foreach (Snet2Tlv tlv in dispatch.Payloads)
        {
            switch ((Snet2Tag)tlv.Tag)
            {
                case Snet2Tag.NodeMovement:
                    if (Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv))
                        await RelaySnet2MovementAsync(udp, sink, peer, dispatch.SenderKey, mv, nowMs, ct);
                    break;
                case Snet2Tag.NodeVehicleDamage:
                    if (Snet2NodeCodecs.TryDecodeVehicleDamage(tlv.Payload, out Snet2VehicleDamageNode vd))
                        await RelaySnet2VehicleDamageAsync(udp, sink, peer, vd, nowMs, ct);
                    break;
                case Snet2Tag.NodeAppearance:
                    if (Snet2NodeCodecs.TryDecodeAppearance(tlv.Payload, out Snet2AppearanceNode ap))
                        await RelaySnet2AppearanceAsync(udp, sink, peer, ap, nowMs, ct);
                    break;
                case Snet2Tag.BucketAssign:
                    if (Snet2NodeCodecs.TryDecodeBucketAssign(tlv.Payload, out Snet2BucketAssign ba))
                        SetPlayerRoutingBucket(peer.PlayerId, ba.BucketId, ba.WeatherOverride, ba.HourOverride, ba.MinuteOverride);
                    break;
                case Snet2Tag.EntitySpawnReq:
                    if (IsEntityRegistrySession(peer) &&
                        Snet2EntityCodecs.TryDecodeEntitySpawnReq(tlv.Payload, out Snet2EntitySpawnReq er))
                        HandleEntitySpawnReq(peer, er, nowMs);
                    break;
                case Snet2Tag.EntitySnapshot:
                    if (IsEntityRegistrySession(peer) &&
                        Snet2EntityCodecs.TryDecodeEntitySnapshot(tlv.Payload, out Snet2EntitySnapshot es))
                        HandleEntitySnapshot(peer, es, nowMs);
                    break;
                case Snet2Tag.OwnerClaimReq:
                    if (IsEntityRegistrySession(peer) &&
                        Snet2EntityCodecs.TryDecodeOwnerClaimReq(tlv.Payload, out Snet2OwnerClaimReq oc))
                        HandleOwnerClaim(peer, oc, nowMs);
                    break;
                case Snet2Tag.VehicleOwnership:
                    // Reserved legacy authority. EntityRegistryV1 sessions must use
                    // ENTITY_CREATE/ENTITY_SNAPSHOT and OWNER_CLAIM_REQ instead.
                    break;
                case Snet2Tag.VoiceOpusFrame:
                    if (Snet2NodeCodecs.TryDecodeVoiceFrame(tlv.Payload, out Snet2VoiceFrame vf))
                        await RelaySnet2VoiceAsync(udp, sink, peer, vf, nowMs, ct);
                    break;
                case Snet2Tag.LegacyTextTunnel:
                    if (tlv.Payload.Length > 0)
                        await HandleLegacyTextTunnelAsync(udp, dispatch.SenderKey, remote, tlv.Payload, ct);
                    break;
            }
        }
    }

    private async Task RelaySnet2MovementAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, string senderKey, Snet2MovementNode mv, long nowMs, CancellationToken ct)
    {
        mv = mv with { PlayerId = sender.PlayerId, BucketId = sender.BucketId };
        sender.X = mv.X; sender.Y = mv.Y; sender.Z = mv.Z;
        sender.HasPos = true;
        sender.Seat = mv.Seat;
        sender.VehicleNetId = mv.VehNetId;
        HandlePeerSeatChange(sender, mv.Seat >= 0 ? mv.VehNetId : 0, mv.Seat, nowMs);
        RecordSnet2MovementSecurity(sender, mv);
        _worldSync?.UpsertEntityState(mv.PlayerId, mv.X, mv.Y, mv.Z, mv.HeadingRad, $"{mv.VehModel:x}", 0, mv.Seat, mv.VehNetId);
        _snet2?.Nodes.UpsertMovement(mv);

        double spd = Math.Sqrt(mv.VelX * mv.VelX + mv.VelY * mv.VelY + mv.VelZ * mv.VelZ);
        if (mv.Seat == 0 && mv.VehNetId != 0 && _snet2 is not null &&
            !_snet2.Nodes.ShouldEmitVehicleUpdate(
                mv.VehNetId, mv.X, mv.Y, mv.Z, spd, mv.HeadingRad, mv.VehFlags,
                mv.CombatFlags, mv.WeaponHash, mv.Health, mv.Armour,
                force: mv.Seat >= 0))
        {
            return;
        }

        byte[] encoded = Snet2NodeCodecs.EncodeMovement(mv);
        var tlvList = new[] { new Snet2Tlv((byte)Snet2Tag.NodeMovement, encoded) };
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        DateTimeOffset now = DateTimeOffset.UtcNow;

        if (_snet2 is not null)
        {
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (string.Equals(target.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase)) continue;
                if (target.BucketId != sender.BucketId) continue;
                if (scope > 0 && _peers.TryGetValue(target.EndPoint.ToString(), out PeerEntry? tp) &&
                    tp.HasPos && DistanceSq(sender, tp) > scope * scope)
                {
                    if (tp.LastFarSyncSent.TryGetValue(senderKey, out DateTimeOffset last) && (now - last).TotalSeconds < 2.0) continue;
                    tp.LastFarSyncSent[senderKey] = now;
                }
                _snet2.SendToSession(target, sink, tlvList, nowMs, critical: false);
            }
        }

        string textWire = BuildLegacySyncFromMovement(mv);
        byte[] textBytes = Encoding.UTF8.GetBytes(textWire);
        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey || kv.Value.IsSnet2 || kv.Value.BucketId != sender.BucketId) continue;
            await SendPacketSafeAsync(udp, kv.Value.EndPoint, textBytes, ct);
        }
    }

    private async Task RelaySnet2VehicleDamageAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, Snet2VehicleDamageNode vd, long nowMs, CancellationToken ct)
    {
        if (!ValidateSnet2VehicleDamage(sender, vd))
            return;
        RecordSnet2VehicleDamageTelemetry(sender.PlayerId, vd);
        _snet2?.Nodes.UpsertVehicleDamage(vd);
        byte[] enc = Snet2NodeCodecs.EncodeVehicleDamage(vd);
        if (_snet2 is not null)
        {
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (string.Equals(target.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase) || target.BucketId != sender.BucketId) continue;
                _snet2.SendToSession(target, sink, [new Snet2Tlv((byte)Snet2Tag.NodeVehicleDamage, enc)], nowMs, critical: false);
            }
        }
        string legacy = string.Create(CultureInfo.InvariantCulture,
            $"VEHDMG:{sender.PlayerId}|0x{vd.VehNetId:x8}|{vd.EngineHp}|{vd.BodyHp}|{vd.TyreMask}|{vd.DoorMask}|{vd.WindowMask}");
        byte[] raw = Encoding.UTF8.GetBytes(legacy);
        foreach (var kv in _peers)
        {
            if (!kv.Value.IsSnet2 && kv.Value.BucketId == sender.BucketId && !string.Equals(kv.Value.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase))
                await SendPacketSafeAsync(udp, kv.Value.EndPoint, raw, ct);
        }
    }

    private async Task RelaySnet2AppearanceAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, Snet2AppearanceNode ap, long nowMs, CancellationToken ct)
    {
        ap = ap with { PlayerId = sender.PlayerId };
        _snet2?.Nodes.UpsertAppearance(ap);
        byte[] enc = Snet2NodeCodecs.EncodeAppearance(ap);
        if (_snet2 is not null)
        {
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (string.Equals(target.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase) || target.BucketId != sender.BucketId) continue;
                _snet2.SendReliableToSession(target, sink, (byte)Snet2Tag.NodeAppearance, enc, nowMs);
            }
        }
        if (ap.OutfitItems.Length == 0)
            return;

        string csv = string.Join(',', ap.OutfitItems.Select(x => $"0x{x:x}"));
        string textPkt = $"OUTFIT:{ap.PlayerId}|{csv}";
        byte[] raw = Encoding.UTF8.GetBytes(textPkt);
        _cachedOutfits[ap.PlayerId] = raw;
        foreach (var kv in _peers)
        {
            if (!kv.Value.IsSnet2 && kv.Value.BucketId == sender.BucketId && !string.Equals(kv.Value.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase))
                await SendPacketSafeAsync(udp, kv.Value.EndPoint, raw, ct);
        }
    }

    private async Task HandleLegacyTextTunnelAsync(UdpClient udp, string senderKey, IPEndPoint remote, byte[] textBytes, CancellationToken ct)
    {
        if (IsControlPacket(textBytes, out string kind, out string payload))
        {
            bool legacyAmbient = kind is "AMB_VEH" or "AMB_PED" or "AMB_HIT" or "AMB_CLAIM" or "VEHDMG";
            if (legacyAmbient && _peers.TryGetValue(senderKey, out PeerEntry? sender) &&
                IsEntityRegistrySession(sender))
                return;
            await DispatchControlPacketAsync(udp, senderKey, remote, kind, payload, textBytes, ct);
        }
        else
            await ForwardToOtherPeersAsync(udp, senderKey, textBytes, ct);
    }

    private Task DeliverPeerDatagramAsync(UdpClient udp, PeerEntry target, byte[] plainTextDatagram, CancellationToken ct, bool reliable = false)
    {
        if (target.IsSnet2 && _snet2 is not null &&
            _snet2.TryGetSessionByPlayerId(target.PlayerId, out Snet2ServerSession? sess) && sess is not null)
        {
            var sink = new UdpSnet2Sink(udp, this);
            long nowMs = Environment.TickCount64;
            if (reliable)
                _snet2.SendReliableToSession(sess, sink, (byte)Snet2Tag.LegacyTextTunnel, plainTextDatagram, nowMs);
            else
                _snet2.SendToSession(sess, sink, [new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, plainTextDatagram)], nowMs, critical: false);
            return Task.CompletedTask;
        }
        return SendPacketSafeAsync(udp, target.EndPoint, plainTextDatagram, ct);
    }

    private static string BuildLegacySyncFromMovement(Snet2MovementNode m)
    {
        string name = string.IsNullOrWhiteSpace(m.DisplayName) ? m.PlayerId : m.DisplayName;
        float rp = m.HasRot3 ? m.RotPitch : 0f;
        float rr = m.HasRot3 ? m.RotRoll : 0f;
        float ry = m.HasRot3 ? m.RotYaw : 0f;
        float ax = m.HasAimTarget ? m.AimX : 0f;
        float ay = m.HasAimTarget ? m.AimY : 0f;
        float az = m.HasAimTarget ? m.AimZ : 0f;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"SYNC:{m.PlayerId}|{m.X:0.00}|{m.Y:0.00}|{m.Z:0.00}|{m.HeadingRad:0.000}|{m.VehModel:x}|{m.PedModel:x}|{name}|{m.WantedLevel}|0|{m.VelX:0.000}|{m.VelY:0.000}|{m.VelZ:0.000}|{m.QuatW:0.00000}|{m.QuatX:0.00000}|{m.QuatY:0.00000}|{m.QuatZ:0.00000}|{m.Seat}|0x{m.VehNetId:x8}|0x{m.WeaponHash:x8}|{m.Health}|{rp:0.00}|{rr:0.00}|{ry:0.00}|{m.CombatFlags}|{m.Armour}|{m.VehSteer:0.000}|{m.VehFwdSpeed:0.00}|{m.VehFlags}|{ax:0.0}|{ay:0.0}|{az:0.0}");
    }

    private async Task MaintenancePumpSnet2Async(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(50, ct); }
            catch (OperationCanceledException) { break; }
            if (_udp is null || _snet2 is null) continue;
            _snet2.PumpMaintenance(new UdpSnet2Sink(_udp, this), Environment.TickCount64);
        }
    }
}
