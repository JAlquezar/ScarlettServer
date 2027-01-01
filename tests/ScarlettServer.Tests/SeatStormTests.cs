using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>
/// 32 players fight for the seats of four cars, with a network that is late, loses and repeats. After every single message: nobody in two
/// seats, whoever holds the wheel owns the car, and no two games are ever told that the same turn of a car is theirs.
/// </summary>
public sealed class SeatStormTests
{
    private const int Players = 32, Cars = 4, StepMs = 50, Seats = 4;

    /// <summary>The game of a player: what it does, and what it believes from what has reached it.</summary>
    private sealed class Game(string id, Random chance)
    {
        public readonly string Id = id;
        public readonly Dictionary<uint, (string Owner, uint Epoch)> Knows = [];
        public readonly int LagMs = chance.Next(10, 250);
        public bool Online = true;
        public int Connection;
        public uint Sequence, Pose, Car;
        public int Seat = -1;
        public long BackMs, SilentUntilMs, OutAtMs, InAtMs, LastUpMs, LastDownMs;
        public uint Wants;
        public double X = chance.Next(-4, 5), Y = chance.Next(-4, 5);

        public void GetOut() => (Car, Seat, OutAtMs) = (0, -1, 0);
    }

    private readonly EntityRegistry _r = new();
    private readonly Game[] _games;
    private readonly uint[] _cars;
    private readonly Random _chance;
    private readonly PriorityQueue<Action, (long At, long Order)> _wire = new();
    private readonly Dictionary<(uint Car, uint Epoch), string> _turns = [];
    private readonly Dictionary<uint, uint> _lastEpoch = [];
    private long _now = 100_000, _order;
    private int _sat, _stolen, _denied;

    /// <summary>For the test runner. Each storm is another one of these, with its seed.</summary>
    public SeatStormTests() => (_chance, _games, _cars) = (new Random(0), [], []);

    private SeatStormTests(int seed)
    {
        _chance = new Random(seed);
        _r.SetMode(EntityAuthorityMode.All);
        _games = [.. Enumerable.Range(1, Players).Select(i => new Game($"P{i:00}", _chance))];
        foreach (Game g in _games) Hear(_r.UpdatePeer(MoveOf(g), _now));
        _cars = [.. _games.Take(Cars).Select(g => Park(g))];
        for (int i = 0; i < 6; i++) { _now += 500; Hear(_r.Tick(_now)); }
        Deliver(_now + 2000);
        foreach (Game g in _games) SayReady(g);
    }

    private uint Park(Game g)
    {
        EntityOutboundBatch b = _r.HandleSpawn(g.Id, new Snet2EntitySpawnReq { RequestId = 1, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 0x77, X = g.X, Y = g.Y, Health = 1000 }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        Hear(b);
        return permit.NetId;
    }

    private static EntityPeerUpdate MoveOf(Game g) => new(g.Id, 0, g.X, g.Y, 0, g.Seat, g.Car, Capable: true, Sequence: ++g.Sequence);

    // ---- the network

    private void Later(long at, Action what) => _wire.Enqueue(what, (at, _order++));

    /// <summary>To the server. The server does not listen to a connection that is over.</summary>
    private void Up(Game g, long at, Func<EntityOutboundBatch> what)
    {
        int connection = g.Connection;
        Later(at, () =>
        {
            if (!g.Online || connection != g.Connection) return;
            Hear(what());
            Check();
        });
    }

    /// <summary>In order and once, as the reliable lane does.</summary>
    private void UpInOrder(Game g, Func<EntityOutboundBatch> what) => Up(g, g.LastUpMs = Math.Max(g.LastUpMs, _now + g.LagMs + _chance.Next(200)), what);

    private void Hear(EntityOutboundBatch batch)
    {
        foreach (EntityOutboundMessage m in batch.Messages)
        {
            (uint net, string owner, uint epoch, Snet2OwnerTransferReason? why) said;
            if (m.Tag == (byte)Snet2Tag.OwnerTransfer)
            {
                Assert.True(Snet2EntityCodecs.TryDecodeOwnerTransfer(m.Payload, out Snet2OwnerTransfer t));
                said = (t.NetId, t.OwnerPeerId, t.OwnerEpoch, t.Reason);
            }
            else if (m.Tag == (byte)Snet2Tag.EntityCreate)
            {
                Assert.True(Snet2EntityCodecs.TryDecodeEntityCreate(m.Payload, out Snet2EntityCreate c));
                said = (c.NetId, c.OwnerPeerId, c.OwnerEpoch, null);
            }
            else continue;

            Assert.True(_turns.TryAdd((said.net, said.epoch), said.owner) || _turns[(said.net, said.epoch)] == said.owner,
                $"turn {said.epoch} of 0x{said.net:x} was of {_turns[(said.net, said.epoch)]} and now of {said.owner}");
            Assert.True(said.epoch >= _lastEpoch.GetValueOrDefault(said.net), "an older turn was told after a newer one");
            _lastEpoch[said.net] = said.epoch;
            Game g = _games.Single(x => x.Id == m.PlayerId);
            int connection = g.Connection;
            g.LastDownMs = Math.Max(g.LastDownMs, _now + g.LagMs + _chance.Next(200));
            Later(g.LastDownMs, () => { if (g.Online && connection == g.Connection) Learn(g, said.net, said.owner, said.epoch, said.why); });
        }
    }

    private void Deliver(long until)
    {
        while (_wire.TryPeek(out _, out (long At, long Order) next) && next.At <= until)
        {
            _now = Math.Max(_now, next.At);
            _wire.Dequeue()();
        }
        _now = until;
    }

    // ---- the players

    private void Learn(Game g, uint car, string owner, uint epoch, Snet2OwnerTransferReason? why)
    {
        bool isNew = !g.Knows.ContainsKey(car);
        g.Knows[car] = (owner, epoch);
        g.Pose = 0;
        if (isNew) UpInOrder(g, () => _r.HandleState(g.Id, [new Snet2EntityStateItem(car, epoch, Snet2EntityStateKind.Ready)], _now));
        if (why == Snet2OwnerTransferReason.Denied)
        {
            _denied++;
            if (g.Car == car && g.Seat == 0 && owner != g.Id) { if (_chance.Next(2) == 0) g.GetOut(); else g.Seat = _chance.Next(1, Seats); }
        }
        else if (why == Snet2OwnerTransferReason.Stolen)
        {
            if (owner == g.Id) { _stolen++; (g.Wants, g.InAtMs) = (car, _now + _chance.Next(300, 2500)); }
            else if (g.Car == car && g.Seat == 0) g.OutAtMs = _now + _chance.Next(200, 3000);
        }
    }

    private void SayReady(Game g) => Hear(_r.HandleState(g.Id, [.. _cars.Select(c => new Snet2EntityStateItem(c, 1, Snet2EntityStateKind.Ready))], _now));

    private void Play(Game g)
    {
        if (!g.Online)
        {
            if (_now < g.BackMs) return;
            (g.Online, g.Sequence) = (true, 0);
            g.Connection++;
        }
        if (g.OutAtMs != 0 && _now >= g.OutAtMs) g.GetOut();
        if (g.Wants != 0 && _now >= g.InAtMs)
        {
            if (g.Car == 0) (g.Car, g.Seat) = (g.Wants, 0);
            g.Wants = 0;
        }
        int luck = _chance.Next(1000);
        uint car = _cars[_chance.Next(Cars)];
        if (g.Car == 0)
        {
            if (luck < 30) (g.Car, g.Seat) = (car, _chance.Next(3) == 0 ? _chance.Next(1, Seats) : 0);
            else if (luck < 45) Claim(g, car, Snet2OwnerClaimReason.Steal);
            else if (luck < 50) Claim(g, car, (Snet2OwnerClaimReason)_chance.Next(1, 5));
        }
        else if (luck < 15) g.GetOut();
        else if (luck < 25) g.Seat = _chance.Next(Seats);
        else if (luck < 30) g.Car = car;
        if (luck == 990) Leave(g);
        else if (luck == 991) g.SilentUntilMs = _now + _chance.Next(1000, 9000);
        else if (luck == 992) Reconnect(g);
        if (!g.Online || _now < g.SilentUntilMs) return;

        EntityPeerUpdate move = MoveOf(g);
        if (_chance.Next(100) >= 8) Up(g, _now + g.LagMs + _chance.Next(150), () => Move(move));
        if (_chance.Next(100) < 8) Up(g, _now + g.LagMs + _chance.Next(1500), () => Move(move));
        if (_chance.Next(4) == 0) SayWhereItsCarsAre(g);
    }

    private void SayWhereItsCarsAre(Game g)
    {
        foreach ((uint net, (string owner, uint epoch)) in g.Knows)
        {
            if (owner != g.Id) continue;
            var pose = new Snet2EntitySnapshot { NetId = net, OwnerEpoch = epoch, Sequence = ++g.Pose, X = g.X, Y = g.Y, VelX = _chance.Next(8), Health = 1000 };
            Up(g, _now + g.LagMs + _chance.Next(300), () => _r.HandleSnapshot(g.Id, pose, _now));
        }
    }

    private EntityOutboundBatch Move(EntityPeerUpdate move)
    {
        if (move.Seat >= 0) _sat++;
        return _r.UpdatePeer(move, _now);
    }

    private void Claim(Game g, uint car, Snet2OwnerClaimReason reason)
    {
        var claim = new Snet2OwnerClaimReq { NetId = car, RequestId = 1, Reason = reason };
        for (int i = 0; i < (_chance.Next(5) == 0 ? 2 : 1); i++) UpInOrder(g, () => _r.HandleClaim(g.Id, claim, _now));
    }

    private void Leave(Game g)
    {
        (g.Online, g.BackMs, g.Wants) = (false, _now + _chance.Next(1000, 12_000), 0);
        g.Connection++;
        g.Knows.Clear();
        g.GetOut();
        Hear(_r.RemovePeer(g.Id, _now));
        Check();
    }

    /// <summary>Another connection of the same player, who did not get up from the seat.</summary>
    private void Reconnect(Game g)
    {
        g.Connection++;
        g.Knows.Clear();
        g.Sequence = 0;
        Hear(_r.ResetPeer(g.Id));
        Check();
    }

    private void Check()
    {
        var seated = new HashSet<string>();
        foreach (EntityView car in _r.GetAll())
        {
            foreach ((int seat, string who) in car.Players)
            {
                Assert.True(seated.Add(who), $"{who} is in two seats");
                Assert.True(_games.Single(g => g.Id == who).Online, $"{who} left and is still in seat {seat}");
            }
            if (car.Players.TryGetValue(0, out string? driver)) Assert.Equal(driver, car.Owner);
            if (car.Owner.Length > 0) Assert.True(_games.Single(g => g.Id == car.Owner).Online, $"{car.Owner} left and still owns a car");
        }
    }

    private void Run(int ms)
    {
        for (long end = _now + ms, tick = 0; _now < end; tick++)
        {
            foreach (Game g in _games) Play(g);
            Deliver(_now + StepMs);
            if (tick % 5 != 0) continue;
            Hear(_r.Tick(_now));
            Check();
        }
    }

    /// <summary>Nobody does anything new, and what was on its way arrives.</summary>
    private void Calm()
    {
        foreach (Game g in _games)
        {
            if (!g.Online) { g.Online = true; g.Connection++; g.Sequence = 0; }
            (g.Wants, g.SilentUntilMs) = (0, 0);
            g.GetOut();
        }
        for (int i = 0; i < 60; i++)
        {
            foreach (Game g in _games)
            {
                EntityPeerUpdate move = MoveOf(g);
                Up(g, _now + g.LagMs, () => Move(move));
                SayWhereItsCarsAre(g);
            }
            Deliver(_now + 200);
            Hear(_r.Tick(_now));
            Check();
        }
        Deliver(_now + 1000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void NobodySharesASeat_NoCarHasTwoOwners_AndInTheEndEverythingIsFree(int seed)
    {
        var storm = new SeatStormTests(seed);
        storm.Run(120_000);
        Assert.True(storm._sat > 1000 && storm._stolen > 5 && storm._denied > 50, $"it was no fight: {storm._sat} {storm._stolen} {storm._denied}");
        storm.Calm();
        storm.EverythingIsFree();
    }

    private void EverythingIsFree()
    {
        Assert.Equal(Cars, _r.Count);
        foreach (EntityView car in _r.GetAll())
        {
            Assert.Empty(car.Players);
            Assert.All(_games, g => Assert.Equal((car.Owner, car.OwnerEpoch), g.Knows[car.NetId]));  // they all know the same
        }

        // Each car is of whoever wants it now, and it is not only on paper: that game can move it.
        for (int i = 0; i < Cars; i++)
        {
            Game g = _games[Players - 1 - i];
            (g.Car, g.Seat) = (_cars[i], 0);
            Hear(_r.UpdatePeer(MoveOf(g), _now));
            Check();
            Assert.True(_r.TryGet(_cars[i], out EntityView car));
            Assert.Equal((g.Id, g.Id), (car.Players[0], car.Owner));
            _r.HandleSnapshot(g.Id, new Snet2EntitySnapshot { NetId = car.NetId, OwnerEpoch = car.OwnerEpoch, Sequence = car.Sequence + 1, X = 7, Health = 1000 }, _now);
            Assert.True(_r.TryGet(_cars[i], out car) && car.X == 7);
        }

        foreach (Game g in _games) { g.Online = false; Hear(_r.RemovePeer(g.Id, _now)); Check(); }
        Assert.All(_r.GetAll(), car => Assert.True(car.Players.Count == 0 && car.Owner.Length == 0));
        _now += 91_000;
        _r.Tick(_now);
        Assert.Equal(0, _r.Count);
    }
}
