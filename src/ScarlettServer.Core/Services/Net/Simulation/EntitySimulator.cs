using System.Net;

namespace ScarlettServer.Services.Net.Simulation;

public sealed record EntitySimReport(
    int Players, double Seconds, string Mode, int Entities, int MaxAmbient, int EarlyAmbient, int LateAmbient,
    long Transfers, int Returns, long LongestDoubleOwnerMs, long LongestOwnerlessMs, long PosesAccepted, long PosesFromOthers,
    double ErrorP50Meters, double ErrorP95Meters, double LossPercent, int SettleMs, int Refused, IReadOnlyList<string> Problems, IReadOnlyList<string> ReturnDetails)
{
    public bool Ok => Problems.Count == 0;

    public override string ToString() => FormattableString.Invariant(
        $"ENTITY_SIM ok={Ok} players={Players} seconds={Seconds:0} mode={Mode} entities={Entities} ambientMax={MaxAmbient} ambientEarly={EarlyAmbient} ambientLate={LateAmbient} transfers={Transfers} returns={Returns} doubleOwnerMs={LongestDoubleOwnerMs} ownerlessMs={LongestOwnerlessMs} poses={PosesAccepted} notOwner={PosesFromOthers} errP50={ErrorP50Meters:0.00}m errP95={ErrorP95Meters:0.00}m loss={LossPercent:0.0}% settleMs={SettleMs} refused={Refused} problems={Problems.Count}");
}

/// <summary>
/// The real transport and registry with complete clients over a network that loses, delays, repeats and disorders
/// packets. Time is simulated, so the same seed always gives the same decisions.
/// </summary>
public sealed class EntitySimulator
{
    public const int StepMs = 25;
    private const int ReturnWindowMs = 10_000;

    private static readonly IPEndPoint ServerEndPoint = new(IPAddress.Loopback, 27019);
    private readonly ImpairedUdpTransport _net;
    private readonly Snet2ServerTransport _transport;
    private readonly Sink _sink;
    private readonly DeliveryPacer _pacer;
    private readonly List<EntitySimPlayer> _players = [];
    private readonly Dictionary<uint, long> _doubleOwnerSince = [];
    private readonly Dictionary<uint, long> _ownerlessSince = [];
    private readonly Dictionary<uint, List<(long AtMs, string Owner, bool Driver)>> _history = [];
    private readonly List<double> _errors = [];
    private readonly List<int> _ambient = [];
    private readonly Dictionary<string, uint> _sessionOf = [];
    private DateTimeOffset _utc = DateTimeOffset.UnixEpoch.AddYears(56);
    private long _maxDoubleOwnerMs, _maxOwnerlessMs;
    private readonly Dictionary<uint, List<string>> _ownerLog = [];
    private readonly List<string> _returns = [];

    private sealed class Sink(EntitySimulator sim) : ISnet2PacketSink
    {
        public void SendRaw(IPEndPoint remote, ReadOnlyMemory<byte> datagram) => sim._net.Enqueue(ServerEndPoint, remote, datagram.Span, sim.NowMs);
    }

    public EntitySimulator(EntityAuthorityMode mode, ImpairedUdpProfile? profile = null, int seed = 1, EntityRegistryOptions? options = null)
    {
        Seed = seed;
        _net = new ImpairedUdpTransport((profile ?? new ImpairedUdpProfile(60, 40, 0.05, 0.05, 0.03)) with { Seed = seed });
        _transport = new Snet2ServerTransport(new byte[32]) { Authority = Sessions };
        _sink = new Sink(this);
        _pacer = new DeliveryPacer(clock: () => NowMs);
        Registry = new EntityRegistry(options, generationSeed: (uint)seed);
        Registry.SetMode(mode);
        Registry.Log = line =>
        {
            if (!line.StartsWith("owner net=0x", StringComparison.Ordinal)) return;
            uint id = Convert.ToUInt32(line.Substring(12, 8), 16);
            if (!_ownerLog.TryGetValue(id, out List<string>? lines)) _ownerLog[id] = lines = [];
            lines.Add($"{NowMs} {line}");
        };
    }

    public int Seed { get; }
    /// <summary>With delivery by turns, like the option of the server. A step of the simulation is a turn.</summary>
    public bool Batching { get; init; }
    /// <summary>Longest time that a difference between server and clients took to disappear.</summary>
    public int SettleMs { get; private set; }
    public long NowMs { get; private set; } = 100_000;
    public EntityRegistry Registry { get; }
    public InMemorySessionAuthority Sessions { get; } = new();
    public IReadOnlyList<EntitySimPlayer> Players => _players;

    public EntitySimPlayer Join(string id, double x = 0, double y = 0)
    {
        var p = new EntitySimPlayer(this, id, _players.Count, x, y);
        _players.Add(p);
        p.Join(NowMs);
        return p;
    }

    public void SetMode(EntityAuthorityMode mode) => Send(Registry.SetMode(mode));

    internal void SendFrom(EntitySimPlayer p, byte[] datagram) => _net.Enqueue(p.EndPoint, ServerEndPoint, datagram, NowMs);

    internal void RemoveFromServer(string id)
    {
        if (_transport.TryGetSessionByPlayerId(id, out Snet2ServerSession? s) && s is not null) _transport.CloseSession(s);
        Send(Registry.RemovePeer(id, NowMs));
    }

    public void Run(int ms, Action? eachStep = null)
    {
        for (long end = NowMs + ms; NowMs < end;)
        {
            NowMs += StepMs;
            _utc = _utc.AddMilliseconds(StepMs);
            eachStep?.Invoke();
            StepServer();
            foreach (EntitySimPlayer p in _players)
            {
                foreach (QueuedDatagram d in _net.DrainDue(p.EndPoint, NowMs)) p.OnDatagram(d.Payload, NowMs);
                p.Step(NowMs, StepMs / 1000.0);
            }
            if (NowMs % 100 == 0) Observe();
        }
    }

    public void RunUntil(Func<bool> condition, int timeoutMs = 15_000)
    {
        for (long end = NowMs + timeoutMs; NowMs < end && !condition();) Run(StepMs);
        if (!condition()) throw new TimeoutException("The simulation did not reach the expected state. " + Registry.FormatSummary());
    }

    private void Send(EntityOutboundBatch batch) => EntityMessagePump.Send(_transport, _sink, batch, NowMs, Batching ? _pacer : null);

    private void DeliverTurn()
    {
        _pacer.BeginTurn();
        foreach (Snet2ServerSession s in _transport.GetAllSessions())
            _transport.SendPacked(s, _sink, _pacer.TakeTurn(s.PlayerId, s.BucketId, 0), NowMs, critical: false);
    }

    private void StepServer()
    {
        _transport.EntityTraffic = Registry.Mode != EntityAuthorityMode.Off;
        foreach (QueuedDatagram d in _net.DrainDue(ServerEndPoint, NowMs))
        {
            if (!_transport.TryHandlePacket(d.Source, d.Payload, _sink, NowMs, _utc, out Snet2InboundDispatch? got) || got is null) continue;
            if (_sessionOf.GetValueOrDefault(got.PlayerId) != got.SessionId)
            {
                _sessionOf[got.PlayerId] = got.SessionId;
                _pacer.Forget(got.PlayerId);
                Send(Registry.ResetPeer(got.PlayerId));
            }
            foreach (Snet2Tlv tlv in got.Payloads)
            {
                if (tlv.Tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv))
                    Send(Registry.UpdatePeer(new EntityPeerUpdate(got.PlayerId, got.BucketId, mv.X, mv.Y, mv.Z, mv.Seat, mv.VehNetId, Capable: false, Offer: true, Sequence: mv.Sequence), NowMs));
                else if (EntityMessagePump.Handle(Registry, got.PlayerId, tlv, NowMs) is { } batch) Send(batch);
            }
        }
        if (Batching) DeliverTurn();
        if (NowMs % 50 != 0) return;
        foreach (Snet2ServerSession gone in _transport.RemoveStaleSessions(TimeSpan.FromSeconds(60), _utc)) Send(Registry.RemovePeer(gone.PlayerId, NowMs));
        Send(Registry.Tick(NowMs));
        _transport.PumpMaintenance(_sink, NowMs);
    }

    private void Observe()
    {
        IReadOnlyList<EntityView> all = Registry.GetAll();
        _ambient.Add(all.Count(e => e.Origin == Snet2EntityOrigin.Ambient));
        foreach (EntityView e in all)
        {
            // Being cut off, a client cannot know that it is no longer the owner. Its poses are refused.
            int owners = _players.Count(p => p.Online && !p.Cut && p.Connected && NowMs - p.LastCutMs > 5000 && p.Entities.Owns(e.NetId));
            _maxDoubleOwnerMs = Math.Max(_maxDoubleOwnerMs, Track(_doubleOwnerSince, e.NetId, owners > 1));
            _maxOwnerlessMs = Math.Max(_maxOwnerlessMs, Track(_ownerlessSince, e.NetId, e.Owner.Length == 0 && Candidates(e).Any()));
            Remember(e);
            if (e.Owner.Length == 0 || _players.FirstOrDefault(p => p.Id == e.Owner) is not { Cut: false } owner
                || !owner.Entities.Copies.TryGetValue(e.NetId, out EntityClient.Copy? truth)) continue;
            foreach (EntitySimPlayer p in _players)
                if (p != owner && !p.Cut && p.Entities.Copies.TryGetValue(e.NetId, out EntityClient.Copy? c) && c.Ready && NowMs - c.LastPoseMs < 1500)
                    _errors.Add(Math.Sqrt((c.X - truth.X) * (c.X - truth.X) + (c.Y - truth.Y) * (c.Y - truth.Y)));
        }
    }

    private long Track(Dictionary<uint, long> since, uint id, bool active)
    {
        if (!active) { since.Remove(id); return 0; }
        since.TryAdd(id, NowMs);
        return NowMs - since[id];
    }

    /// <summary>Counts a vehicle that goes back to an earlier owner shortly after, without a driver behind it.</summary>
    private void Remember(EntityView e)
    {
        if (!_history.TryGetValue(e.NetId, out var past)) _history[e.NetId] = past = [];
        if (past.Count > 0 && past[^1].Owner == e.Owner) return;
        bool driver = e.Players.TryGetValue(0, out string? d) && d == e.Owner;
        if (!driver && e.Owner.Length > 0 && past.Count > 1 && past[..^1].Any(h => h.Owner == e.Owner && NowMs - h.AtMs < ReturnWindowMs) && !past[^1].Driver)
        {
            // Somebody left, lost the network or sat at the wheel: that change was needed. The rest would be players passing it around.
            List<string> last = _ownerLog.GetValueOrDefault(e.NetId, []).TakeLast(2).ToList();
            if (!last.Any(l => l.EndsWith("Disconnect", StringComparison.Ordinal) || l.EndsWith("Silent", StringComparison.Ordinal) || l.EndsWith("Adopted", StringComparison.Ordinal) || l.EndsWith("Claim", StringComparison.Ordinal)))
                _returns.Add(string.Join(" | ", last));
        }
        past.Add((NowMs, e.Owner, driver));
    }

    private IEnumerable<EntitySimPlayer> Candidates(EntityView e) => _players.Where(p =>
        p.Connected && !p.Cut && e.Ready.Contains(p.Id) && Math.Sqrt((p.X - e.X) * (p.X - e.X) + (p.Y - e.Y) * (p.Y - e.Y)) < 200);

    /// <summary>To be called after a few calm seconds: server and clients must say the same.</summary>
    public IReadOnlyList<string> FindProblems()
    {
        var problems = new List<string>();
        Dictionary<uint, EntityView> table = Registry.GetAll().ToDictionary(e => e.NetId);
        foreach (EntityView e in table.Values)
        {
            string name = $"0x{e.NetId:x8}";
            if (e.Owner.Length == 0 && Candidates(e).Any()) problems.Add($"{name} has no owner although {Candidates(e).First().Id} could take it");
            foreach (string id in e.Scope)
            {
                EntitySimPlayer? p = _players.FirstOrDefault(p => p.Id == id && p.Connected && !p.Cut);
                if (p is null) continue;
                if (!p.Entities.Copies.TryGetValue(e.NetId, out EntityClient.Copy? c)) problems.Add($"{id} does not have {name}");
                else if (c.Owner != e.Owner || c.Epoch != e.OwnerEpoch) problems.Add($"{id} thinks {name} belongs to {c.Owner}/{c.Epoch}, not {e.Owner}/{e.OwnerEpoch}");
            }
            foreach (var group in e.Players.GroupBy(kv => kv.Value)) if (group.Count() > 1) problems.Add($"{group.Key} has two seats in {name}");
        }
        foreach (EntitySimPlayer p in _players.Where(p => p.Connected && !p.Cut))
        {
            foreach (uint id in p.Entities.Copies.Keys)
                if (!table.TryGetValue(id, out EntityView? e) || !e.Scope.Contains(p.Id)) problems.Add($"{p.Id} keeps 0x{id:x8}, which the server does not give it");
            if (p.Seat >= 0 && (!table.TryGetValue(p.VehicleNetId, out EntityView? car) || car.Players.GetValueOrDefault(p.Seat) != p.Id))
                problems.Add($"{p.Id} sits in 0x{p.VehicleNetId:x8} without the server knowing");
        }
        return problems;
    }

    private string DescribeLink(EntitySimPlayer p)
    {
        _transport.TryGetSessionByPlayerId(p.Id, out Snet2ServerSession? s);
        return $"{p.Id}: {p.DescribeLink(s, NowMs)}";
    }

    public EntitySimReport Report(long startedMs)
    {
        IReadOnlyList<string> problems = FindLastingProblems();
        if (problems.Count > 0) problems = [.. problems, .. _players.Where(p => problems.Any(l => l.Contains(p.Id))).Select(DescribeLink)];
        double[] sorted = _errors.Order().ToArray();
        double At(double q) => sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * q))];
        EntityRegistryCounters c = Registry.Counters;
        int third = Math.Max(1, _ambient.Count / 3);
        return new EntitySimReport(
            _players.Count, (NowMs - startedMs) / 1000.0, EntityAuthorityOption.Format(Registry.Mode), Registry.Count,
            _ambient.DefaultIfEmpty().Max(), (int)_ambient.Skip(third).Take(third).DefaultIfEmpty().Average(), (int)_ambient.TakeLast(third).DefaultIfEmpty().Average(),
            c.Transfers, _returns.Count, _maxDoubleOwnerMs, _maxOwnerlessMs, c.SnapshotsAccepted, c.SnapshotsFromOthers, At(0.5), At(0.95),
            _net.SentPackets == 0 ? 0 : 100.0 * _net.DroppedPackets / _net.SentPackets, SettleMs, _players.Sum(p => p.SpawnsRefused), problems, _returns);
    }

    /// <summary>Traffic never stops, so some messages are always on their way. What counts is what does not get solved.</summary>
    public IReadOnlyList<string> FindLastingProblems(int waitMs = 10_000)
    {
        List<string> left = FindProblems().ToList();
        for (int waited = 0; left.Count > 0 && waited < waitMs; waited += 500)
        {
            Run(500);
            left = FindProblems().Intersect(left).ToList();
            SettleMs = Math.Max(SettleMs, waited + 500);
        }
        return left;
    }

    // ---------------------------------------------------------------- a resource of the server

    private const string Resource = "sim";
    private readonly HashSet<uint> _scripted = [];

    /// <summary>What a script of the server does: it creates, and from time to time it removes.</summary>
    private void ActAsScript(Random rng, int wanted)
    {
        if (_scripted.Count > 0 && rng.Next(100) < 10)
        {
            uint gone = _scripted.ElementAt(rng.Next(_scripted.Count));
            _scripted.Remove(gone);
            Send(Registry.Remove(gone));
        }
        while (_scripted.Count < wanted)
        {
            Snet2EntityKind kind = Registry.Mode == EntityAuthorityMode.All && rng.Next(3) == 0 ? Snet2EntityKind.Ped : Snet2EntityKind.Vehicle;
            (uint id, EntityOutboundBatch batch) = Registry.CreateScripted(Resource, kind, 0x5C21_0000_0000UL + (ulong)rng.Next(1, 50), rng.Next(-150, 150), rng.Next(-150, 150), 5, 0, 0, NowMs);
            if (id == 0) return;
            _scripted.Add(id);
            Send(batch);
        }
    }

    /// <summary>They only end when the script says so. When its resource stops, nobody keeps any.</summary>
    private List<string> FindScriptProblems()
    {
        List<string> problems = _scripted.Where(id => !Registry.TryGet(id, out _)).Select(id => $"the entity 0x{id:x8} of the script disappeared by itself").ToList();
        if (_scripted.Count > 0 && !Registry.GetAll().Any(e => _scripted.Contains(e.NetId) && e.Owner.Length > 0)) problems.Add("nobody took care of any entity of the script");
        Send(Registry.RemoveAllOf(Resource));
        Run(5000);
        foreach (EntitySimPlayer p in _players)
            if (p.Connected && p.Entities.Copies.Keys.Any(_scripted.Contains)) problems.Add($"{p.Id} keeps entities of a resource that stopped");
        return problems;
    }

    /// <summary>Random session: driving, changing seats, cuts, leaving and coming back, and a calm end to compare.</summary>
    public static EntitySimReport RunRandomSession(int players, int seconds, EntityAuthorityMode mode, ImpairedUdpProfile? profile = null, int seed = 1,
        double failRate = 0.02, bool batching = false, int scripted = 0)
    {
        var sim = new EntitySimulator(mode, profile, seed) { Batching = batching };
        var rng = new Random(seed);
        long started = sim.NowMs;
        for (int i = 0; i < players; i++) sim.Join($"p{i:D2}", rng.Next(-120, 120), rng.Next(-120, 120)).FailRate = failRate;
        sim.Run(3000);
        for (int s = 0; s < seconds; s++)
        {
            foreach (EntitySimPlayer p in sim.Players) Act(p, rng, sim.NowMs);
            if (scripted > 0) sim.ActAsScript(rng, scripted);
            sim.Run(1000);
        }
        foreach (EntitySimPlayer p in sim.Players)
        {
            p.Cut = false;
            p.Move(0, 0);
            p.FailRate = 0;
            if (!p.Online) p.Join(sim.NowMs);
        }
        sim.Run(15_000);
        EntitySimReport report = sim.Report(started);
        return scripted == 0 ? report : report with { Problems = [.. report.Problems, .. sim.FindScriptProblems()] };
    }

    private static void Act(EntitySimPlayer p, Random rng, long nowMs)
    {
        int roll = rng.Next(100);
        if (!p.Online) { if (roll < 25) p.Join(nowMs); return; }
        if (p.Cut) { if (roll < 20) p.Cut = false; return; }
        if (roll < 2) { p.Leave(); return; }
        if (roll < 5) { p.Cut = true; return; }
        if (p.Seat < 0)
        {
            if (roll < 20) { p.TakeOwnCar(); return; }
            EntityClient.Copy? near = p.Entities.Copies.Values.Where(c => c.Kind == Snet2EntityKind.Vehicle && c.Ready)
                .OrderBy(c => (c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y)).FirstOrDefault();
            if (roll < 45 && near is not null) { p.Enter(near.NetId, roll < 35 ? 0 : 1); return; }
        }
        else if (roll < 18) { p.Exit(); return; }
        // Pulls towards the center, so that everybody keeps meeting the others.
        double speed = p.Seat == 0 ? EntitySimPlayer.MaxSpeed * (0.3 + 0.7 * rng.NextDouble()) : 3;
        double angle = Math.Atan2(-p.Y, -p.X) + (rng.NextDouble() - 0.5) * 4.5;
        if (roll < 70) p.Move(Math.Cos(angle) * speed, Math.Sin(angle) * speed);
    }
}
