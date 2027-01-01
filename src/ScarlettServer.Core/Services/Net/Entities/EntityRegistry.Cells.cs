namespace ScarlettServer.Services.Net;

/// <summary>
/// Map cells. In each one a single client registers the traffic its game creates; the others remove theirs.
/// The holder keeps the cell until it goes away, even if somebody else gets closer.
/// </summary>
public sealed partial class EntityRegistry
{
    private readonly Dictionary<(int Bucket, int X, int Y), string> _cells = [];

    public IReadOnlyDictionary<(int Bucket, int X, int Y), string> GetCells()
    {
        lock (_gate) return new Dictionary<(int Bucket, int X, int Y), string>(_cells);
    }

    private (int Bucket, int X, int Y) CellOf(int bucket, double x, double y) =>
        (bucket, (int)Math.Floor(x / _opt.CellSizeMeters), (int)Math.Floor(y / _opt.CellSizeMeters));

    /// <summary>From the nearest place of the way of that player: at speed, a cell is taken before the game fills it.</summary>
    private double MetersToCell(Peer p, int cx, int cy)
    {
        double size = _opt.CellSizeMeters;
        return WayOf(p).Min(at =>
        {
            double dx = Math.Max(0, Math.Max(cx * size - at.X, at.X - (cx + 1) * size));
            double dy = Math.Max(0, Math.Max(cy * size - at.Y, at.Y - (cy + 1) * size));
            return Math.Sqrt(dx * dx + dy * dy);
        });
    }

    private double MetersToCenter(Peer p, int cx, int cy)
    {
        double size = _opt.CellSizeMeters;
        return Distance(p.X, p.Y, 0, (cx + 0.5) * size, (cy + 0.5) * size, 0);
    }

    private void UpdateCells(EntityOutboundBatch batch)
    {
        if (_mode >= EntityAuthorityMode.Traffic)
        {
            foreach (var kv in _cells.ToList())
            {
                if (!_peers.TryGetValue(kv.Value, out Peer? holder) || !holder.CanSimulate || holder.Bucket != kv.Key.Bucket
                    || MetersToCell(holder, kv.Key.X, kv.Key.Y) > _opt.CellKeepMeters)
                {
                    _cells.Remove(kv.Key);
                    NoteCell("leave", kv.Key, kv.Value);
                }
            }
            int span = (int)Math.Ceiling(_opt.CellTakeMeters / _opt.CellSizeMeters);
            var free = new Dictionary<(int Bucket, int X, int Y), (double Meters, string Id)>();
            foreach (Peer p in _peers.Values.Where(p => p.CanSimulate).OrderBy(p => p.Id, StringComparer.Ordinal))
            {
                var way = WayOf(p).Select(at => CellOf(p.Bucket, at.X, at.Y)).ToList();
                int bucket = p.Bucket;
                for (int cx = way.Min(c => c.Item2) - span; cx <= way.Max(c => c.Item2) + span; cx++)
                {
                    for (int cy = way.Min(c => c.Item3) - span; cy <= way.Max(c => c.Item3) + span; cy++)
                    {
                        if (_cells.ContainsKey((bucket, cx, cy)) || MetersToCell(p, cx, cy) > _opt.CellTakeMeters) continue;
                        double meters = MetersToCenter(p, cx, cy);
                        if (!free.TryGetValue((bucket, cx, cy), out var best) || meters < best.Meters) free[(bucket, cx, cy)] = (meters, p.Id);
                    }
                }
            }
            foreach (var kv in free)
            {
                _cells[kv.Key] = kv.Value.Id;
                NoteCell("take", kv.Key, kv.Value.Id);
            }
        }
        foreach (Peer p in _peers.Values) SendRules(p, batch);
    }

    private void NoteCell(string what, (int Bucket, int X, int Y) cell, string holder) =>
        Tell(Journal?.Begin("cell", what).Id("who", holder).Int("cx", cell.X).Int("cy", cell.Y));

    /// <summary>How often each game tells what it simulates. Takes effect at once.</summary>
    public EntityOutboundBatch SetRates(SyncRates rates)
    {
        var batch = new EntityOutboundBatch();
        lock (_gate)
        {
            if (rates.Valid == _rates) return batch;
            _rates = rates.Valid;
            foreach (Peer p in _peers.Values) SendRules(p, batch);
        }
        return batch;
    }

    /// <summary>Also the street of a player who has nobody near is registered: a resource has something to do with it.</summary>
    public bool ShareAlone { get; set; }

    /// <summary>Tells a client the mode, its cells and the rates. Repeats nothing that has not changed.</summary>
    private void SendRules(Peer p, EntityOutboundBatch batch)
    {
        // Whoever has not answered yet gets the offer once per mode, and never hears that the registry is off.
        if (!p.Capable && (!p.Offer || _mode == EntityAuthorityMode.Off || p.SentRules.Length > 0)) return;
        Snet2EntityCell[] own = _cells.Where(kv => Same(kv.Value, p.Id))
            .OrderBy(kv => MetersToCenter(p, kv.Key.X, kv.Key.Y)).Take(Snet2EntityCodecs.MaxRulesCells)
            .Select(kv => new Snet2EntityCell((short)kv.Key.X, (short)kv.Key.Y)).OrderBy(c => c.X).ThenBy(c => c.Y).ToArray();
        bool audience = _mode >= EntityAuthorityMode.Traffic && (ShareAlone || _peers.Values.Any(o =>
            o.Capable && o.Bucket == p.Bucket && !Same(o.Id, p.Id) && Distance(o.X, o.Y, o.Z, p.X, p.Y, p.Z) <= _opt.AudienceMeters));
        byte[] payload = Snet2EntityCodecs.EncodeEntityRules(new Snet2EntityRules
        {
            Mode = _mode, Generation = _generation, CellSizeMeters = (ushort)_opt.CellSizeMeters, OwnCells = own,
            Flags = audience ? Snet2EntityRules.FlagShareAmbient : (byte)0, Rates = _rates,
        });
        string signature = Convert.ToHexString(payload);
        if (signature == p.SentRules) return;
        p.SentRules = signature;
        batch.Add(p.Id, Snet2Tag.EntityRules, payload, reliable: true);
    }
}
