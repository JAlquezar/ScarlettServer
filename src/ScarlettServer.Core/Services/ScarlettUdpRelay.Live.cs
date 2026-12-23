using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>The full synchronization inside the relay. While it is off nothing of this is sent.</summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly object _liveGate = new();
    private LiveHub? _live;
    private uint _liveGeneration = (uint)Random.Shared.Next(1, int.MaxValue);

    public bool FullSync => _live is not null;
    public string FormatLive() => _live?.Format() ?? "";

    /// <summary>Takes effect at once, also with players inside.</summary>
    public void SetFullSync(bool on)
    {
        lock (_liveGate)
        {
            if (on == (_live is not null)) return;
            _live = on ? new LiveHub(_entities) : null;
            _liveGeneration++;
            _entities.AcceptPursuit = on;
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
                Snet2LiveWire.Encode(new LiveHello(_live is not null, _liveGeneration)), Environment.TickCount64);
        }
    }

    private void HandleLiveMessage(PeerEntry peer, Snet2Tlv tlv)
    {
        if (_live is not { } hub) return;
        if ((Snet2Tag)tlv.Tag == Snet2Tag.LiveHello)
        {
            if (!Snet2LiveWire.TryDecode(tlv.Payload, out LiveHello answer) || !answer.On || answer.Generation != _liveGeneration) return;
            hub.Listen(peer.PlayerId);
            TrackLivePeer(peer);
            return;
        }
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

    private void ForgetLivePeer(string playerId) => _live?.RemovePeer(playerId);
}
