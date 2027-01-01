using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>The full synchronization inside the relay. While it is off nothing of this is sent.</summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly object _liveGate = new();
    private readonly PlayerSlots _slots = new();
    private LiveHub? _live;
    private uint _liveGeneration = (uint)Random.Shared.Next(1, int.MaxValue);

    public bool FullSync => _live is not null;
    public LiveParts FullSyncOff { get; private set; }
    public string FormatLive() => _live is not { } hub ? "" : FullSyncOff == LiveParts.None ? hub.Format() : $"without={FullSyncOff} {hub.Format()}";

    public LiveVehicleAct? VehicleStateOf(uint netId) => _live?.StateOf(netId);

    /// <summary>Takes effect at once, also with players inside.</summary>
    /// <param name="off">Parts that stay switched off.</param>
    public void SetFullSync(bool on, LiveParts off = LiveParts.None)
    {
        lock (_liveGate)
        {
            if (on == (_live is not null) && (!on || off == FullSyncOff)) return;
            FullSyncOff = off;
            _live = on ? new LiveHub(_entities) { Slots = _slots, Off = off } : null;
            _liveGeneration++;
            _entities.AcceptPursuit = on;
            _entities.ClearsJams = on && !off.HasFlag(LiveParts.Jams);
            foreach (PeerEntry peer in _peers.Values) if (peer.IsSnet2) OfferLive(peer, alsoOff: true);
        }
    }

    /// <summary>With the option off a client that connects is told nothing.</summary>
    private void OfferLive(PeerEntry peer, bool alsoOff = false)
    {
        lock (_liveGate)
        {
            if (_live is null && !alsoOff) return;
            _live?.RemovePeer(peer.PlayerId);
            if (_snet2 is null || _udp is null || !_snet2.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? sess) || sess is null) return;
            _snet2.SendReliableToSession(sess, new UdpSnet2Sink(_udp, this), (byte)Snet2Tag.LiveHello,
                Snet2LiveWire.Encode(new LiveHello(_live is not null, _liveGeneration, FullSyncOff)), Environment.TickCount64);
        }
    }

    private void HandleLiveMessage(PeerEntry peer, Snet2Tlv tlv)
    {
        if (_live is not { } hub) return;
        if ((Snet2Tag)tlv.Tag == Snet2Tag.LiveHello)
        {
            if (!Snet2LiveWire.TryDecode(tlv.Payload, out LiveHello answer) || !answer.On || answer.Generation != _liveGeneration) return;
            Snet2Caps caps = _snet2 is { } transport && transport.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? sess) && sess is not null ? sess.NegotiatedCaps : Snet2Caps.None;
            hub.Listen(peer.PlayerId, caps.HasFlag(Snet2Caps.Posture), caps.HasFlag(Snet2Caps.NpcPosture));
            TrackLivePeer(peer);
            return;
        }
        // What it does with its body is of somebody who is not there. The vehicles and the people that its game moves are of everybody.
        if ((Snet2Tag)tlv.Tag is Snet2Tag.PlayerAct or Snet2Tag.Posture or Snet2Tag.WorldEvent or Snet2Tag.NpcHit && IsHidden(peer.PlayerId)) return;
        RunLive(now => hub.Handle(peer.PlayerId, tlv, now));
    }

    private void RunLive(Func<long, EntityOutboundBatch> action)
    {
        long nowMs = Environment.TickCount64;
        lock (_entityGate)  // what is said of an entity must not overtake its creation
        {
            EntityOutboundBatch batch = action(nowMs);
            if (!batch.IsEmpty && _snet2 is { } transport && _udp is { } udp)
                EntityMessagePump.Send(transport, new UdpSnet2Sink(udp, this), batch, nowMs, _batching ? _pacer : null);
        }
    }

    private void TrackLivePeer(PeerEntry peer)
    {
        if (peer.HasPos && _live is { } hub) hub.UpdatePeer(peer.PlayerId, peer.BucketId, peer.X, peer.Y, peer.Z);
    }

    private void PumpLive()
    {
        if (_live is not { } hub) return;
        hub.ScopeOverride = _worldSync?.ScopeRadiusMeters;
        RunLive(hub.Tick);
    }

    private void ForgetLivePeer(string playerId)
    {
        _live?.RemovePeer(playerId);
        _slots.Forget(playerId);
    }
}
