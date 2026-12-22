using System.Net;

namespace ScarlettServer.Services.Net.Simulation;

/// <summary>A simulated player: walks, drives, creates traffic like the game does, and talks SNET2 for real.</summary>
public sealed class EntitySimPlayer
{
    public const int MaxSpeed = 30;
    private const int MovementMs = 50;
    private const int TrafficMs = 400;
    private const int TrafficTarget = 10;
    private const int PedTarget = 6;
    private const double GameRemovesTrafficMeters = 230;

    private readonly EntitySimulator _sim;
    private readonly Random _rng;
    private readonly byte[] _seed;
    private Snet2ClientSession? _session;
    private long _nextMovementMs, _nextTrafficMs, _lastReceivedMs, _nextHelloMs;
    private uint _movementSeq;

    internal EntitySimPlayer(EntitySimulator sim, string id, int index, double x, double y)
    {
        _sim = sim;
        _rng = new Random(sim.Seed * 7919 + index);
        Id = id;
        X = x;
        Y = y;
        EndPoint = new IPEndPoint(IPAddress.Loopback, 41000 + index);
        (_seed, byte[] pub) = Snet2Ed25519.GenerateKeyPair();
        SessionKey = pub;
        Entities = new EntityClient(id)
        {
            CreateDelayMs = 150 + 40 * (index % 6),
            OnPermit = OnPermit,
            OnDenied = OnDenied,
            OnDamage = (copy, hit) => copy.Health = Math.Max(0, copy.Health - hit.Amount),
        };
    }

    public string Id { get; }
    public IPEndPoint EndPoint { get; }
    public byte[] SessionKey { get; }
    public EntityClient Entities { get; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public double VelX { get; private set; }
    public double VelY { get; private set; }
    public int Seat { get; private set; } = -1;
    public uint VehicleNetId { get; private set; }
    public bool Online { get; private set; }
    /// <summary>The network is cut but the game goes on.</summary>
    public bool Cut { get; set; }
    public long LastCutMs { get; private set; }
    public bool Connected => _session is { IsConnected: true };
    public int Denials { get; private set; }
    public int SpawnsRefused { get; private set; }
    public double FailRate { get; set; }
    private bool _wantsCar;

    public void Join(long nowMs)
    {
        Online = true;
        string token = $"tok-{Id}-{nowMs}";
        _sim.Sessions.Grant(token, Id, Id, SessionKey);
        _session = new Snet2ClientSession(Id, token, _seed);
        _nextHelloMs = nowMs;
        _lastReceivedMs = nowMs;
    }

    public void Leave()
    {
        Online = false;
        _session = null;
        Seat = -1;
        VehicleNetId = 0;
        VelX = VelY = 0;
        _sim.RemoveFromServer(Id);
        foreach (uint id in Entities.Copies.Keys.ToList()) Entities.Report(id, Snet2EntityStateKind.Gone);
        Entities.Step(0);
    }

    public void Teleport(double x, double y) { X = x; Y = y; }

    public void Move(double vx, double vy) { VelX = vx; VelY = vy; }

    /// <summary>Gets in a car that only exists in its game and asks to register it.</summary>
    public void TakeOwnCar()
    {
        if (Seat >= 0) return;
        _wantsCar = true;
        Entities.RequestSpawn(0x6A1BDC92UL + (ulong)_rng.Next(1, 50), X, Y, 5, 0);
    }

    public bool Enter(uint netId, int seat)
    {
        if (Seat >= 0 || !Entities.Copies.TryGetValue(netId, out EntityClient.Copy? c) || !c.Ready) return false;
        X = c.X;
        Y = c.Y;
        VelX = VelY = 0;
        Seat = seat;
        VehicleNetId = netId;
        return true;
    }

    public void Exit()
    {
        if (Seat == 0 && Entities.Owns(VehicleNetId)) Entities.SetPose(VehicleNetId, X, Y, 5, 0, 0, 0);
        Seat = -1;
        VehicleNetId = 0;
        VelX = VelY = 0;
        _wantsCar = false;
    }

    private void OnPermit(Snet2EntitySpawnReq req, Snet2SpawnPermit permit)
    {
        if (permit.Result != Snet2SpawnPermitResult.Granted) SpawnsRefused++;
        if (req.Origin == Snet2EntityOrigin.Player)
        {
            if (permit.Result == Snet2SpawnPermitResult.Granted && _wantsCar && Seat < 0)
            {
                Seat = 0;
                VehicleNetId = permit.NetId;
            }
            _wantsCar = false;
            return;
        }
        if (permit.Result != Snet2SpawnPermitResult.Granted) return;
        double angle = _rng.NextDouble() * Math.PI * 2;
        double speed = req.Kind == Snet2EntityKind.Ped ? 1.4 : 11;
        if ((req.Flags & (ushort)Snet2SpawnFlags.Seated) == 0)
            Entities.SetPose(permit.NetId, req.X, req.Y, 5, angle, Math.Cos(angle) * speed, Math.Sin(angle) * speed);
    }

    private void OnDenied(uint netId)
    {
        Denials++;
        if (Seat >= 0 && VehicleNetId == netId) Exit();
    }

    /// <summary>State of the connection, to tell a wrong decision from a message that never arrived.</summary>
    public string DescribeLink(Snet2ServerSession? server, long nowMs) => _session is null ? "offline"
        : $"session={_session.SessionId:x} server={server?.SessionId ?? 0:x} silentMs={nowMs - _lastReceivedMs} in[{_session.Lane0.Describe()}] out[{server?.Lane0.Describe()}]";

    internal void OnDatagram(byte[] raw, long nowMs)
    {
        if (_session is null || Cut) return;
        bool before = _session.IsConnected;
        var replies = new List<byte[]>();
        List<Snet2Tlv> messages = _session.OnDatagram(raw, nowMs, replies);
        if (!before && _session.IsConnected) Entities.OnNewSession(nowMs);
        if (messages.Count > 0) _lastReceivedMs = nowMs;
        foreach (byte[] reply in replies) _sim.SendFrom(this, reply);
        foreach (Snet2Tlv tlv in messages) Entities.OnMessage(tlv, nowMs);
    }

    internal void Step(long nowMs, double dt)
    {
        if (!Online || _session is null) return;
        Simulate(nowMs, dt);
        if (Cut) { LastCutMs = nowMs; return; }
        if (!_session.IsConnected || nowMs - _lastReceivedMs > 8000)
        {
            if (nowMs < _nextHelloMs) return;
            _nextHelloMs = nowMs + 700;
            if (_session.IsConnected) _session.Restart();
            _lastReceivedMs = nowMs;
            _sim.SendFrom(this, _session.BuildHello());
            return;
        }

        List<(Snet2Tlv Tlv, bool Reliable)> output = Entities.Step(nowMs);
        if (nowMs >= _nextMovementMs)
        {
            _nextMovementMs = nowMs + MovementMs;
            output.Add((new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode(
                Id, ++_movementSeq, X, Y, 5, 0, VelX, VelY, 0, 1, 0, 0, 0, Seat, VehicleNetId, Seat >= 0 ? 1UL : 0UL, 1, 0, 200, 0, 0, 0f, 0f, 0, 0))), false));
        }
        foreach ((Snet2Tlv tlv, _) in output.Where(m => m.Reliable)) _session.Lane0.EnqueueSend(tlv.Tag, tlv.Payload);
        foreach (byte[] packet in _session.SealReliableDue(nowMs)) _sim.SendFrom(this, packet);
        foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(output.Where(m => !m.Reliable).Select(m => m.Tlv).ToList()))
            _sim.SendFrom(this, _session.Seal(packet));
    }

    private void Simulate(long nowMs, double dt)
    {
        if (Seat > 0 && Entities.Copies.TryGetValue(VehicleNetId, out EntityClient.Copy? ride)) { X = ride.X; Y = ride.Y; }
        else { X += VelX * dt; Y += VelY * dt; }

        if (Seat >= 0 && !Entities.Copies.ContainsKey(VehicleNetId)) Exit();
        foreach (EntityClient.Copy c in Entities.Copies.Values.ToList())
        {
            if (!c.Ready && FailRate > 0 && nowMs >= c.ReadyAtMs && _rng.NextDouble() < FailRate)
            {
                Entities.Report(c.NetId, Snet2EntityStateKind.Failed);
                continue;
            }
            if (!c.Ready || !Entities.IsMine(c)) continue;
            if (Seat == 0 && VehicleNetId == c.NetId) Entities.SetPose(c.NetId, X, Y, 5, Math.Atan2(-VelX, VelY), VelX, VelY);
            else if (c.Origin == Snet2EntityOrigin.Player) Entities.SetPose(c.NetId, c.X, c.Y, c.Z, c.Yaw, 0, 0);
            else Entities.SetPose(c.NetId, c.X + c.VelX * dt, c.Y + c.VelY * dt, c.Z, c.Yaw, c.VelX, c.VelY);
        }
        if (nowMs < _nextTrafficMs) return;
        _nextTrafficMs = nowMs + TrafficMs;
        SimulateTraffic();
    }

    private void SimulateTraffic()
    {
        foreach (EntityClient.Copy c in Entities.Copies.Values.Where(c => c.Origin == Snet2EntityOrigin.Ambient && Entities.IsMine(c)).ToList())
        {
            double dx = c.X - X, dy = c.Y - Y;
            if (dx * dx + dy * dy > GameRemovesTrafficMeters * GameRemovesTrafficMeters) Entities.Report(c.NetId, Snet2EntityStateKind.Gone);
        }
        if (!Entities.ShareAmbient || Entities.OwnCells.Count == 0 || Entities.Mode < EntityAuthorityMode.Traffic) return;

        TryAddTraffic(Snet2EntityKind.Vehicle, TrafficTarget);
        if (Entities.Mode == EntityAuthorityMode.All) TryAddTraffic(Snet2EntityKind.Ped, PedTarget);
    }

    private void TryAddTraffic(Snet2EntityKind kind, int target)
    {
        int mine = Entities.Copies.Values.Count(c => c.Origin == Snet2EntityOrigin.Ambient && c.Kind == kind && Entities.IsMine(c));
        if (mine >= target) return;
        double angle = _rng.NextDouble() * Math.PI * 2, r = 30 + _rng.NextDouble() * 150;
        double x = X + Math.Cos(angle) * r, y = Y + Math.Sin(angle) * r;
        int size = Entities.CellSizeMeters;
        var cell = new Snet2EntityCell((short)Math.Floor(x / size), (short)Math.Floor(y / size));
        if (Entities.OwnCells.Contains(cell)) Entities.RequestSpawn(0x500UL + (ulong)_rng.Next(1, 90), x, y, 5, angle, Snet2EntityOrigin.Ambient, kind);
    }
}
