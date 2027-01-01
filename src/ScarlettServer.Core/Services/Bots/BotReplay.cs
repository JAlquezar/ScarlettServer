using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>A stretch of a route inside of one car, with the place of that car in its list.</summary>
public readonly record struct RouteRide(uint Car, ulong Model, int From, int To)
{
    /// <summary>Two places of the car further apart than this are two stretches: the player got out in between.</summary>
    private const int ApartMs = 1000;

    public static List<RouteRide> Of(IReadOnlyList<RouteCar> cars)
    {
        var rides = new List<RouteRide>();
        for (int i = 0, from = 0; i < cars.Count; i++)
        {
            if (i + 1 < cars.Count && cars[i + 1].Id == cars[i].Id && cars[i + 1].AtMs - cars[i].AtMs <= ApartMs) continue;
            rides.Add(new RouteRide(cars[i].Id, cars[i].Model, from, i));
            from = i + 1;
        }
        return rides;
    }
}

/// <summary>
/// Plays a route again. It gives the double of a bot what the player said then, each thing at its moment, with the numbers and the
/// clock going on from one time to the next: whoever sees it would take for old what begins to count again.
/// </summary>
public sealed class BotReplay
{
    private const int LongestStepMs = 250;
    private readonly BotRoute _route;
    private readonly List<RouteRide> _rides;
    private readonly int _restMs;
    private int _next;
    private long _at, _lastMs;
    private uint _recorded, _poses, _events = (uint)Random.Shared.Next(1, int.MaxValue);
    private LivePlayerAct? _act;
    private byte _jumps, _climbs, _reloads, _strikes;

    public BotReplay(string name, BotRoute route, bool once, int restMs = 3000)
    {
        (Name, _route, Once, _restMs) = (name, route, once, restMs);
        _rides = RouteRide.Of(route.Cars);
        foreach (RouteStep s in route.Steps)
        {
            if (StampOf(s) is not (> 0 and uint stamp)) continue;
            _recorded = stamp - (uint)s.AtMs;
            break;
        }
    }

    public string Name { get; }
    public bool Once { get; }
    public int Times { get; private set; }
    public TrailPoint Start => _route.Start;
    /// <summary>The clock stands still: the car that it needs is not there yet.</summary>
    public bool Waits { get; set; }
    public long AtMs => _at;
    public bool Over => _at > _route.LengthMs;

    public void Step(BotDouble body, long nowMs)
    {
        if (_lastMs != 0 && !Waits) _at += Math.Min(LongestStepMs, nowMs - _lastMs);
        _lastMs = nowMs;
        for (; _next < _route.Steps.Count && _route.Steps[_next].AtMs <= _at; _next++)
            if (_route.Steps[_next].Tag != BotRoute.CarTag) body.OnMessage(AsNew(_route.Steps[_next], nowMs), nowMs);
        if (_at <= _route.LengthMs + _restMs || (Once && Times > 0)) return;
        Times++;
        if (Once) return;
        (_at, _next, _act) = (0, 0, null);
    }

    /// <summary>The stretch of now, or the one that comes next if it begins beside the bot. Otherwise the last one: its car stays there.</summary>
    public RouteRide? Ride(TrailPoint bot, double besideMeters)
    {
        RouteRide? last = null;
        foreach (RouteRide r in _rides)
        {
            RouteCar first = _route.Cars[r.From];
            if (first.AtMs <= _at) { last = r; continue; }
            return Math.Abs(first.At.X - bot.X) + Math.Abs(first.At.Y - bot.Y) < besideMeters ? r : last;
        }
        return last;
    }

    public bool IsInside(RouteRide r) => _at >= _route.Cars[r.From].AtMs && _at <= _route.Cars[r.To].AtMs;

    /// <summary>Where the car of that stretch is now. Before it and after it, where it was found and where it was left.</summary>
    public RouteCar CarOf(RouteRide r)
    {
        int low = r.From, high = r.To;
        if (_at <= _route.Cars[low].AtMs) return _route.Cars[low] with { Vx = 0, Vy = 0 };
        if (_at >= _route.Cars[high].AtMs) return _route.Cars[high] with { Vx = 0, Vy = 0 };
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (_route.Cars[mid].AtMs <= _at) low = mid; else high = mid;
        }
        RouteCar a = _route.Cars[low], b = _route.Cars[high];
        double t = (double)(_at - a.AtMs) / Math.Max(1, b.AtMs - a.AtMs);
        return a with { At = TrailPoint.Between(a.At, b.At, t), Vx = a.Vx + (b.Vx - a.Vx) * t, Vy = a.Vy + (b.Vy - a.Vy) * t };
    }

    private static uint StampOf(RouteStep s) => (Snet2Tag)s.Tag switch
    {
        Snet2Tag.NodeMovement when Snet2NodeCodecs.TryDecodeMovement(s.Payload, out Snet2MovementNode m) => m.StampMs,
        Snet2Tag.Posture when Snet2BodyPose.TryRead(s.Payload, out BodyPoseHeader h) => h.StampMs,
        _ => 0,
    };

    private Snet2Tlv AsNew(RouteStep s, long nowMs)
    {
        uint Stamp(uint then) => then == 0 ? 0 : then - _recorded + (uint)(nowMs - _at);
        byte[] payload = s.Payload;
        switch ((Snet2Tag)s.Tag)
        {
            case Snet2Tag.NodeMovement when Snet2NodeCodecs.TryDecodeMovement(payload, out Snet2MovementNode m):
                payload = Snet2NodeCodecs.EncodeMovement(m with { StampMs = Stamp(m.StampMs) });
                break;
            case Snet2Tag.Posture when Snet2BodyPose.TryRead(payload, out BodyPoseHeader h):
                payload = Snet2BodyPose.At(payload, ++_poses, Stamp(h.StampMs));
                break;
            case Snet2Tag.WorldEvent when Snet2LiveWire.TryDecode(payload, out LiveWorldEvent e):
                payload = Snet2LiveWire.Encode(e with { Id = ++_events });
                break;
            case Snet2Tag.PlayerAct when Snet2LiveWire.TryDecode(payload, out LivePlayerAct act):
                payload = Snet2LiveWire.Encode(Counted(act));
                break;
        }
        return new Snet2Tlv(s.Tag, payload);
    }

    /// <summary>A jump is one more in a count, so the count does not go back when the route begins again.</summary>
    private LivePlayerAct Counted(LivePlayerAct act)
    {
        LivePlayerAct before = _act ?? act;
        _act = act;
        _jumps += (byte)(act.Jumps - before.Jumps);
        _climbs += (byte)(act.Climbs - before.Climbs);
        _reloads += (byte)(act.Reloads - before.Reloads);
        _strikes += (byte)(act.Strikes - before.Strikes);
        return act with { Jumps = _jumps, Climbs = _climbs, Reloads = _reloads, Strikes = _strikes };
    }
}
