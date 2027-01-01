namespace ScarlettServer.Services.Net;

/// <summary>
/// What is known of a vehicle that nobody moves. Whoever takes care of it next makes a new one in its game, like those of the
/// factory: it is told how the real one was, and until then what it says of it does not count.
/// </summary>
public sealed partial class LiveHub
{
    /// <param name="epoch">The turn of owner in which it was said. None has the zero.</param>
    private static bool Unheard(EntityAudience who, uint epoch, int version, int told) => epoch != who.Epoch && version != told;

    public byte[]? ShapeOf(uint netId) { lock (_gate) return _shapes.GetValueOrDefault(netId)?.Bytes; }

    public void Seed(uint netId, LiveVehicleAct? act, byte[] shape)
    {
        lock (_gate)
        {
            if (act is not null) _cars[netId] = new Car(++_versions, 0, "", 0, Snet2LiveWire.Encode(act with { NetId = netId, Seq = 0 }));
            if (shape.Length > 0 && LiveShape.IsValid(shape)) _shapes[netId] = new Shape(++_versions, 0, "", 0, shape);
        }
    }

    /// <summary>The server changes something of a vehicle that nobody moves.</summary>
    public void Amend(uint netId, Func<LiveVehicleAct, LiveVehicleAct> change) => Seed(netId, change(StateOf(netId) ?? new LiveVehicleAct { NetId = netId }), []);

    private void TellOwner(uint netId, EntityAudience who, EntityOutboundBatch batch)
    {
        if (who.Owner.Length == 0 || !Hears(who.Owner, who.Bucket)) return;
        Peer p = _peers[who.Owner];
        if (_cars.TryGetValue(netId, out Car? car) && Unheard(who, car.Epoch, car.Version, p.Vehicles.GetValueOrDefault(netId))) Tell(p, netId, car, batch);
        if (_shapes.TryGetValue(netId, out Shape? shape) && Unheard(who, shape.Epoch, shape.Version, p.Shapes.GetValueOrDefault(netId))) Tell(p, netId, shape, batch);
    }

    private static bool Has(EntityAudience who, string id) => id.Equals(who.Owner, StringComparison.OrdinalIgnoreCase) || who.Viewers.Contains(id, StringComparer.OrdinalIgnoreCase);
}
