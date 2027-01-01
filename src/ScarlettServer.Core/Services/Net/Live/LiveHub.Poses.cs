namespace ScarlettServer.Services.Net;

/// <summary>The real posture of each player, for those who are near enough to notice it.</summary>
public sealed partial class LiveHub
{
    /// <summary>A number so far behind is not one that came late: its player began to count again.</summary>
    private const int MaxLatePoses = 600;

    private long _poses, _posesTold;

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

    /// <summary>Whoever is not seen any more does not count for the crowd.</summary>
    private void ForgetOldPoses(long nowMs)
    {
        foreach (Peer p in _peers.Values)
            foreach ((ushort slot, long atMs) in p.PosesMs)
                if (nowMs - atMs > 2000) p.PosesMs.Remove(slot);
    }
}
