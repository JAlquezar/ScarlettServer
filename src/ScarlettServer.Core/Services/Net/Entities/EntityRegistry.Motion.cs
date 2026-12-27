namespace ScarlettServer.Services.Net;

/// <summary>
/// How players move. On a highway the distance alone says little: in two seconds what comes from 200 meters away is here, and what is
/// beside a player is a hundred meters behind. What is chosen by distance is chosen by where it is going to be.
/// </summary>
public sealed partial class EntityRegistry
{
    private const double SoonSeconds = 2, SlowSpeed = 5, FastSpeed = 12, FastestSpeed = 130;
    private const int SpeedSampleMs = 50, SpeedSmoothMs = 300, SpeedForgetMs = 2000;

    /// <summary>From the positions that arrive. A jump from one place to another is not speed.</summary>
    private static void Measure(Peer p, double x, double y, long nowMs)
    {
        long ms = nowMs - p.MeasuredMs;
        if (p.MeasuredMs != 0 && ms < SpeedSampleMs) return;
        double vx = 0, vy = 0;
        if (p.MeasuredMs != 0 && ms <= SpeedForgetMs)
        {
            vx = (x - p.MeasuredX) * 1000 / ms;
            vy = (y - p.MeasuredY) * 1000 / ms;
        }
        bool jumped = Math.Sqrt(vx * vx + vy * vy) > FastestSpeed;
        double share = Math.Min(1, ms / (double)SpeedSmoothMs);
        p.VelX = jumped ? 0 : p.VelX + (vx - p.VelX) * share;
        p.VelY = jumped ? 0 : p.VelY + (vy - p.VelY) * share;
        (p.MeasuredX, p.MeasuredY, p.MeasuredMs) = (x, y, nowMs);
    }

    /// <summary>How far that is from a player, counting where both will be in a moment. What comes is nearer than it looks.</summary>
    private static double Soon(double x, double y, double z, double velX, double velY, Peer p)
    {
        double dx = x - p.X, dy = y - p.Y, dz = z - p.Z, vx = velX - p.VelX, vy = velY - p.VelY;
        double fast = vx * vx + vy * vy, coming = -(dx * vx + dy * vy);
        if (fast < SlowSpeed * SlowSpeed) return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        double when = coming <= 0 ? SoonSeconds : Math.Min(SoonSeconds, coming / fast);
        dx += vx * when;
        dy += vy * when;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static double Soon(Entity e, Peer p) => Soon(e.X, e.Y, e.Z, e.VelX, e.VelY, p);

    /// <summary>The same from whoever they watch, when that one is nearer.</summary>
    private double SeenSoonAt(Entity e, Peer p)
    {
        double own = Soon(e, p);
        return p.Watched is { } id && _peers.TryGetValue(id, out Peer? other) && other.Bucket == p.Bucket ? Math.Min(own, Soon(e, other)) : own;
    }

    /// <summary>Where a player is, and at speed also where they are going to be.</summary>
    private static IEnumerable<(double X, double Y)> WayOf(Peer p)
    {
        yield return (p.X, p.Y);
        if (p.Speed < FastSpeed) yield break;
        yield return (p.X + p.VelX * SoonSeconds / 2, p.Y + p.VelY * SoonSeconds / 2);
        yield return (p.X + p.VelX * SoonSeconds, p.Y + p.VelY * SoonSeconds);
    }
}
