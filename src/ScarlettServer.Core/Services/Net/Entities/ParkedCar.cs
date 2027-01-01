namespace ScarlettServer.Services.Net;

/// <summary>A car that somebody left in the world, as it is kept in the disk between two runs of the server.</summary>
public sealed record ParkedCar
{
    public ulong Model { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double Yaw { get; init; }
    public double Pitch { get; init; }
    public double Roll { get; init; }
    public int Health { get; init; }
    public string Creator { get; init; } = "";
    public string LastDriver { get; init; } = "";
    public DateTimeOffset UsedUtc { get; init; }
    /// <summary>Its paint and its parts, as the games write them.</summary>
    public byte[] Look { get; init; } = [];
    public Snet2VehicleDamageNode? Damage { get; init; }
    /// <summary>Fuel, plate, doors, glass and dirt. Null when nobody said it.</summary>
    public LiveVehicleAct? State { get; init; }
    /// <summary>How its body is bent.</summary>
    public byte[] Shape { get; init; } = [];
}

/// <summary>Takes them out of the registry and the hub, and puts them back.</summary>
public static class ParkedCars
{
    /// <summary>What does not make sense in a car that has been alone: its engine is off, and it does not go on burning for hours.</summary>
    private const LiveVehicleFlags OnlyForNow = LiveVehicleFlags.Fire | LiveVehicleFlags.Wreck | LiveVehicleFlags.Alarm | LiveVehicleFlags.SirenAudio
        | LiveVehicleFlags.Lights | LiveVehicleFlags.HighBeam | LiveVehicleFlags.Searchlight;

    public static List<ParkedCar> Of(EntityRegistry registry, LiveHub? hub, long nowMs, DateTimeOffset nowUtc) =>
        registry.Parked(nowMs, nowUtc).Select(c => c.Car with { State = hub?.StateOf(c.NetId), Shape = hub?.ShapeOf(c.NetId) ?? [] }).ToList();

    public static (int Cars, EntityOutboundBatch Batch) Put(IEnumerable<ParkedCar> cars, EntityRegistry registry, LiveHub? hub, long nowMs, DateTimeOffset nowUtc)
    {
        int put = 0;
        var all = new EntityOutboundBatch();
        foreach (ParkedCar c in cars)
        {
            (uint id, EntityOutboundBatch batch) = registry.Park(c, nowMs, nowUtc);
            if (id == 0) continue;
            put++;
            all.Messages.AddRange(batch.Messages);
            hub?.Seed(id, c.State is { } s && s.Doors.Length == LiveVehicleAct.DoorCount ? s with { NetId = id, Flags = s.Flags & ~OnlyForNow } : null, c.Shape);
        }
        return (put, all);
    }
}
