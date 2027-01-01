using System.Collections.Concurrent;
using System.Diagnostics;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.LoadTest;

/// <summary>One simulated client of the load test: it drives in circles and writes down what it hears.</summary>
internal sealed class UdpLoadPlayer
{
    private const double TurnRate = 0.4;
    /// <summary>Whoever is closer than this must be heard at the full rate, whatever the server saves on the others.</summary>
    public const double NearMeters = 60;
    /// <summary>With the full synchronization, everybody jumps, fights or reloads this often: more than in a normal game.</summary>
    private const int ActEveryMs = 250;

    private readonly double _centerX, _centerY, _radius, _phase;
    private readonly ConcurrentDictionary<uint, long> _sentAt = new();
    private readonly Dictionary<string, long> _lastNearTicks = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private double _x, _y;
    private uint _sequence, _act;
    private long _askAtMs, _actAtMs;
    private Snet2Tlv? _answer;
    private bool _live;
    private long _pingAtMs, _reportAtMs, _bytesTold;
    private (long Arrived, long Sent) _told;
    private double _rttMs, _leastRttMs = double.MaxValue;
    private readonly bool _stands;

    public UdpLoadPlayer(int index, string id, Snet2UdpClient link, UdpLoadOptions options)
    {
        Id = id;
        Link = link;
        Entities = new EntityClient(id) { CreateDelayMs = 100, OnPermit = (_, permit) => Car = permit.NetId };
        _radius = 20 + index % 8 * 5;
        _phase = index * 0.7;
        _stands = options.Walk && index % 2 == 1;
        if (!options.Spread) return;
        int columns = (int)Math.Ceiling(Math.Sqrt(options.Clients * 2.0));
        (_centerX, _centerY) = (index % columns * UdpLoadOptions.SpreadMeters, index / columns * UdpLoadOptions.SpreadMeters);
    }

    public string Id { get; }
    public Snet2UdpClient Link { get; }
    public EntityClient Entities { get; }
    public uint Car { get; private set; }
    public List<double> DelaysMs { get; } = [];
    /// <summary>Time between two movements of the same player while it is near.</summary>
    public List<double> NearGapsMs { get; } = [];
    /// <summary>Actions of the others that arrived.</summary>
    public long ActsHeard { get; private set; }
    public long PosturesHeard { get; private set; }
    public HashSet<string> Heard { get; } = new(StringComparer.Ordinal);

    public bool Sees(UdpLoadPlayer other, double meters)
    {
        double dx = _centerX - other._centerX, dy = _centerY - other._centerY;
        return Math.Sqrt(dx * dx + dy * dy) + _radius + other._radius <= meters;
    }

    public async Task PlayAsync(IReadOnlyDictionary<string, UdpLoadPlayer> all, Stopwatch clock, Func<bool> measuring, UdpLoadOptions options, CancellationToken ct)
    {
        // Reading on its own: waiting for the next step would add the timer of the system to every delay.
        Task reading = Task.Run(async () =>
        {
            await foreach (Snet2Tlv tlv in Link.Inbox.ReadAllAsync(ct))
                lock (_gate) Receive(tlv, all, measuring());
        }, ct);
        double next = clock.Elapsed.TotalMilliseconds;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                next += options.StepMs;
                List<(Snet2Tlv Tlv, bool Reliable)> output;
                lock (_gate) output = Step(clock, options);
                await Link.SendAsync(output, ct);
                await Task.Delay((int)Math.Max(1, next - clock.Elapsed.TotalMilliseconds), ct);
            }
            await reading;
        }
        catch (OperationCanceledException) { /* end of the test */ }
    }

    private void Receive(Snet2Tlv tlv, IReadOnlyDictionary<string, UdpLoadPlayer> all, bool measuring)
    {
        if (tlv.Tag == (byte)Snet2Tag.LiveHello && Snet2LiveWire.TryDecode(tlv.Payload, out LiveHello hello))
        {
            _live = hello.On;
            if (_live) _answer = new Snet2Tlv((byte)Snet2Tag.LiveHello, Snet2LiveWire.Encode(new LiveHello(true, hello.Generation)));
            return;
        }
        if (tlv.Tag == (byte)Snet2Tag.Pong && tlv.Payload.Length >= 8)
        {
            _rttMs = Stopwatch.GetElapsedTime(BitConverter.ToInt64(tlv.Payload)).TotalMilliseconds;
            _leastRttMs = Math.Min(_leastRttMs, _rttMs);
            return;
        }
        if (Entities.OnMessage(tlv, Environment.TickCount64) || !measuring) return;
        if (tlv.Tag == (byte)Snet2Tag.PlayerAct) ActsHeard++;
        if (tlv.Tag == (byte)Snet2Tag.Posture) PosturesHeard++;
        if (tlv.Tag != (byte)Snet2Tag.NodeMovement || !Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv)) return;
        if (!all.TryGetValue(mv.PlayerId, out UdpLoadPlayer? sender) || !sender._sentAt.TryGetValue(mv.Sequence, out long sentTicks)) return;
        long now = Stopwatch.GetTimestamp();
        Heard.Add(mv.PlayerId);
        DelaysMs.Add(Stopwatch.GetElapsedTime(sentTicks, now).TotalMilliseconds);
        double dx = mv.X - _x, dy = mv.Y - _y;
        if (dx * dx + dy * dy > NearMeters * NearMeters) { _lastNearTicks.Remove(mv.PlayerId); return; }
        if (_lastNearTicks.TryGetValue(mv.PlayerId, out long before)) NearGapsMs.Add(Stopwatch.GetElapsedTime(before, now).TotalMilliseconds);
        _lastNearTicks[mv.PlayerId] = now;
    }

    /// <summary>As long as a real one of sixty bones.</summary>
    private byte[] Posture(uint sequence)
    {
        const int Bones = 120, Fine = 20;
        byte[] b = new byte[Snet2BodyPose.HeaderBytes + 4 + (Bones + 7) / 8 + Bones * 4 + Fine];
        BitConverter.TryWriteBytes(b.AsSpan(2), sequence);
        (b[10], b[Snet2BodyPose.HeaderBytes + 1]) = (45, Bones);
        for (int i = 0; i < Fine; i++) b[Snet2BodyPose.HeaderBytes + 4 + i / 8] |= (byte)(1 << i % 8);
        return Snet2BodyPose.Moved(b, _x, _y);
    }

    /// <summary>What a game tells of its line each second.</summary>
    private void SayLine(List<(Snet2Tlv Tlv, bool Reliable)> output, long nowMs)
    {
        if (nowMs >= _pingAtMs)
        {
            _pingAtMs = nowMs + 1000;
            output.Add((new Snet2Tlv((byte)Snet2Tag.Ping, BitConverter.GetBytes(Stopwatch.GetTimestamp())), false));
        }
        if (nowMs < _reportAtMs || _rttMs <= 0) return;
        _reportAtMs = nowMs + 1000;
        (long Arrived, long Sent) now = Link.PacketCounters;
        long sent = now.Sent - _told.Sent, lost = Math.Max(0, sent - (now.Arrived - _told.Arrived)), bytes = Link.BytesReceived;
        output.Add((new Snet2Tlv((byte)Snet2Tag.LinkReport, new LinkReport((ushort)(sent > 0 ? lost * 1000 / sent : 0), (ushort)Math.Min(60_000, _rttMs), (ushort)Math.Min(60_000, _leastRttMs), (uint)(bytes - _bytesTold)).Encode()), false));
        (_told, _bytesTold) = (now, bytes);
    }

    private List<(Snet2Tlv Tlv, bool Reliable)> Step(Stopwatch clock, UdpLoadOptions options)
    {
        double angle = _phase + (_stands ? 0 : clock.Elapsed.TotalSeconds * TurnRate * (options.Walk ? 0.25 : 1));
        _x = _centerX + Math.Cos(angle) * _radius;
        _y = _centerY + Math.Sin(angle) * _radius;
        double speed = _stands ? 0 : _radius * TurnRate * (options.Walk ? 0.25 : 1), vx = -Math.Sin(angle) * speed, vy = Math.Cos(angle) * speed;
        long nowMs = Environment.TickCount64;
        if (!options.Walk && Car == 0 && options.Entities != EntityAuthorityMode.Off && Entities.Mode != EntityAuthorityMode.Off && nowMs >= _askAtMs)
        {
            // The first time it only accepts the registry: the server ignores a request that arrives before that answer.
            if (_askAtMs != 0) Entities.RequestSpawn(0x1234, _x, _y, 5, 0);
            _askAtMs = nowMs + 500;
        }
        if (Car != 0) Entities.SetPose(Car, _x, _y, 5, angle, vx, vy);
        uint sequence = ++_sequence;
        _sentAt[sequence] = Stopwatch.GetTimestamp();
        var node = new Snet2MovementNode(Id, sequence, _x, _y, 5, angle, vx, vy, 0, 1, 0, 0, 0,
            Car != 0 ? 0 : -1, Car, Car != 0 ? 0x1234UL : 0UL, 1, 0, 200, 0, 0, 0f, 0f, 0, 0);
        List<(Snet2Tlv Tlv, bool Reliable)> output = Entities.Step(nowMs);
        output.Insert(0, (new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(node)), false));
        if (options.Walk && _live && (!_stands || sequence % 10 == 0) && sequence % 2 == 0) output.Add((new Snet2Tlv((byte)Snet2Tag.Posture, Posture(sequence)), false));
        SayLine(output, nowMs);
        if (_answer is { } answer) output.Add((answer, true));
        _answer = null;
        if (_live && nowMs >= _actAtMs)
        {
            _actAtMs = nowMs + ActEveryMs;
            _act++;
            output.Add((new Snet2Tlv((byte)Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Seq = _act, Jumps = (byte)_act, X = _x, Y = _y, Z = 5 })), false));
        }
        return output;
    }
}
