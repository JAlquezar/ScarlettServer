namespace ScarlettServer.Services;

public readonly record struct TrailPoint(double X, double Y, double Z, double Yaw, double Pitch, double Roll);

/// <summary>
/// The path that a player has just driven. A bot that follows it always has road under its wheels,
/// although the server knows nothing about the map.
/// </summary>
public sealed class BotTrail
{
    private const double MinStep = 0.4;
    private const double JumpMeters = 60;
    private const double KeepMeters = 600;
    private readonly List<(double Arc, TrailPoint P)> _points = [];

    public double Length => _points.Count == 0 ? 0 : _points[^1].Arc;
    public double Start => _points.Count == 0 ? 0 : _points[0].Arc;

    /// <summary>Returns false when the player jumped somewhere else: the path starts again.</summary>
    public bool Add(TrailPoint p)
    {
        if (_points.Count == 0) { _points.Add((0, p)); return false; }
        (double arc, TrailPoint last) = _points[^1];
        double d = Math.Sqrt((p.X - last.X) * (p.X - last.X) + (p.Y - last.Y) * (p.Y - last.Y) + (p.Z - last.Z) * (p.Z - last.Z));
        if (d > JumpMeters)
        {
            _points.Clear();
            _points.Add((0, p));
            return false;
        }
        if (d < MinStep) return true;
        _points.Add((arc + d, p));
        int old = _points.FindIndex(q => q.Arc >= Length - KeepMeters);
        if (old > 200) _points.RemoveRange(0, old);
        return true;
    }

    public TrailPoint At(double arc)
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
        double t = (arc - a0) / Math.Max(1e-6, b0 - a0);
        return new TrailPoint(
            a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t,
            Turn(a.Yaw, b.Yaw, t, Math.PI * 2), Turn(a.Pitch, b.Pitch, t, 360), Turn(a.Roll, b.Roll, t, 360));
    }

    private static double Turn(double from, double to, double t, double full)
    {
        double d = (to - from) % full;
        if (d > full / 2) d -= full;
        if (d < -full / 2) d += full;
        return from + d * t;
    }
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
