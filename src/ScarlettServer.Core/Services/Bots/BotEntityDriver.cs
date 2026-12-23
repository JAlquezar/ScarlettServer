using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>What a bot does with registered vehicles. It uses the same messages as a player.</summary>
internal sealed class BotEntityDriver
{
    private const int AskAgainMs = 800;
    private readonly Action<string> _log;
    private uint _sessionId;
    private long _nextAskMs;
    private bool _waiting;

    public BotEntityDriver(string botId, string name, Action<string> log)
    {
        _log = log;
        Entities = new EntityClient(botId) { CreateDelayMs = 100, OnPermit = OnPermit };
        Entities.OnDamage = (car, hit) =>
        {
            car.Health = Math.Max(0, car.Health - hit.Amount);
            _log($"Bot '{name}': 0x{car.NetId:x8} hit by {hit.AttackerId} ({hit.Kind} {hit.Amount}), {car.Health} left");
        };
        Mirror = new BotMirror(Entities);
        Rescue = new BotRescue(botId, name, log);
        Double = new BotDouble(botId, Entities) { TwinOf = source => source == Repeated ? Car : Mirror.TwinOf(source) };
    }

    public EntityClient Entities { get; }
    public BotMirror Mirror { get; }
    public BotRescue Rescue { get; }
    public BotDouble Double { get; }
    /// <summary>The car of the player, when the car of this bot is its double.</summary>
    public uint Repeated { get; set; }
    public bool Active => Entities.Mode != EntityAuthorityMode.Off;
    public uint Car { get; private set; }
    public bool OwnsCar => Car != 0 && Entities.Owns(Car);

    public void Read(Snet2UdpClient link, long nowMs)
    {
        if (link.SessionId != _sessionId)
        {
            _sessionId = link.SessionId;
            Entities.OnNewSession(nowMs);
            Double.OnNewSession();
        }
        while (link.Inbox.TryRead(out Snet2Tlv tlv))
        {
            Entities.OnMessage(tlv, nowMs);
            Rescue.OnMessage(tlv, nowMs);
            Double.OnMessage(tlv, nowMs);
        }
        if (Car != 0 && !Entities.Copies.ContainsKey(Car)) Car = 0;
    }

    /// <summary>Asks for a car where the bot is. The answer arrives a few steps later.</summary>
    public void EnsureCar(ulong model, TrailPoint at, long nowMs)
    {
        if (Car != 0 || (_waiting && nowMs < _nextAskMs) || nowMs < _nextAskMs) return;
        _waiting = true;
        _nextAskMs = nowMs + AskAgainMs;
        Entities.RequestSpawn(model, at.X, at.Y, at.Z, at.Yaw);
    }

    /// <summary>Lets go of the car: whoever sits in it becomes the owner.</summary>
    public void ForgetCar() => Car = 0;

    public void Place(TrailPoint p, double vx, double vy)
    {
        if (!OwnsCar) return;
        EntityClient.Copy car = Entities.Copies[Car];
        (car.Pitch, car.Roll) = (p.Pitch, p.Roll);
        Entities.SetPose(Car, p.X, p.Y, p.Z, p.Yaw, vx, vy);
    }

    private void OnPermit(Snet2EntitySpawnReq req, Snet2SpawnPermit permit)
    {
        if (Mirror.OnPermit(req, permit)) return;
        _waiting = false;
        if (permit.Result == Snet2SpawnPermitResult.Granted)
        {
            // A late answer to an earlier request: one car is enough.
            if (Car != 0 && Car != permit.NetId) Entities.Report(permit.NetId, Snet2EntityStateKind.Gone);
            else Car = permit.NetId;
        }
        else _log($"Vehicle refused: {permit.Result}");
    }
}
