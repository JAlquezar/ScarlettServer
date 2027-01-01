namespace ScarlettServer.Services.Net;

/// <summary>
/// A character that does something with a player, or with a vehicle, is best moved by the game that moves the other one: nobody gets into a
/// car that only is a copy. Everything else about who moves what stays the same.
/// </summary>
public sealed partial class EntityRegistry
{
    /// <summary>Who should move it while they are near. Null: whoever it is by the usual rules.</summary>
    public void SetCompany(uint netId, string? playerId) { lock (_gate) if (_entities.TryGetValue(netId, out Entity? e)) e.Company = playerId ?? ""; }

    private bool JoinCompany(Entity e, long nowMs, EntityOutboundBatch batch)
    {
        if (e.Company.Length == 0 || Same(e.Company, e.Owner) || e.Players.Count > 0) return false;
        if (!_peers.TryGetValue(e.Company, out Peer? p) || !p.CanSimulate || p.Bucket != e.Bucket || p.SilentUntilMs > nowMs || !e.Ready.Contains(p.Id) || Distance(e, p) > _opt.CompanyMeters) return false;
        SetOwner(e, p.Id, Snet2OwnerTransferReason.Script, nowMs, batch);
        return true;
    }
}
