using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>The cars that players leave in the world, out of the registry and back into it.</summary>
public sealed partial class ScarlettUdpRelay
{
    public List<ParkedCar> ParkedCars() => Net.ParkedCars.Of(_entities, _live, Environment.TickCount64, DateTimeOffset.UtcNow);

    /// <returns>How many are back in their place.</returns>
    public int Park(IEnumerable<ParkedCar> cars)
    {
        int put = 0;
        RunEntities(now =>
        {
            (put, EntityOutboundBatch batch) = Net.ParkedCars.Put(cars, _entities, _live, now, DateTimeOffset.UtcNow);
            return batch;
        });
        return put;
    }

    /// <summary>Something that a script says of a vehicle that nobody moves. Whoever moves one is told by its own way.</summary>
    public bool AmendVehicle(uint netId, Func<LiveVehicleAct, LiveVehicleAct> change)
    {
        if (_live is not { } hub || !_entities.TryGet(netId, out EntityView e) || e.Kind != Snet2EntityKind.Vehicle || e.Owner.Length > 0) return false;
        hub.Amend(netId, change);
        return true;
    }
}
