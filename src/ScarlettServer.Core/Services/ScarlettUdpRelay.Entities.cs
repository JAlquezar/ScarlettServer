using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Connects the entity registry with the players of the relay.</summary>
public sealed partial class ScarlettUdpRelay
{
    /// <summary>Calculating and queueing are one step: a later decision must never reach a client before an earlier one.</summary>
    private readonly object _entityGate = new();
    private readonly EntityRegistry _entities = new(generationSeed: (uint)Random.Shared.Next(1, int.MaxValue));

    public EntityRegistry Entities => _entities;

    /// <summary>Takes effect at once, also with players inside.</summary>
    public void SetEntityAuthority(EntityAuthorityMode mode)
    {
        if (_entities.Mode == mode) return;
        if (_snet2 is { } transport) transport.EntityTraffic = mode != EntityAuthorityMode.Off;
        _entities.Log ??= text => Line?.Invoke($"[entity] {text}");
        RunEntities(_ => _entities.SetMode(mode));
    }

    /// <summary>The rates in use. They change at once, also with players inside.</summary>
    public SyncRates Rates { get; private set; } = SyncRates.Normal;

    public void SetRates(SyncRates rates)
    {
        if (Rates == rates.Valid) return;
        Rates = rates.Valid;
        _pacer.SetPace(Rates.Load);
        RunEntities(_ => _entities.SetRates(Rates));
        Line?.Invoke($"[entity] rates: {Rates}");
    }

    private void RunEntities(Func<long, EntityOutboundBatch> action)
    {
        long nowMs = Environment.TickCount64;
        lock (_entityGate)
        {
            EntityOutboundBatch batch = action(nowMs);
            if (!batch.IsEmpty && _snet2 is { } transport && _udp is { } udp)
                EntityMessagePump.Send(transport, new UdpSnet2Sink(udp, this), batch, nowMs, _batching ? _pacer : null);
        }
    }

    private void TrackEntityPeer(PeerEntry peer, uint sequence = 0)
    {
        if (!peer.HasPos || string.IsNullOrWhiteSpace(peer.PlayerId)) return;
        Snet2ServerSession? sess = null;
        bool offer = peer.IsSnet2 && _snet2 is not null && _snet2.TryGetSessionByPlayerId(peer.PlayerId, out sess) && sess is not null;
        bool capable = offer && sess!.NegotiatedCaps.HasFlag(Snet2Caps.EntityAuthority);
        RunEntities(now => _entities.UpdatePeer(new EntityPeerUpdate(
            peer.PlayerId, peer.BucketId, peer.X, peer.Y, peer.Z, peer.Seat, peer.VehicleNetId, capable,
            BotSimulatorService.IsBotId(peer.PlayerId), offer, sequence, peer.WantedLevel), now));
        TrackLivePeer(peer);
    }

    private void ForgetEntityPeer(string playerId) => RunEntities(now => _entities.RemovePeer(playerId, now));

    private void ResetEntityPeer(string playerId) => RunEntities(_ => _entities.ResetPeer(playerId));

    private void HandleEntityMessage(PeerEntry peer, Snet2Tlv tlv)
    {
        if (_entities.Mode == EntityAuthorityMode.Off) return;
        RunEntities(now => EntityMessagePump.Handle(_entities, peer.PlayerId, tlv, now) ?? new EntityOutboundBatch());
    }

    private void PumpEntities()
    {
        if (_entities.Mode == EntityAuthorityMode.Off) return;
        _entities.PvpAllowed = _worldSync?.IsPvpAllowed ?? true;
        _entities.MayHurt = Pvp is { } pvp ? pvp.MayHurt : null;
        _entities.SetScopeRadius(_worldSync?.ScopeRadiusMeters ?? 0);
        RunEntities(_entities.Tick);
    }

    /// <summary>What the registry already covers must not travel through the previous system too.</summary>
    private bool ReplacedByRegistry(string ambientKind) => ambientKind switch
    {
        "AMB_VEH" => _entities.Mode >= EntityAuthorityMode.Traffic,
        "AMB_PED" or "AMB_HIT" or "AMB_CLAIM" => _entities.Mode == EntityAuthorityMode.All,
        _ => false,
    };
}
