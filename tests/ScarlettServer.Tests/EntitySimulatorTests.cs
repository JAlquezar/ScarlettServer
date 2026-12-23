using Xunit;
using Xunit.Abstractions;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Net.Simulation;

namespace ScarlettServer.Tests;

/// <summary>Complete clients over a network with loss, delay, disorder and duplicates.</summary>
public sealed class EntitySimulatorTests(ITestOutputHelper output)
{
    private static readonly ImpairedUdpProfile Bad = new(BaseLatencyMs: 60, JitterMs: 40, LossRate: 0.05, ReorderRate: 0.05, DuplicateRate: 0.03);
    private static readonly ImpairedUdpProfile Awful = new(BaseLatencyMs: 120, JitterMs: 80, LossRate: 0.15, ReorderRate: 0.10, DuplicateRate: 0.05);

    public static TheoryData<EntityAuthorityMode, bool, int> Sessions()
    {
        var data = new TheoryData<EntityAuthorityMode, bool, int>();
        foreach (EntityAuthorityMode mode in new[] { EntityAuthorityMode.Vehicles, EntityAuthorityMode.Traffic, EntityAuthorityMode.All })
            foreach (bool awful in new[] { false, true })
                foreach (int seed in new[] { 1, 2 }) data.Add(mode, awful, seed);
        return data;
    }

    [Theory]
    [MemberData(nameof(Sessions))]
    public void RandomSession_EndsWithEverybodyAgreeing(EntityAuthorityMode mode, bool awful, int seed)
    {
        EntitySimReport r = EntitySimulator.RunRandomSession(6, 60, mode, awful ? Awful : Bad, seed);
        output.WriteLine(r.ToString());
        Assert.True(r.Ok, string.Join('\n', r.Problems));
        Assert.True(r.LossPercent > 3, "The network did not lose packets");
        Assert.True(r.PosesAccepted > 500, "Nothing moved");
        Assert.True(r.Returns == 0, string.Join('\n', r.ReturnDetails));
        Assert.InRange(r.LongestDoubleOwnerMs, 0, 2500);
        Assert.InRange(r.LongestOwnerlessMs, 0, 1000);
        Assert.InRange(r.MaxAmbient, 0, 6 * (24 + 32));
    }

    [Theory]
    [InlineData(EntityAuthorityMode.Vehicles, false, 1)]
    [InlineData(EntityAuthorityMode.Traffic, false, 2)]
    [InlineData(EntityAuthorityMode.All, false, 1)]
    [InlineData(EntityAuthorityMode.All, true, 2)]
    public void WithEntitiesOfAScript_TheyFollowTheSameRules_AndOnlyTheScriptEndsThem(EntityAuthorityMode mode, bool awful, int seed)
    {
        EntitySimReport r = EntitySimulator.RunRandomSession(6, 60, mode, awful ? Awful : Bad, seed, batching: true, scripted: 12);
        output.WriteLine(r.ToString());
        Assert.True(r.Ok, string.Join('\n', r.Problems));
        Assert.True(r.Returns == 0, string.Join('\n', r.ReturnDetails));
        Assert.InRange(r.LongestDoubleOwnerMs, 0, 2500);
        Assert.InRange(r.LongestOwnerlessMs, 0, 1000);
    }

    [Theory]
    [InlineData(EntityAuthorityMode.Vehicles, false)]
    [InlineData(EntityAuthorityMode.All, false)]
    [InlineData(EntityAuthorityMode.All, true)]
    public void WithDeliveryByTurns_EverybodyStillAgrees(EntityAuthorityMode mode, bool awful)
    {
        EntitySimReport r = EntitySimulator.RunRandomSession(6, 60, mode, awful ? Awful : Bad, seed: 1, batching: true);
        output.WriteLine(r.ToString());
        Assert.True(r.Ok, string.Join('\n', r.Problems));
        Assert.True(r.PosesAccepted > 500, "Nothing moved");
        Assert.True(r.Returns == 0, string.Join('\n', r.ReturnDetails));
        Assert.InRange(r.LongestDoubleOwnerMs, 0, 2500);
        Assert.InRange(r.LongestOwnerlessMs, 0, 1000);
    }

    [Fact]
    public void TwoPlayersTogether_DoNotPassTheTrafficAround()
    {
        var sim = new EntitySimulator(EntityAuthorityMode.All, Bad, seed: 3);
        long started = sim.NowMs;
        EntitySimPlayer a = sim.Join("a"), b = sim.Join("b", 4);
        sim.Run(20_000);
        int step = 0;
        // They walk side by side and keep swapping who is closer to everything.
        sim.Run(160_000, () => { if (step++ % 80 == 0) { a.Move(step % 160 == 1 ? 3 : -3, 1); b.Move(step % 160 == 1 ? -3 : 3, 1); } });
        EntitySimReport r = sim.Report(started);
        output.WriteLine(r.ToString());
        Assert.True(r.Ok, string.Join('\n', r.Problems));
        Assert.True(r.LateAmbient >= 8, "There is no traffic");
        Assert.Equal(0, r.Returns);
        Assert.True(r.LateAmbient <= r.EarlyAmbient + 6, $"The traffic keeps growing: {r.EarlyAmbient} -> {r.LateAmbient}");
    }

    [Fact]
    public void DriverDisconnects_ThePassengerKeepsTheCar_AndTheDriverComesBack()
    {
        var sim = new EntitySimulator(EntityAuthorityMode.Vehicles, Bad, seed: 4);
        EntitySimPlayer a = sim.Join("a"), b = sim.Join("b", 3);
        sim.RunUntil(() => a.Entities.Mode == EntityAuthorityMode.Vehicles && b.Entities.Mode == EntityAuthorityMode.Vehicles);
        a.TakeOwnCar();
        sim.RunUntil(() => a.Seat == 0 && b.Entities.Copies.TryGetValue(a.VehicleNetId, out EntityClient.Copy? c) && c.Ready);
        uint car = a.VehicleNetId;
        Assert.True(b.Enter(car, 1));
        a.Move(15, 0);
        sim.Run(5000);
        Assert.InRange(b.X, a.X - 12, a.X + 2); // travels with the car
        a.Leave();
        sim.RunUntil(() => b.Entities.Owns(car));
        a.Join(sim.NowMs);
        sim.RunUntil(() => a.Entities.Copies.ContainsKey(car));
        sim.Run(3000);
        Assert.Empty(sim.FindLastingProblems());
        Assert.Equal(1, sim.Registry.Count);
    }

    [Fact]
    public void NetworkCutOf20Seconds_TheDriverGoesOnWithTheSameCar()
    {
        var sim = new EntitySimulator(EntityAuthorityMode.Vehicles, Bad, seed: 5);
        EntitySimPlayer a = sim.Join("a"), b = sim.Join("b", 3);
        sim.RunUntil(() => a.Entities.Mode == EntityAuthorityMode.Vehicles);
        a.TakeOwnCar();
        sim.RunUntil(() => a.Seat == 0 && b.Entities.Copies.TryGetValue(a.VehicleNetId, out EntityClient.Copy? c) && c.Ready);
        uint car = a.VehicleNetId;
        a.Move(5, 0);
        a.Cut = true;
        sim.Run(20_000);
        a.Cut = false;
        sim.Run(12_000);
        Assert.Equal((0, car), (a.Seat, a.VehicleNetId));
        Assert.True(a.Entities.Owns(car));
        Assert.InRange(b.Entities.Copies[car].X, a.X - 5, a.X + 1);
        Assert.Empty(sim.FindLastingProblems());
        Assert.Equal(1, sim.Registry.Count);
    }

    [Fact]
    public void TwoGetInAtOnce_OnlyOneDrives()
    {
        for (int seed = 10; seed < 18; seed++)
        {
            var sim = new EntitySimulator(EntityAuthorityMode.Vehicles, Awful, seed);
            EntitySimPlayer a = sim.Join("a"), b = sim.Join("b", 3), c = sim.Join("c", -3);
            sim.RunUntil(() => sim.Players.All(p => p.Entities.Mode == EntityAuthorityMode.Vehicles));
            a.TakeOwnCar();
            sim.RunUntil(() => a.Seat == 0);
            uint car = a.VehicleNetId;
            a.Exit();
            sim.RunUntil(() => new[] { b, c }.All(p => p.Entities.Copies.TryGetValue(car, out EntityClient.Copy? x) && x.Ready));
            sim.Run(1000);
            b.Enter(car, 0);
            c.Enter(car, 0);
            sim.Run(5000);
            EntitySimPlayer driver = Assert.Single(new[] { b, c }, p => p.Seat == 0);
            Assert.True(driver.Entities.Owns(car));
            Assert.Equal(0, driver.Denials);
            Assert.True(b.Denials + c.Denials > 0, "Nobody told the other one");
            Assert.Empty(sim.FindLastingProblems());
        }
    }

    [Fact]
    public void ModeChanges_WithPlayersInside_LeaveNothingBehind()
    {
        var sim = new EntitySimulator(EntityAuthorityMode.Off, Bad, seed: 6);
        EntitySimPlayer a = sim.Join("a"), b = sim.Join("b", 30);
        sim.Run(5000);
        Assert.All(sim.Players, p => Assert.Equal(EntityAuthorityMode.Off, p.Entities.Mode));
        foreach (EntityAuthorityMode mode in new[] { EntityAuthorityMode.All, EntityAuthorityMode.Off, EntityAuthorityMode.Traffic, EntityAuthorityMode.Vehicles })
        {
            sim.SetMode(mode);
            sim.Run(12_000);
            Assert.All(sim.Players, p => Assert.Equal(mode, p.Entities.Mode));
            Assert.Equal(mode >= EntityAuthorityMode.Traffic, sim.Registry.Count > 0);
            Assert.Empty(sim.FindLastingProblems());
        }
        sim.SetMode(EntityAuthorityMode.Off);
        sim.Run(3000);
        Assert.Empty(a.Entities.Copies);
        Assert.Empty(b.Entities.Copies);
    }
}
