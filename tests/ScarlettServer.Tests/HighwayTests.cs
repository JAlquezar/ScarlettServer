using ScarlettServer.Services.Net;
using Xunit;
using Xunit.Abstractions;

namespace ScarlettServer.Tests;

/// <summary>
/// Two players on a highway, each one with the traffic that its game makes. What matters is what the other one sees: a car that passes
/// beside them has to be in both games before it arrives.
/// </summary>
public sealed class HighwayTests(ITestOutputHelper output)
{
    private const int StepMs = 50, ScanMs = 400, AsksPerScan = 12;

    private sealed class Car
    {
        public required string Game;
        public double X, Y, Vel;
        public uint Net, Seq;
        public long NextAskMs;
        public double ToldAt = -1, ToldSeconds, Nearest = 1e9;
    }

    /// <param name="retryMs">What the game waits after a no: before, always 3 seconds; now, half a second if it comes at speed.</param>
    private (double Together, double MedianMeters, int Passed) Drive(double speed, double carSpeed, int everyMs, int retryMs, int seed)
    {
        var rng = new Random(seed);
        var r = new EntityRegistry(new EntityRegistryOptions());
        r.SetMode(EntityAuthorityMode.All);
        long now = 100_000;
        uint request = 0;
        var at = new Dictionary<string, double> { ["A"] = 0, ["B"] = -60 };
        var cars = new List<Car>();
        var done = new List<Car>();
        for (int step = 0; step < 90_000 / StepMs; step++, now += StepMs)
        {
            foreach (string id in at.Keys.ToList())
            {
                at[id] += speed * StepMs / 1000;
                r.UpdatePeer(new EntityPeerUpdate(id, 0, at[id], 80, 0, -1, 0, true, false), now);
            }
            foreach (Car c in cars) c.X += c.Vel * StepMs / 1000;
            if (step % (everyMs / StepMs) == 0)
                foreach ((string id, double x) in at)
                    cars.Add(new Car { Game = id, X = x + 150 + rng.NextDouble() * 100, Y = 70 + rng.NextDouble() * 20, Vel = rng.Next(2) == 0 ? carSpeed : -carSpeed });
            if (step % (ScanMs / StepMs) == 0)
            {
                foreach (string id in at.Keys)
                {
                    foreach (Car c in cars.Where(c => c.Game == id && c.Net == 0 && now >= c.NextAskMs).OrderBy(c => Math.Abs(c.X - at[id])).Take(AsksPerScan).ToList())
                    {
                        EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = ++request, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Ambient, ModelHash = 0x77, X = c.X, Y = c.Y, Health = 1000 }, now);
                        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit p));
                        c.Net = p.NetId;
                        c.NextAskMs = now + retryMs;
                        if (p.Result == Snet2SpawnPermitResult.NotSpawner) cars.Remove(c);  // the game does not make traffic there
                    }
                }
            }
            if (step % 2 == 0)
                foreach (Car c in cars.Where(c => c.Net != 0))
                    r.HandleSnapshot(c.Game, new Snet2EntitySnapshot { NetId = c.Net, OwnerEpoch = 1, Sequence = ++c.Seq, X = c.X, Y = c.Y, VelX = c.Vel, Health = 1000 }, now);
            r.Tick(now);
            foreach (Car c in cars.ToList())
            {
                string other = c.Game == "A" ? "B" : "A";
                double meters = Math.Abs(c.X - at[other]);
                if (meters < c.Nearest && c.Nearest > 60 && meters <= 60) done.Add(c);
                c.Nearest = Math.Min(c.Nearest, meters);
                bool alive = c.Net != 0 && r.TryGet(c.Net, out EntityView e) && (e.Owner == c.Game || e.Owner.Length == 0);
                if (alive && c.ToldAt < 0 && r.TryGet(c.Net, out e) && e.Scope.Contains(other)) c.ToldAt = meters;
                // It gave its place to another one, or its game took it away.
                if (c.Net != 0 && !alive) cars.Remove(c);
                else if (Math.Abs(c.X - at[c.Game]) > 260 && c.X < at[c.Game])
                {
                    if (c.Net != 0) r.HandleState(c.Game, [new Snet2EntityStateItem(c.Net, 1, Snet2EntityStateKind.Gone)], now);
                    cars.Remove(c);
                }
            }
        }
        // In the other game it takes about a second to load the model and create it.
        double arrives = speed + carSpeed;
        List<double> told = done.Select(c => c.ToldAt).Where(m => m > 0).Order().ToList();
        return (100.0 * done.Count(c => c.ToldAt >= 60 + arrives * 0.5) / Math.Max(1, done.Count), told.Count == 0 ? 0 : told[told.Count / 2], done.Count);
    }

    [Theory]
    [InlineData(55, 25, 200)]
    [InlineData(55, 25, 100)]  // more than what fits: 64 for each game
    [InlineData(40, 0, 100)]
    [InlineData(30, 20, 250)]
    public void WhatPassesBesideAPlayer_WasToldToThemInTime(double speed, double carSpeed, int everyMs)
    {
        (double together, double median, int passed) = Drive(speed, carSpeed, everyMs, 500, seed: 1);
        output.WriteLine($"{speed} m/s: {together:0}% of {passed} in time, told at {median:0} m");
        Assert.True(passed > 60, $"only {passed} cars passed");
        Assert.True(together >= 90, $"only {together:0}% of {passed} in time, told at {median:0} m");
    }
}
