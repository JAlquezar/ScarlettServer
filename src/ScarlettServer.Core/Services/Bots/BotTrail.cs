namespace ScarlettServer.Services;

/// <param name="Yaw">In radians. The other two, in degrees.</param>
public readonly record struct TrailPoint(double X, double Y, double Z, double Yaw, double Pitch, double Roll)
{
    /// <summary>Part of the way from one to the other, turning by the short side.</summary>
    public static TrailPoint Between(TrailPoint a, TrailPoint b, double t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t,
        Turn(a.Yaw, b.Yaw, t, Math.PI * 2), Turn(a.Pitch, b.Pitch, t, 360), Turn(a.Roll, b.Roll, t, 360));

    private static double Turn(double from, double to, double t, double full)
    {
        double d = (to - from) % full;
        if (d > full / 2) d -= full;
        if (d < -full / 2) d += full;
        return from + d * t;
    }
}

/// <summary>
/// The path that a player has just covered. A bot that follows it always has ground under its feet or road under
/// its wheels, although the server knows nothing about the map. Safe to read while somebody else adds points.
/// </summary>
/// <param name="jumpMeters">A longer step than this is not a path: the player was moved somewhere else.</param>
public sealed class BotTrail(double jumpMeters = 60)
{
    private const double MinStep = 0.4;
    private const double KeepMeters = 600;
    private readonly object _gate = new();
    private readonly List<(double Arc, TrailPoint P)> _points = [];

    public double Length { get { lock (_gate) return _points.Count == 0 ? 0 : _points[^1].Arc; } }
    public double Start { get { lock (_gate) return _points.Count == 0 ? 0 : _points[0].Arc; } }

    /// <summary>Returns false when the player jumped somewhere else: the path starts again.</summary>
    public bool Add(TrailPoint p)
    {
        lock (_gate)
        {
            if (_points.Count == 0) { _points.Add((0, p)); return false; }
            (double arc, TrailPoint last) = _points[^1];
            double d = Distance(p, last);
            if (d > jumpMeters)
            {
                _points.Clear();
                _points.Add((0, p));
                return false;
            }
            if (d < MinStep) return true;
            _points.Add((arc + d, p));
            int old = _points.FindIndex(q => q.Arc >= arc + d - KeepMeters);
            if (old > 200) _points.RemoveRange(0, old);
            return true;
        }
    }

    /// <summary>Whether this point continues the path instead of starting another one.</summary>
    public bool Reaches(TrailPoint p)
    {
        lock (_gate) return _points.Count == 0 || Distance(p, _points[^1].P) <= jumpMeters;
    }

    /// <summary>Forgets the last meters that the player undid by going back. They would make the path fold over itself.</summary>
    public void Unwind(TrailPoint p, double maxMeters)
    {
        lock (_gate)
        {
            double end = _points.Count == 0 ? 0 : _points[^1].Arc;
            while (_points.Count > 1 && end - _points[^2].Arc < maxMeters)
            {
                TrailPoint a = _points[^2].P, b = _points[^1].P;
                if ((p.X - b.X) * (b.X - a.X) + (p.Y - b.Y) * (b.Y - a.Y) >= 0) return;
                _points.RemoveAt(_points.Count - 1);
            }
        }
    }

    public TrailPoint At(double arc)
    {
        lock (_gate)
        {
            if (_points.Count == 0) return default;
            if (arc <= _points[0].Arc) return _points[0].P;
            if (arc >= _points[^1].Arc) return _points[^1].P;
            int lo = 0, hi = _points.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_points[mid].Arc <= arc) lo = mid; else hi = mid;
            }
            (double a0, TrailPoint a) = _points[lo];
            (double b0, TrailPoint b) = _points[hi];
            return TrailPoint.Between(a, b, (arc - a0) / Math.Max(1e-6, b0 - a0));
        }
    }

    /// <summary>Direction of travel at a point, as a unit vector on the ground, and the slope in degrees.</summary>
    public (double X, double Y, double SlopeDeg) Direction(double arc, double reachMeters)
    {
        TrailPoint a = At(arc - reachMeters), b = At(arc + reachMeters);
        double dx = b.X - a.X, dy = b.Y - a.Y, flat = Math.Sqrt(dx * dx + dy * dy);
        if (flat < 0.05) return (-Math.Sin(b.Yaw), Math.Cos(b.Yaw), 0);
        return (dx / flat, dy / flat, Math.Clamp(Math.Atan2(b.Z - a.Z, flat) * 180 / Math.PI, -35, 35));
    }

    public (double Arc, double Meters) Nearest(double x, double y)
    {
        lock (_gate)
        {
            double best = double.MaxValue, at = 0;
            foreach ((double arc, TrailPoint p) in _points)
            {
                double d = (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y);
                // Where the road crosses itself, the latest pass counts.
                if (d <= best) (best, at) = (d, arc);
            }
            return (at, best == double.MaxValue ? double.MaxValue : Math.Sqrt(best));
        }
    }

    private static double Distance(TrailPoint a, TrailPoint b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}

/// <summary>A car on a trail: keeps its distance, accelerates and brakes like a car, and never goes back.</summary>
public sealed class TrailFollower
{
    private const double MaxAcceleration = 7;
    private const double MaxBraking = 12;
    private const double MaxSpeed = 60;
    private const double GentleBraking = 5;
    private const double Headway = 1.4;

    public double Arc { get; private set; } = double.NaN;
    public double Speed { get; private set; }

    public void Restart() { Arc = double.NaN; Speed = 0; }

    public TrailPoint Step(BotTrail trail, double gapMeters, double dt)
    {
        double target = Math.Max(trail.Start, trail.Length - gapMeters);
        if (double.IsNaN(Arc) || Arc < trail.Start || Arc > trail.Length) { Arc = Math.Min(target, trail.Length); Speed = 0; }
        double room = target - Arc;
        // A steady braking ends in a full stop. A speed proportional to the distance would creep for seconds.
        double cruise = Math.Max(room / Headway, Math.Sqrt(2 * GentleBraking * Math.Max(0, room)));
        double wanted = room < 0.3 ? 0 : Math.Min(MaxSpeed, Math.Min(cruise, Math.Sqrt(2 * MaxBraking * room)));
        Speed = Math.Max(0, Math.Clamp(wanted, Speed - MaxBraking * dt, Speed + MaxAcceleration * dt));
        Arc = Math.Min(trail.Length, Arc + Speed * dt);
        return trail.At(Arc);
    }
}
