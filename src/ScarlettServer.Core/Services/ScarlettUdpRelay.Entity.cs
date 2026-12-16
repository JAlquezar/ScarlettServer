using System.Net.Sockets;
using System.Collections.Concurrent;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private bool IsEntityRegistrySession(PeerEntry peer)
    {
        if (_snet2 is null || string.IsNullOrWhiteSpace(peer.PlayerId)) return false;
        return _snet2.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? session) &&
               session is not null &&
               session.NegotiatedCaps.HasFlag(Snet2Caps.EntityRegistryV1);
    }

    private readonly ConcurrentQueue<string> _entityLogLines = new();

    private EntityPeerSample PeerSample(PeerEntry peer, bool capable, double latencyMs = 0.0) => new(
        peer.PlayerId, peer.BucketId, peer.X, peer.Y, peer.Z, capable, latencyMs);

    private List<EntityPeerSample> BuildEntityPeerSamples()
    {
        var samples = new List<EntityPeerSample>(_peers.Count);
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
        foreach (PeerEntry peer in _peers.Values)
        {
            if (!peer.HasPos || string.IsNullOrWhiteSpace(peer.PlayerId)) continue;
            if ((nowUtc - peer.LastSeenUtc).TotalSeconds > AreaHostCoordinator.PeerStaleSeconds) continue;
            double latencyMs = 0.0;
            if (_snet2 is not null &&
                _snet2.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? session) &&
                session is not null)
                latencyMs = session.Lane0.SrttMs;
            samples.Add(PeerSample(peer, IsEntityRegistrySession(peer), latencyMs));
        }
        return samples;
    }

    private async Task EntityLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(100, ct); }
            catch (OperationCanceledException) { break; }
            if (_udp is null || _snet2 is null || _entityRegistry is null) continue;
            var samples = BuildEntityPeerSamples();
            EntityOutboundBatch batch = _entityRegistry.Tick(samples, Environment.TickCount64);
            DispatchEntityBatch(batch);
            while (_entityLogLines.TryDequeue(out string? line))
                Line?.Invoke(line);
        }
    }

    private void DispatchEntityBatch(EntityOutboundBatch? batch)
    {
        if (batch is null || batch.IsEmpty || _udp is null || _snet2 is null) return;
        long nowMs = Environment.TickCount64;
        var sink = new UdpSnet2Sink(_udp, this);
        foreach (EntityOutboundMessage message in batch.Messages)
        {
            if (!_snet2.TryGetSessionByPlayerId(message.PlayerId, out Snet2ServerSession? session) ||
                session is null || !session.NegotiatedCaps.HasFlag(Snet2Caps.EntityRegistryV1))
                continue;
            var tlv = new Snet2Tlv(message.Tag, message.Payload);
            if (message.Reliable)
                _snet2.SendReliableToSession(session, sink, message.Tag, message.Payload, nowMs);
            else
                _snet2.SendToSession(session, sink, [tlv], nowMs, critical: false);
        }
    }

    private void HandleEntitySpawnReq(
        PeerEntry sender, Snet2EntitySpawnReq request, long nowMs)
    {
        if (_entityRegistry is null || !IsEntityRegistrySession(sender)) return;
        bool isHost = _worldSync?.SharedAmbient != false &&
                      _areaHost.TryGetAssignment(sender.PlayerId, out AreaHostAssignment assignment) &&
                      assignment.IsHost;
        EntityOutboundBatch batch = _entityRegistry.HandleSpawnRequest(
            PeerSample(sender, true), request, isHost, nowMs);
        DispatchEntityBatch(batch);
    }

    private void HandleEntitySnapshot(PeerEntry sender, Snet2EntitySnapshot snapshot, long nowMs)
    {
        if (_entityRegistry is null || !IsEntityRegistrySession(sender)) return;
        DispatchEntityBatch(_entityRegistry.HandleSnapshot(sender.PlayerId, snapshot, nowMs));
    }

    private void HandleOwnerClaim(PeerEntry sender, Snet2OwnerClaimReq claim, long nowMs)
    {
        if (_entityRegistry is null || !IsEntityRegistrySession(sender)) return;
        DispatchEntityBatch(_entityRegistry.HandleOwnerClaim(PeerSample(sender, true), claim, nowMs));
    }

    private void HandlePeerSeatChange(PeerEntry sender, uint netId, int seat, long nowMs)
    {
        if (_entityRegistry is null || !IsEntityRegistrySession(sender)) return;
        DispatchEntityBatch(_entityRegistry.UpdatePeerSeat(sender.PlayerId, netId, seat, nowMs));
    }
}
