namespace ScarlettServer.Services.Net;

/// <summary>What happens in the world, and what somebody who arrives later must be told.</summary>
public sealed partial class LiveHub
{
    private bool OnEvent(Peer p, LiveWorldEvent m, long nowMs, EntityOutboundBatch batch)
    {
        if (Distance(p, m.X, m.Y, m.Z) > _opt.EventReachMeters) return false;
        m = m with { Player = p.Id };
        if (m.Kind == LiveEventKind.Blast)
        {
            _blasts.RemoveAll(b => nowMs - b.AtMs > _opt.SameBlastMs);
            // The same player may cause two in the same place: only what somebody else tells again is a repetition.
            if (_blasts.Any(b => b.Player != p.Id && b.Bucket == p.Bucket && b.What == m.What && Meters(b.X, b.Y, b.Z, m) <= _opt.SameBlastMeters)) return false;
            _blasts.Add(new Blast(p.Id, p.Bucket, m.What, m.X, m.Y, m.Z, nowMs));
        }
        byte[] wire = Snet2LiveWire.Encode(m);
        if (m.Kind == LiveEventKind.ObjectBroken)
        {
            if (m.Model == 0 || _broken.Any(b => b.Bucket == p.Bucket && b.Model == m.Model && Meters(b.X, b.Y, b.Z, m) < 0.5)) return false;
            if (_broken.Count >= _opt.BrokenObjects) _broken.RemoveAt(0);
            var one = new Broken(++_numbers, p.Bucket, m.Model, m.X, m.Y, m.Z, nowMs, wire);
            _broken.Add(one);
            p.Broken.Add(one.Number);  // it is already broken there
            ShowBroken(one, batch);
        }
        else
        {
            foreach (Peer v in ViewersOf(p, m.X, m.Y, m.Z)) batch.Add(v.Id, Snet2Tag.WorldEvent, wire, reliable: true);
        }
        _events++;
        if (entities.Journal is { } j)
            j.Write(j.Begin("act", "event").Id("who", p.Id).Text("why", m.Kind.ToString()).Hex("m", m.Model).Int("what", m.What).Num("x", m.X).Num("y", m.Y).Num("z", m.Z));
        return true;
    }

    /// <summary>Tells the vehicles and the broken objects to whoever did not know them. Nothing is lost by arriving late.</summary>
    public EntityOutboundBatch Tick(long nowMs)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (nowMs < _nextTickMs) return batch;
            _nextTickMs = nowMs + 500;
            ForgetOldPoses(nowMs);
            foreach ((uint netId, Car car) in _cars.ToList())
            {
                if (!entities.TryGetAudience(netId, out EntityAudience who))
                {
                    _cars.Remove(netId);
                    foreach (Peer p in _peers.Values) p.Vehicles.Remove(netId);
                    continue;
                }
                // Somebody whose copy went away and came back starts again from nothing.
                foreach (Peer p in _peers.Values)
                    if (p.Vehicles.ContainsKey(netId) && !who.Viewers.Contains(p.Id, StringComparer.OrdinalIgnoreCase)) p.Vehicles.Remove(netId);
                foreach (string id in who.Viewers)
                    if (Hears(id, who.Bucket) && _peers[id].Vehicles.GetValueOrDefault(netId) != car.Version) Tell(_peers[id], netId, car, batch);
            }
            ShowShapes(batch);
            ShowMoved(nowMs, batch);
            _broken.RemoveAll(b => nowMs - b.AtMs > _opt.BrokenKeepMs);
            foreach (Broken b in _broken) ShowBroken(b, batch);
        }
        return batch;
    }

    private void ShowBroken(Broken b, EntityOutboundBatch batch)
    {
        foreach (Peer p in _peers.Values)
        {
            if (!p.Listens || !p.HasPos) continue;
            double meters = Distance(p, b.X, b.Y, b.Z);
            // The game puts its objects back when nobody is near.
            if (p.Bucket != b.Bucket || meters > _opt.BrokenForgetMeters) p.Broken.Remove(b.Number);
            else if (meters <= _opt.BrokenShowMeters && p.Broken.Add(b.Number)) batch.Add(p.Id, Snet2Tag.WorldEvent, b.Payload, reliable: true);
        }
    }

    private static double Meters(double x, double y, double z, LiveWorldEvent m)
    {
        double dx = x - m.X, dy = y - m.Y, dz = z - m.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
