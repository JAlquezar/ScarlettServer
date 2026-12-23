using System.Collections.Concurrent;

namespace ScarlettServer.Services;

/// <summary>
/// The roads that players have driven lately. The server has no map, so this is the only ground where it knows that a
/// car fits. Before, bots drove in blind circles and their cars crashed into walls in the games of the others.
/// </summary>
public sealed class PlayerRoads
{
    private const double JumpMeters = 12;
    private const double UndoMeters = 80;
    /// <summary>A shorter road is of no use to anybody.</summary>
    public const double UsefulMeters = 40;
    private static readonly TimeSpan Forget = TimeSpan.FromMinutes(30);

    private sealed class Road
    {
        public BotTrail Trail = new(JumpMeters);
        public BotTrail? Previous;
        public DateTimeOffset Updated;
    }

    private readonly ConcurrentDictionary<string, Road> _roads = new(StringComparer.OrdinalIgnoreCase);

    public void Note(EntitySyncState s)
    {
        if (s.Seat != 0 || s.VehicleNetId == 0 || BotSimulatorService.IsBotId(s.PlayerId)) return;
        if (!_roads.TryGetValue(s.PlayerId, out Road? road))
        {
            foreach ((string id, Road r) in _roads) if (s.UpdatedUtc - r.Updated > Forget) _roads.TryRemove(id, out _);
            road = _roads.GetOrAdd(s.PlayerId, _ => new Road());
        }
        lock (road)
        {
            road.Updated = s.UpdatedUtc;
            var p = new TrailPoint(s.X, s.Y, s.Z, s.Heading, 0, 0);
            if (road.Trail.Length > 0 && road.Trail.Reaches(p))
            {
                TrailPoint last = road.Trail.At(double.MaxValue);
                bool backwards = (p.X - last.X) * -Math.Sin(s.Heading) + (p.Y - last.Y) * Math.Cos(s.Heading) < 0;
                if (backwards) { road.Trail.Unwind(p, UndoMeters); return; }
            }
            // A bot may still be on the previous road, so that one is left as it was.
            if (!road.Trail.Reaches(p) || TurnsBack(road.Trail, s.Heading))
            {
                if (Useful(road.Trail)) road.Previous = road.Trail;
                road.Trail = new BotTrail(JumpMeters);
            }
            road.Trail.Add(p);
        }
    }

    /// <summary>The road that this player has driven, or null while it is too short.</summary>
    public BotTrail? Of(string playerId)
    {
        if (!_roads.TryGetValue(playerId, out Road? road)) return null;
        lock (road) return Useful(road.Trail) ? road.Trail : road.Previous;
    }

    private static bool Useful(BotTrail t) => t.Length - t.Start >= UsefulMeters;

    /// <summary>Another car that faces the other way. A road that folds over itself would turn the bot on the spot.</summary>
    private static bool TurnsBack(BotTrail t, double heading)
    {
        if (t.Length - t.Start < 2) return false;
        (double x, double y, _) = t.Direction(t.Length, 1.5);
        return x * -Math.Sin(heading) + y * Math.Cos(heading) < -0.2;
    }
}
