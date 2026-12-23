using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Repeats next to the player what the player's own game registers. One person alone can then compare an original
/// with the copy that everybody else would see: cars, pedestrians, police and trailers. The cars of people are left out.
/// </summary>
internal sealed class BotMirror(EntityClient entities)
{
    public const int MaxCopies = 8;
    private const double SideMeters = 4.5;
    private const int StartEveryMs = 400;
    private readonly Dictionary<uint, uint> _twins = [];
    private readonly Dictionary<uint, uint> _asked = [];
    private long _nextStartMs;

    public int Count => _twins.Count;
    public uint TwinOf(uint source) => _twins.GetValueOrDefault(source);

    /// <param name="ownCar">The car where the player is. It is never repeated: it would look like a duplicate.</param>
    public void Step(double x, double y, uint ownCar, long nowMs)
    {
        if (ownCar != 0 && _twins.Remove(ownCar, out uint ownTwin)) entities.Report(ownTwin, Snet2EntityStateKind.Gone);
        foreach ((uint source, uint twin) in _twins.ToList())
        {
            if (!entities.Copies.ContainsKey(twin)) { _twins.Remove(source); continue; }
            if (entities.Copies.TryGetValue(source, out EntityClient.Copy? original)) Repeat(original, entities.Copies[twin]);
            else
            {
                entities.Report(twin, Snet2EntityStateKind.Gone);
                _twins.Remove(source);
            }
        }
        if (nowMs < _nextStartMs || _twins.Count + _asked.Count >= MaxCopies) return;
        EntityClient.Copy? next = entities.Copies.Values
            .Where(c => c.Ready && !entities.IsMine(c) && c.Origin == Snet2EntityOrigin.Ambient && c.NetId != ownCar && !c.Owner.StartsWith("scarlett-bot", StringComparison.OrdinalIgnoreCase)
                && !_twins.ContainsKey(c.NetId) && !_asked.ContainsValue(c.NetId))
            .OrderBy(c => (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y)).FirstOrDefault();
        if (next is null) return;
        _nextStartMs = nowMs + StartEveryMs;
        (double px, double py) = Beside(next);
        Snet2SpawnFlags flags = next.IsTrailer ? Snet2SpawnFlags.Trailer : Snet2SpawnFlags.None;
        uint request = entities.RequestSpawn(next.ModelHash, px, py, next.Z, next.Yaw, Snet2EntityOrigin.Script, next.Kind, flags, next.Metadata);
        _asked[request] = next.NetId;
    }

    public bool OnPermit(Snet2EntitySpawnReq req, Snet2SpawnPermit permit)
    {
        if (!_asked.Remove(req.RequestId, out uint source)) return false;
        if (permit.Result == Snet2SpawnPermitResult.Granted) _twins[source] = permit.NetId;
        return true;
    }

    private static (double X, double Y) Beside(EntityClient.Copy c) =>
        (c.X + Math.Cos(c.Yaw) * SideMeters, c.Y + Math.Sin(c.Yaw) * SideMeters);

    private void Repeat(EntityClient.Copy from, EntityClient.Copy to)
    {
        (double x, double y) = Beside(from);
        entities.SetPose(to.NetId, x, y, from.Z, from.Yaw, from.VelX, from.VelY);
        SameState(from, to);
        to.LinkedNetId = _twins.GetValueOrDefault(from.LinkedNetId);
        to.PedSeats = from.PedSeats.Where(s => _twins.ContainsKey(s.EntityNetId))
            .Select(s => s with { EntityNetId = _twins[s.EntityNetId] }).ToArray();
    }

    public static void SameState(EntityClient.Copy from, EntityClient.Copy to)
    {
        (to.Pitch, to.Roll, to.VelZ, to.Steer, to.StateFlags, to.Scenario) = (from.Pitch, from.Roll, from.VelZ, from.Steer, from.StateFlags, from.Scenario);
        to.Health = from.Health;
    }
}
