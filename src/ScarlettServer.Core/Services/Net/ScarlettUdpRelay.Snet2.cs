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
            if (owner.IsCut(remote)) return;
            try
            {
                _ = owner.By(udp, remote).SendAsync(datagram, remote);
                Interlocked.Increment(ref owner._packetsForwarded);
            }
            catch { /* Ignore transient UDP send error */ }
        }
    }

    private Snet2ServerTransport? _snet2;

    public Snet2ServerTransport? Snet2Transport => _snet2;

    private void InitSnet2(string baseDir)
    {
        string keyPath = Path.Combine(baseDir, "data", HubIntegrationService.KeyFile);
        _snet2 = new Snet2ServerTransport(keyPath) { Authority = _authority, InitialBucket = BaseBucketOf, EntityTraffic = _entities.Mode != EntityAuthorityMode.Off, PreferredCipher = _cipher };
    }

    private void ShutdownSnet2() => _snet2 = null;

    public string FormatSnet2Stats()
    {
        if (_snet2 is null) return "SNET2: not active";
        Snet2NodeStore n = _snet2.Nodes;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"SNET2: sessions={_snet2.ActiveSessionCount} handshakes={Interlocked.Read(ref _snet2.HandshakesCompleted)} aeadFail={Interlocked.Read(ref _snet2.AeadDecryptFailures)} replayDrop={Interlocked.Read(ref _snet2.ReplayRejected)} cookieDrop={Interlocked.Read(ref _snet2.CookiesRejected)} sessionDrop={Interlocked.Read(ref _snet2.SessionsRejected)} limitDrop={PacketsDroppedByLimits} parkedSkip={n.ParkedThrottleSkips} egressDrop={n.EgressDrops} cipher={CipherOption.Normalize(_cipher == Snet2Cipher.AesGcm ? CipherOption.Aes : "")} aesReady={_snet2.GetAllSessions().Count(s => s.Cipher.HasAes)} {FormatDelivery()}");
    }

    public bool SetPlayerRoutingBucket(string playerId, int bucketId, string weather = "", short hour = -1, short minute = -1)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return false;
        string cleanId = playerId.Trim();
        if (bucketId == 0) _baseBuckets.TryRemove(cleanId, out _);
        else _baseBuckets[cleanId] = bucketId;
        ApplyBucket(cleanId, bucketId, weather, hour, minute);
        return true;
    }

    /// <summary>
    /// A client can only ask to leave the shared world (character studio) or to come back.
    /// The server picks the private bucket and remembers where the player belongs.
    /// </summary>
    private void HandleBucketRequest(PeerEntry peer, uint sessionId, bool wantsPrivate)
    {
        if (!ConsumeWindowQuota(ref peer.BucketWindowStartUtc, ref peer.BucketRequestsInWindow, DateTimeOffset.UtcNow, 4)) return;
        ApplyBucket(peer.PlayerId, wantsPrivate ? 0x40000000 | (int)(sessionId & 0x3FFFFFFF) : BaseBucketOf(peer.PlayerId));
    }

    private void ApplyBucket(string cleanId, int bucketId, string weather = "", short hour = -1, short minute = -1)
    {
        var assign = new Snet2BucketAssign(bucketId, weather ?? "", hour, minute);

        foreach (var kv in _peers)
        {
            if (string.Equals(kv.Value.PlayerId, cleanId, StringComparison.OrdinalIgnoreCase)) kv.Value.BucketId = bucketId;
        }
        _entities.MovePeer(cleanId, bucketId);
        _moved[cleanId] = Environment.TickCount64;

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
    }

    private async Task HandleSnet2DatagramAsync(UdpClient udp, IPEndPoint remote, byte[] raw, CancellationToken ct)
    {
        if (_snet2 is null) return;
        var sink = new UdpSnet2Sink(udp, this);
        long nowMs = Environment.TickCount64;
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;

        if (!_snet2.TryHandlePacket(remote, raw, sink, nowMs, nowUtc, out Snet2InboundDispatch? dispatch) || dispatch is null)
            return;

        PeerEntry peer = _peers.GetOrAdd(dispatch.SenderKey, _ => new PeerEntry { Key = dispatch.SenderKey, EndPoint = remote });
        if (!_snet2.TryGetSessionByPlayerId(dispatch.PlayerId, out Snet2ServerSession? own) || own?.SessionId != dispatch.SessionId)
        {
            // Put out while this was being read. Without a session nobody comes back in; whoever put them out takes the entry that was there.
            if (peer.CachedExtrasSessionId == 0) _peers.TryRemove(KeyValuePair.Create(dispatch.SenderKey, peer));
            return;
        }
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
            peer.DisplayName = _authority is not null && _authority.TryFindByToken(own.SessionToken, out Snet2SessionGrant? grant)
                ? grant.Username : peer.PlayerId;
            await SendCachedExtrasToSnet2PeerAsync(udp, peer, ct);
            peer.CachedExtrasSessionId = dispatch.SessionId;
            _pacer.Forget(peer.PlayerId);
            ForgetSaving(peer.PlayerId, left: false);
            ResetEntityPeer(peer.PlayerId);
            OfferScripts(peer);
            OfferLive(peer);
        }

        foreach (Snet2Tlv tlv in dispatch.Payloads)
        {
            HearForRoute(peer.PlayerId, tlv, nowMs);
            switch ((Snet2Tag)tlv.Tag)
            {
                case Snet2Tag.Goodbye:
                    DisconnectPlayer(peer.PlayerId, "left the server");
                    return;
                case Snet2Tag.NodeMovement:
                    if (Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv))
                        await RelaySnet2MovementAsync(udp, sink, peer, mv, nowMs, ct);
                    break;
                case Snet2Tag.NodeVehicleDamage:
                    if (ConsumeWindowQuota(ref peer.VehDmgWindowStartUtc, ref peer.VehDmgInWindow, nowUtc, 60)
                        && Snet2NodeCodecs.TryDecodeVehicleDamage(tlv.Payload, out Snet2VehicleDamageNode vd))
                        await RelaySnet2VehicleDamageAsync(udp, sink, peer, vd, nowMs, ct);
                    break;
                case Snet2Tag.NodeAppearance:
                    if (ConsumeWindowQuota(ref peer.LookWindowStartUtc, ref peer.LooksInWindow, nowUtc, 30)
                        && Snet2NodeCodecs.TryDecodeAppearance(tlv.Payload, out Snet2AppearanceNode ap) && ap.OutfitItems.Length <= 200)
                        await RelaySnet2AppearanceAsync(udp, peer, ap, ct);
                    break;
                case Snet2Tag.BucketAssign:
                    if (Snet2NodeCodecs.TryDecodeBucketAssign(tlv.Payload, out Snet2BucketAssign ba))
                        HandleBucketRequest(peer, dispatch.SessionId, ba.BucketId != 0);
                    break;
                case Snet2Tag.VoiceOpusFrame:
                    if (Snet2NodeCodecs.TryDecodeVoiceFrame(tlv.Payload, out Snet2VoiceFrame vf))
                        await RelaySnet2VoiceAsync(udp, sink, peer, vf, nowMs, ct);
                    break;
                case Snet2Tag.LegacyTextTunnel:
                    await DispatchPeerTextAsync(udp, peer, tlv.Payload, ct);
                    break;
                case >= Snet2Tag.EntitySpawnReq and <= Snet2Tag.EntityDamage:
                    HandleEntityMessage(peer, tlv);
                    break;
                case Snet2Tag.ScriptHello or Snet2Tag.ScriptPart:
                    HandleScriptMessage(peer, tlv);
                    break;
                case Snet2Tag.LinkReport:
                    if (LinkReport.TryDecode(tlv.Payload, out LinkReport link)) HearLink(peer, link, nowMs);
                    break;
                case (>= Snet2Tag.LiveHello and <= Snet2Tag.ObjectMove) or Snet2Tag.Posture or Snet2Tag.NpcPosture:
                    HandleLiveMessage(peer, tlv);
                    break;
            }
        }
    }

    private async Task RelaySnet2MovementAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, Snet2MovementNode mv, long nowMs, CancellationToken ct)
    {
        if (!IsSanePosition(mv.X, mv.Y, mv.Z)) return;
        int seenIn = SeenIn(sender);
        mv = mv with { PlayerId = sender.PlayerId, DisplayName = sender.DisplayName, BucketId = seenIn };
        sender.X = mv.X; sender.Y = mv.Y; sender.Z = mv.Z; sender.Heading = mv.HeadingRad;
        sender.Armour = mv.Armour; sender.WeaponHash = mv.WeaponHash;
        sender.HasPos = true;
        sender.Seat = mv.Seat;
        sender.VehicleNetId = mv.VehNetId;
        bool otherStars = sender.WantedLevel != mv.WantedLevel;
        sender.WantedLevel = mv.WantedLevel;
        if (otherStars) _scripts?.StarsSeen(sender.PlayerId, mv.WantedLevel);
        RecordSnet2MovementSecurity(sender, mv);
        ObserveLife(sender, mv.Health);
        TrackEntityPeer(sender, mv.Sequence);
        _worldSync?.UpsertEntityState(mv.PlayerId, mv.X, mv.Y, mv.Z, mv.HeadingRad, $"{mv.VehModel:x}", 0, mv.Seat, mv.VehNetId);
        _snet2?.Nodes.UpsertMovement(mv);

        double spd = Math.Sqrt(mv.VelX * mv.VelX + mv.VelY * mv.VelY + mv.VelZ * mv.VelZ);
        if (mv.Seat == 0 && mv.VehNetId != 0 && _snet2 is not null &&
            !_snet2.Nodes.ShouldEmitVehicleUpdate(
                mv.VehNetId, mv.X, mv.Y, mv.Z, spd, mv.HeadingRad, mv.VehFlags,
                mv.CombatFlags, mv.WeaponHash, mv.Health, mv.Armour))
        {
            return;
        }

        byte[] encoded = Snet2NodeCodecs.EncodeMovement(mv);
        if (_batching)
            OfferMove(sender, mv, encoded);
        else if (_snet2 is not null)
        {
            var tlvList = new[] { new Snet2Tlv((byte)Snet2Tag.NodeMovement, encoded) };
            double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (string.Equals(target.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase)) continue;
                if (target.BucketId != seenIn) continue;
                if (scope > 0 && _peers.TryGetValue(target.PeerKey, out PeerEntry? tp) && IsFar(sender, tp, scope * scope))
                {
                    if (tp.LastFarSyncSent.TryGetValue(sender.Key, out DateTimeOffset last) && (now - last).TotalSeconds < 2.0) continue;
                    tp.LastFarSyncSent[sender.Key] = now;
                }
                _snet2.SendToSession(target, sink, tlvList, nowMs, critical: false);
            }
        }

        if (!AllowLegacyText) return;
        byte[] textBytes = Encoding.UTF8.GetBytes(BuildLegacySyncFromMovement(mv));
        foreach (var kv in _peers)
        {
            if (kv.Key == sender.Key || kv.Value.IsSnet2 || kv.Value.BucketId != seenIn) continue;
            await SendPacketSafeAsync(udp, kv.Value.EndPoint, textBytes, ct);
        }
    }

    private async Task RelaySnet2VehicleDamageAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, Snet2VehicleDamageNode vd, long nowMs, CancellationToken ct)
    {
        if (!ValidateSnet2VehicleDamage(sender, vd))
            return;
        RecordSnet2VehicleDamageTelemetry(sender.PlayerId, vd);
        byte[] enc = Snet2NodeCodecs.EncodeVehicleDamage(vd);
        bool saving = _saving && _batching;
        sender.DentedNetId = vd.VehNetId;
        _dents.Say(sender.PlayerId, enc);
        if (_snet2 is not null)
        {
            foreach (Snet2ServerSession target in _snet2.GetAllSessions())
            {
                if (string.Equals(target.PlayerId, sender.PlayerId, StringComparison.OrdinalIgnoreCase) || target.BucketId != sender.BucketId) continue;
                if (saving && _peers.TryGetValue(target.PeerKey, out PeerEntry? tp) && !IsNear(sender, tp)) continue;  // it is told when it comes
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
        UdpClient udp, PeerEntry sender, Snet2AppearanceNode ap, CancellationToken ct)
    {
        ap = ap with { PlayerId = sender.PlayerId };
        _snet2?.Nodes.UpsertAppearance(ap);
        byte[] enc = Snet2NodeCodecs.EncodeAppearance(ap);
        _looks.Say(ap.PlayerId, enc);
        _nextLooksMs = 0;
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
        // An encrypted player without a live session gets nothing: never fall back to plain text.
        return target.IsSnet2 ? Task.CompletedTask : SendPacketSafeAsync(udp, target.EndPoint, plainTextDatagram, ct);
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
            if (_udp is not { } udp || _snet2 is null) continue;
            try
            {
                PumpEntities();
                PumpLive();
                PumpPartings(Environment.TickCount64);
                PumpLooks(Environment.TickCount64);
                _snet2?.PumpMaintenance(new UdpSnet2Sink(udp, this), Environment.TickCount64);
            }
            catch (Exception ex) { LogLoopError(ex, ct); }
        }
    }
}
