namespace ScarlettServer.Services.Net;

/// <summary>The dents of the vehicles and the objects of the map that somebody pushed. Both are kept for whoever arrives later.</summary>
public sealed partial class LiveHub
{
    private const int MaxBuilding = 8;

    private sealed record Shape(int Version, uint Told, string Owner, uint Epoch, byte[] Bytes);

    private sealed class Moved
    {
        public required int Number { get; init; }
        public required int Bucket { get; init; }
        public required LiveObjectMove Last { get; set; }
        public string Author = "";
        public int Version;
        public long AtMs;
    }

    private readonly Dictionary<uint, Shape> _shapes = [];
    private readonly List<Moved> _moved = [];
    private long _shapesTold, _objectMoves;

    /// <summary>Nothing leaves until the shape is whole: half of one would be an impossible car.</summary>
    private bool OnShape(Peer p, LiveVehicleShape piece, EntityOutboundBatch batch)
    {
        if (!entities.TryGetAudience(piece.NetId, p.Id, out EntityAudience who) || who.Kind != Snet2EntityKind.Vehicle) return false;
        if (_shapes.TryGetValue(piece.NetId, out Shape? before) && before.Owner == p.Id && unchecked((int)(piece.Version - before.Told)) <= 0) return false;
        if (before is not null && Unheard(who, before.Epoch, before.Version, p.Shapes.GetValueOrDefault(piece.NetId))) { Tell(p, piece.NetId, before, batch); return true; }
        if (!p.Building.TryGetValue(piece.NetId, out LiveShapeBuilder? builder) || builder.Version != piece.Version || builder.Parts != piece.Parts)
        {
            if (p.Building.Count >= MaxBuilding) p.Building.Clear();
            p.Building[piece.NetId] = builder = new LiveShapeBuilder(piece.Version, piece.Parts);
        }
        if (builder.Add(piece) is not { } whole) return true;
        p.Building.Remove(piece.NetId);
        if (!LiveShape.IsValid(whole)) return false;
        var shape = new Shape(++_versions, piece.Version, p.Id, who.Epoch, whole);
        _shapes[piece.NetId] = shape;
        p.Shapes[piece.NetId] = shape.Version;
        _shapesTold++;
        foreach (string id in who.Viewers) if (Hears(id, who.Bucket)) Tell(_peers[id], piece.NetId, shape, batch);
        return true;
    }

    /// <summary>It carries the number of the server: a new owner counts from its own beginning.</summary>
    private static void Tell(Peer viewer, uint netId, Shape shape, EntityOutboundBatch batch)
    {
        viewer.Shapes[netId] = shape.Version;
        foreach (LiveVehicleShape piece in LiveShape.Split(netId, (uint)shape.Version, shape.Bytes))
            batch.Add(viewer.Id, Snet2Tag.VehicleShape, Snet2LiveWire.Encode(piece), reliable: true);
    }

    private void ShowShapes(EntityOutboundBatch batch)
    {
        foreach ((uint netId, Shape shape) in _shapes.ToList())
        {
            if (!entities.TryGetAudience(netId, out EntityAudience who))
            {
                _shapes.Remove(netId);
                foreach (Peer p in _peers.Values) { p.Shapes.Remove(netId); p.Building.Remove(netId); }
                continue;
            }
            foreach (Peer p in _peers.Values)
                if (p.Shapes.ContainsKey(netId) && !Has(who, p.Id)) p.Shapes.Remove(netId);
            TellOwner(netId, who, batch);
            foreach (string id in who.Viewers)
                if (Hears(id, who.Bucket) && _peers[id].Shapes.GetValueOrDefault(netId) != shape.Version) Tell(_peers[id], netId, shape, batch);
        }
    }

    private bool OnObject(Peer p, LiveObjectMove m, long nowMs, EntityOutboundBatch batch)
    {
        if (Distance(p, m.X, m.Y, m.Z) > _opt.PushReachMeters || Meters(m.HomeX, m.HomeY, m.HomeZ, m.X, m.Y, m.Z) > _opt.PushedAwayMeters) return false;
        // The same as in the game: two boxes of a pile are half a metre apart.
        double Away(Moved o) => Meters(o.Last.HomeX, o.Last.HomeY, o.Last.HomeZ, m.HomeX, m.HomeY, m.HomeZ);
        Moved? one = _moved.Where(o => o.Bucket == p.Bucket && o.Last.Model == m.Model && Away(o) < 0.25).MinBy(Away);
        if (one is null)
        {
            if (_moved.Count >= _opt.BrokenObjects) _moved.RemoveAt(0);
            _moved.Add(one = new Moved { Number = ++_numbers, Bucket = p.Bucket, Last = m });
        }
        else if (one.Author == p.Id)
        {
            if (unchecked((int)(m.Seq - one.Last.Seq)) <= 0) return false;
        }
        else if (!one.Last.Rest && nowMs - one.AtMs < _opt.PushTurnMs)
        {
            return false;
        }
        one.Last = m with { Player = p.Id };
        one.Author = p.Id;
        one.AtMs = nowMs;
        one.Version = ++_versions;
        p.Moved[one.Number] = one.Version;
        _objectMoves++;
        byte[] wire = Snet2LiveWire.Encode(one.Last);
        foreach (Peer v in _peers.Values)
        {
            if (ReferenceEquals(v, p) || !Hears(v.Id, one.Bucket) || Distance(v, m.X, m.Y, m.Z) > _opt.BrokenShowMeters) continue;
            if (m.Rest) v.Moved[one.Number] = one.Version;
            batch.Add(v.Id, Snet2Tag.ObjectMove, wire, reliable: m.Rest);
        }
        return true;
    }

    /// <summary>Where each one stayed. Whoever missed the end of the movement is told here.</summary>
    private void ShowMoved(long nowMs, EntityOutboundBatch batch)
    {
        _moved.RemoveAll(o => nowMs - o.AtMs > _opt.BrokenKeepMs);
        foreach (Moved o in _moved)
        {
            if (!o.Last.Rest && nowMs - o.AtMs < _opt.PushTurnMs) continue;
            byte[]? wire = null;
            foreach (Peer p in _peers.Values)
            {
                if (!p.Listens || !p.HasPos) continue;
                double meters = Math.Min(Distance(p, o.Last.HomeX, o.Last.HomeY, o.Last.HomeZ), Distance(p, o.Last.X, o.Last.Y, o.Last.Z));
                if (p.Bucket != o.Bucket || meters > _opt.BrokenForgetMeters) { p.Moved.Remove(o.Number); continue; }
                if (meters > _opt.BrokenShowMeters || p.Moved.GetValueOrDefault(o.Number) == o.Version) continue;
                p.Moved[o.Number] = o.Version;
                batch.Add(p.Id, Snet2Tag.ObjectMove, wire ??= Snet2LiveWire.Encode(o.Last with { Rest = true }), reliable: true);
            }
        }
    }

    private static double Meters(double x, double y, double z, double x2, double y2, double z2)
    {
        double dx = x - x2, dy = y - y2, dz = z - z2;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
