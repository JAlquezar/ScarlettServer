namespace ScarlettServer.Services.Net;

/// <summary>Joins the registry with the SNET2 transport. The relay and the simulator use the same code.</summary>
public static class EntityMessagePump
{
    /// <summary>Returns null when the message does not belong to the registry.</summary>
    public static EntityOutboundBatch? Handle(EntityRegistry registry, string playerId, Snet2Tlv tlv, long nowMs)
    {
        switch ((Snet2Tag)tlv.Tag)
        {
            case Snet2Tag.EntitySnapshot:
                return Snet2EntityCodecs.TryDecodeEntitySnapshot(tlv.Payload, out Snet2EntitySnapshot pose)
                    ? registry.HandleSnapshot(playerId, pose, nowMs) : new EntityOutboundBatch();
            case Snet2Tag.EntitySpawnReq:
                return Snet2EntityCodecs.TryDecodeEntitySpawnReq(tlv.Payload, out Snet2EntitySpawnReq spawn)
                    ? registry.HandleSpawn(playerId, spawn, nowMs) : new EntityOutboundBatch();
            case Snet2Tag.OwnerClaimReq:
                return Snet2EntityCodecs.TryDecodeOwnerClaimReq(tlv.Payload, out Snet2OwnerClaimReq claim)
                    ? registry.HandleClaim(playerId, claim, nowMs) : new EntityOutboundBatch();
            case Snet2Tag.EntityState:
                return Snet2EntityCodecs.TryDecodeEntityState(tlv.Payload, out Snet2EntityStateItem[] states)
                    ? registry.HandleState(playerId, states, nowMs) : new EntityOutboundBatch();
            case Snet2Tag.EntityDamage:
                return Snet2EntityCodecs.TryDecodeEntityDamage(tlv.Payload, out Snet2EntityDamage hit)
                    ? registry.HandleDamage(playerId, hit, nowMs) : new EntityOutboundBatch();
            case Snet2Tag.SpawnPermit or Snet2Tag.EntityCreate or Snet2Tag.EntityDespawn or Snet2Tag.OwnerTransfer or Snet2Tag.EntityRules:
                return new EntityOutboundBatch(); // only the server sends these
            default:
                return null;
        }
    }

    /// <param name="pacer">With delivery by turns, the poses wait there. The reliable messages always leave now.</param>
    public static void Send(Snet2ServerTransport transport, ISnet2PacketSink sink, EntityOutboundBatch batch, long nowMs, DeliveryPacer? pacer = null)
    {
        if (pacer is not null) batch = HandOver(batch, pacer);
        if (batch.IsEmpty) return;
        foreach (IGrouping<string, EntityOutboundMessage> group in batch.Messages.GroupBy(m => m.PlayerId, StringComparer.OrdinalIgnoreCase))
        {
            if (!transport.TryGetSessionByPlayerId(group.Key, out Snet2ServerSession? session) || session is null) continue;
            bool reliable = false;
            foreach (EntityOutboundMessage m in group.Where(m => m.Reliable))
            {
                session.Lane0.EnqueueSend(m.Tag, m.Payload);
                reliable = true;
            }
            if (reliable) transport.FlushReliable(session, sink, nowMs);
            transport.SendPacked(session, sink, group.Where(m => !m.Reliable).Select(m => new Snet2Tlv(m.Tag, m.Payload)).ToList(), nowMs, critical: false);
        }
    }

    private static EntityOutboundBatch HandOver(EntityOutboundBatch batch, DeliveryPacer pacer)
    {
        var reliable = new EntityOutboundBatch();
        foreach (EntityOutboundMessage m in batch.Messages)
        {
            if (m.Reliable) reliable.Messages.Add(m);
            else if (m.PoseOf != 0) pacer.OfferPose(m.PlayerId, m.PoseOf, m.Meters, m.Payload, m.Tag);
            else pacer.OfferDetail(m.PlayerId, new Snet2Tlv(m.Tag, m.Payload));
        }
        return reliable;
    }
}
