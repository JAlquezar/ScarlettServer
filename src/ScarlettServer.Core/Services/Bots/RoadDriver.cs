namespace ScarlettServer.Services;

/// <summary>
/// Drives up and down a known road. The car faces one way: it goes out in a forward gear and comes back in reverse, so
/// it never turns on the spot. It slows down before the bends and always moves from where it was.
/// </summary>
public sealed class RoadDriver
{
    private const double Acceleration = 3.5;
    private const double Braking = 8;
    private const double SideGrip = 4.5;
    private const double ReverseSpeed = 5;
    private const int RestMs = 1200;

    private int _direction = 1;
    private long _restUntilMs;

    public BotTrail? Road { get; private set; }
    public double Arc { get; private set; }
    /// <summary>Along the road, in m/s. Negative towards its start.</summary>
    public double Speed { get; private set; }
    /// <summary>1 when it goes towards the end of the road, -1 when it comes back.</summary>
    public int Heading => _direction;
    /// <summary>1 when the car faces the end of the road, -1 when it faces the start.</summary>
    public int Facing { get; private set; } = 1;

    public void Begin(BotTrail road, double arc, int facing)
    {
        (Road, Arc, Speed, _restUntilMs) = (road, arc, 0, 0);
        Facing = _direction = facing;
    }

    public void Forget() => (Road, Speed) = (null, 0);

    /// <summary>Position now, facing the way of the car, with the slope of the road.</summary>
    public TrailPoint Pose()
    {
        if (Road is null) return default;
        (double x, double y, double slope) = Road.Direction(Arc, 1.5);
        return Road.At(Arc) with { Yaw = Math.Atan2(-x * Facing, y * Facing), Pitch = slope * Facing, Roll = 0 };
    }

    /// <summary>Speed as a vector. In reverse it is opposite to where the car looks.</summary>
    public (double X, double Y) Velocity()
    {
        if (Road is null || Speed == 0) return (0, 0);
        (double x, double y, _) = Road.Direction(Arc, 1.5);
        return (x * Speed, y * Speed);
    }

    /// <summary>Moves between two points of the road. <paramref name="hold"/> brakes and waits.</summary>
    public void Step(double low, double high, double maxSpeed, bool hold, long nowMs, double dt)
    {
        if (Road is null) return;
        double target = _direction > 0 ? high : low, room = (target - Arc) * _direction;
        if (room < 0.5 && Math.Abs(Speed) < 0.2 && !hold && high - low > 6)
        {
            if (_restUntilMs == 0) _restUntilMs = nowMs + RestMs;
            else if (nowMs >= _restUntilMs) (_direction, _restUntilMs) = (-_direction, 0);
        }
        double wanted = 0;
        if (!hold && room > 0.5)
        {
            wanted = Math.Min(_direction == Facing ? maxSpeed : ReverseSpeed, Math.Sqrt(2 * 2.5 * room));
            for (double ahead = 0; ahead <= 24; ahead += 4) wanted = Math.Min(wanted, SpeedForBend(Arc + ahead * _direction, ahead));
        }
        double now = Speed * _direction;
        now = Math.Max(0, Math.Clamp(wanted, now - Braking * dt, now + Acceleration * dt));
        if (now < 0.05 && wanted == 0) now = 0;
        Speed = now * _direction;
        Arc = Math.Clamp(Arc + Speed * dt, Road.Start, Road.Length);
    }

    private double SpeedForBend(double arc, double metersAhead)
    {
        (double ax, double ay, _) = Road!.Direction(arc - 2, 1.5);
        (double bx, double by, _) = Road.Direction(arc + 2, 1.5);
        double turn = Math.Abs(Math.Atan2(ax * by - ay * bx, ax * bx + ay * by));
        return turn < 0.02 ? double.MaxValue : Math.Sqrt(Math.Max(2.5, SideGrip * 4 / turn) + 2 * 2.5 * metersAhead);
    }
}
