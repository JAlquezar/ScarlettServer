namespace ScarlettServer.Services;

/// <summary>
/// A bot on foot. It has a place of its own and covers the distance at a human speed, and the speed that it declares is
/// the one it really has. A bot glued to the player with speed zero is seen floating and jumping.
/// </summary>
public sealed class BotWalker
{
    public const double RunSpeed = 6.5;
    /// <summary>Farther than this it does not run: it appears once next to the player.</summary>
    public const double RelocateMeters = 40;
    private const double StartMeters = 1.0;
    private const double StopMeters = 0.2;
    private const double Acceleration = 7;
    private const double Braking = 9;
    private const double TurnPerSecond = 7;

    private bool _moving;

    public bool Placed { get; private set; }
    public TrailPoint At { get; private set; }
    public double Speed { get; private set; }
    public double Vx { get; private set; }
    public double Vy { get; private set; }

    public void Place(TrailPoint p)
    {
        At = p with { Pitch = 0, Roll = 0 };
        (Placed, _moving, Speed, Vx, Vy) = (true, false, 0, 0, 0);
    }

    public void Stand() => (_moving, Speed, Vx, Vy) = (false, 0, 0, 0);

    /// <param name="to">Where to go. Its yaw is where to look once there.</param>
    /// <param name="keepGoing">The target moves on before the bot gets there, so it does not brake.</param>
    public void Step(TrailPoint to, double maxSpeed, double dt, bool keepGoing = false)
    {
        double dx = to.X - At.X, dy = to.Y - At.Y, dz = to.Z - At.Z;
        double room = Math.Sqrt(dx * dx + dy * dy);
        if (!Placed || room > RelocateMeters || Math.Abs(dz) > RelocateMeters / 2) { Place(to); return; }
        _moving = keepGoing || room > (_moving ? StopMeters : StartMeters);
        if (!_moving)
        {
            Stand();
            At = At with { Yaw = TurnTo(At.Yaw, to.Yaw, dt) };
            return;
        }
        double wanted = keepGoing ? maxSpeed : Math.Min(maxSpeed, Math.Max(0.6, Math.Sqrt(2 * 3 * room)));
        Speed = Math.Clamp(wanted, Speed - Braking * dt, Speed + Acceleration * dt);
        double step = Math.Min(room, Speed * dt), part = room < 1e-6 ? 0 : step / room;
        (Vx, Vy) = (dx * part / dt, dy * part / dt);
        At = new TrailPoint(At.X + dx * part, At.Y + dy * part, At.Z + dz * part, TurnTo(At.Yaw, Math.Atan2(-dx, dy), dt), 0, 0);
    }

    private static double TurnTo(double from, double to, double dt)
    {
        double d = Math.IEEERemainder(to - from, Math.PI * 2);
        return Math.IEEERemainder(from + Math.Clamp(d, -TurnPerSecond * dt, TurnPerSecond * dt), Math.PI * 2);
    }
}
