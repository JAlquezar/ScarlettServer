namespace ScarlettServer.Services.Net;

/// <summary>
/// How many cars fit in each game. The ones that a game makes by itself are its own business; all the others are made by a script of
/// that game, and it refuses the one that comes after a hundred. So whoever makes a street makes no more than what the games beside
/// it can show. With more, which ones were left out was a matter of who came first, and the near ones waited for the far ones.
/// </summary>
public sealed partial class EntityRegistry
{
    /// <summary>It takes one of those places in the game of that player.</summary>
    private static bool IsGuest(Entity e, Peer p) => e.Kind == Snet2EntityKind.Vehicle && !Same(e.MadeBy, p.Id);

    /// <summary>It is not in the game of that player any more. If it comes back, a script makes it.</summary>
    private static void TakeFrom(Entity e, string id)
    {
        e.Scope.Remove(id);
        e.Ready.Remove(id);
        if (Same(e.MadeBy, id)) e.MadeBy = "";
    }

    private int RoomForCopies(int guests) => Math.Max(
        Math.Min(_opt.AmbientVehiclesPerViewer, _opt.AmbientCopiesMin), Math.Min(_opt.AmbientVehiclesPerViewer, _opt.GuestCarsPerGame - guests));

    /// <summary>The others that would see a car there.</summary>
    private List<Peer> Beside(Peer maker, Snet2EntitySpawnReq req) =>
        [.. _peers.Values.Where(v => v.CanSimulate && v.Bucket == maker.Bucket && !Same(v.Id, maker.Id)
            && Math.Min(Distance(req.X, req.Y, req.Z, v.X, v.Y, v.Z), Soon(req.X, req.Y, req.Z, 0, 0, v)) <= _opt.AmbientEnterMeters)];

    private bool HasInSight(Peer p, Entity e)
    {
        double meters = SeenAt(e, p);
        return SeesTraffic(e, p, e.Scope.Contains(p.Id), ref meters);
    }
}
