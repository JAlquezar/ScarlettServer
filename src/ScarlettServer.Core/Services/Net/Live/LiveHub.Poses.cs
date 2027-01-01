using System.Buffers.Binary;

namespace ScarlettServer.Services.Net;

/// <summary>The real posture of each player, for those who are near enough to notice it.</summary>
public sealed partial class LiveHub
{
    /// <summary>A number so far behind is not one that came late: its player began to count again.</summary>
    private const int MaxLatePoses = 600;

    private long _poses, _posesTold, _npcPoses, _npcPosesTold;

    public PlayerSlots Slots { get; init; } = new();
    /// <summary>Parts of the full synchronization that are switched off.</summary>
    public LiveParts Off { get; init; }

    private bool OnPose(Peer p, byte[] pose, long nowMs, EntityOutboundBatch batch)
    {
        if ((Off & LiveParts.Posture) != 0 || !p.Poses || !Snet2BodyPose.TryRead(pose, out BodyPoseHeader h)) return false;
        int ahead = unchecked((int)(h.Seq - p.PoseSeq));
        if (p.PoseSeq != 0 && ahead <= 0 && ahead > -MaxLatePoses) return false;
        if (Distance(p, h.X, h.Y, h.Z) > _opt.PoseReachMeters) return false;
        p.PoseSeq = h.Seq;
        _poses++;
        ushort slot = Slots.Of(p.Id);
        byte[]? wire = null;
        foreach (Peer v in _peers.Values)
        {
            if (!v.Poses || !v.Listens || !v.HasPos || v.Bucket != p.Bucket || ReferenceEquals(v, p)) continue;
            double meters = Distance(v, p.X, p.Y, p.Z);
            if (meters > _opt.PoseMeters) { v.PosesMs.Remove(slot); continue; }
            if (v.PosesMs.TryGetValue(slot, out long lastMs) && nowMs - lastMs < PoseEveryMs(v, meters)) continue;
            v.PosesMs[slot] = nowMs;
            if (v.Named.Add(slot)) batch.Add(v.Id, Snet2Tag.PlayerCard, Snet2LiveWire.Encode(new LivePlayerCard(slot, p.Id)), reliable: true);
            batch.AddPosture(v.Id, slot, meters, wire ??= Snet2BodyPose.WithSlot(pose, slot));
            _posesTold++;
        }
        return true;
    }

    /// <summary>Beside the player all of them, and further away one of each two or four. In a crowd, fewer of each one.</summary>
    private int PoseEveryMs(Peer viewer, double meters)
    {
        int every = meters <= _opt.PoseNearMeters ? 0 : meters <= _opt.PoseMidMeters ? 70 : 160;
        int crowd = viewer.PosesMs.Count;
        return crowd <= _opt.PosesWhole ? every : Math.Max(every, 45 * crowd / _opt.PosesWhole - 15);
    }

    /// <summary>A character of the street: only its owner says it, to whoever has its copy and is near it.</summary>
    private bool OnNpcPose(Peer p, byte[] message, long nowMs, EntityOutboundBatch batch)
    {
        if ((Off & LiveParts.People) != 0 || !p.NpcPoses || message.Length <= 4 || !Snet2BodyPose.TryRead(message.AsSpan(4), out BodyPoseHeader h)) return false;
        uint netId = BinaryPrimitives.ReadUInt32LittleEndian(message);
        if (!entities.TryGetAudience(netId, p.Id, out EntityAudience who) || who.Kind != Snet2EntityKind.Ped || Far(who, h) > _opt.PoseReachMeters) return false;
        _npcPoses++;
        foreach (string id in who.Viewers)
        {
            if (!Hears(id, who.Bucket) || _peers[id] is not { NpcPoses: true } v) continue;
            double meters = Distance(v, h.X, h.Y, h.Z);
            if (meters > _opt.NpcPoseMeters) { v.NpcPosesMs.Remove(netId); continue; }
            bool seen = v.NpcPosesMs.TryGetValue(netId, out long lastMs);
            if (seen ? nowMs - lastMs < NpcPoseEveryMs(v, meters) : v.NpcPosesMs.Count >= _opt.NpcPosesMost) continue;
            v.NpcPosesMs[netId] = nowMs;
            batch.AddNpcPosture(id, netId, meters, message);
            _npcPosesTold++;
        }
        return true;
    }

    private static double Far(EntityAudience who, in BodyPoseHeader h) =>
        Math.Sqrt((who.X - h.X) * (who.X - h.X) + (who.Y - h.Y) * (who.Y - h.Y) + (who.Z - h.Z) * (who.Z - h.Z));

    private int NpcPoseEveryMs(Peer viewer, double meters)
    {
        int every = meters <= _opt.NpcPoseNearMeters ? 0 : 150, crowd = viewer.NpcPosesMs.Count;
        return crowd <= _opt.NpcPosesWhole ? every : Math.Max(every, 90 * crowd / _opt.NpcPosesWhole - 30);
    }

    /// <summary>Whoever is not seen any more does not count for the crowd.</summary>
    private void ForgetOldPoses(long nowMs)
    {
        foreach (Peer p in _peers.Values)
            foreach ((ushort slot, long atMs) in p.PosesMs)
                if (nowMs - atMs > 2000) p.PosesMs.Remove(slot);
        foreach (Peer p in _peers.Values)
            foreach ((uint netId, long atMs) in p.NpcPosesMs)
                if (nowMs - atMs > 2000) p.NpcPosesMs.Remove(netId);
    }
}
