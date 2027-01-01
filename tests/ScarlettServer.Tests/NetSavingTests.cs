using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The same with fewer bytes: short movements, silence of whoever stands still, clothes once and a budget for each line.</summary>
public sealed class NetSavingTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";

    private static readonly Snet2MovementNode Walker = new(Id, 70_000, -1234.566, 4321.1, 33.25, 3.0, 1.5, -2.25, 0.5, 1, 0, 0, 0, -1, 0, 0, 0x1122334455667788, 50, 150, 25, 6, 0, 0, 0, 0,
        "Someone", 2, true, 0, 0, 170, true, -1200, 4300.5f, 34, 123_456);

    private static readonly Snet2MovementNode Driver = Walker with
    {
        Sequence = 70_001, Seat = 0, VehNetId = 0xE0000003, VehModel = 0x8877665544332211, VehSteer = -0.5f, VehFwdSpeed = 31.25f, VehFlags = 9, RotPitch = 1.5f, RotRoll = -2.25f, RotYaw = 170, HasAimTarget = false,
        AimX = 0, AimY = 0, AimZ = 0, Health = 200, Armour = 0, CombatFlags = 0, WeaponHash = 0, WantedLevel = 0,
    };

    private static readonly LivePlayerCard Card = new(513, Id, 7, "Someone", 0x1122334455667788, 0x8877665544332211);

    /// <summary>The same bytes as in ScarlettLauncher/native/ScarlettNet/motion_vectors.inc.</summary>
    private const string WalkerBytes = "01027011078a1fbd94f6a6f720f140003b7a40e296001fff32003206960119c006fafb2600";
    private const string DriverBytes = "01027111077810bd94f6a6f720f140003b7a40e296001fff320000030000e000c0350c0996001fff6842";
    private const string CardBytes = "01022030313233343536373839616263646566303132333435363738396162636465660707536f6d656f6e6588776655443322111122334455667788";

    private static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    [Fact]
    public void BothSidesWriteTheSameBytes()
    {
        Assert.Equal(WalkerBytes, Hex(Snet2Motion.Encode(Walker, 513, 7)));
        Assert.Equal(DriverBytes, Hex(Snet2Motion.Encode(Driver, 513, 7)));
        Assert.Equal(CardBytes, Hex(Snet2LiveWire.Encode(Card)));
    }

    [Fact]
    public void AShortMovementIsAWholeOneAgain()
    {
        foreach (Snet2MovementNode m in new[] { Walker, Driver, Walker with { X = 50_000, VelX = 0, VelY = 0, VelZ = 0, AimX = 90_000 }, Driver with { Seat = 2 } })
        {
            byte[] brief = Snet2Motion.Encode(m, 513, 7);
            Assert.True(Snet2Motion.TryDecode(brief, Card, m.Sequence - 300, out Snet2MovementNode n));
            Assert.Equal((m.PlayerId, m.Sequence, m.DisplayName, m.PedModel, m.VehModel, m.Seat, m.VehNetId), (n.PlayerId, n.Sequence, n.DisplayName, n.PedModel, n.VehModel, n.Seat, n.VehNetId));
            Assert.Equal((m.WeaponHash, m.Health, m.Armour, m.CombatFlags, m.WantedLevel), (n.WeaponHash, n.Health, n.Armour, n.CombatFlags, n.WantedLevel));
            Assert.Equal((m.X, m.Y, m.Z), (Math.Round(n.X, 3), Math.Round(n.Y, 3), Math.Round(n.Z, 3)));
            Assert.Equal(m.VelX, n.VelX, 0.006);
            Assert.Equal(m.HeadingRad, n.HeadingRad, 0.0002);
            Assert.Equal((m.HasAimTarget, (ushort)m.StampMs), (n.HasAimTarget, (ushort)n.StampMs));
            if (m.Seat == 0) Assert.Equal((-0.5, 31.25, 9u), (Math.Round(n.VehSteer, 3), Math.Round(n.VehFwdSpeed, 2), n.VehFlags));
            if (m.Seat >= 0) Assert.Equal((1.5, -2.25, 170), (Math.Round(n.RotPitch, 2), Math.Round(n.RotRoll, 2), Math.Round(n.RotYaw, 2)));
            if (m.X > -2000 && m.HasAimTarget && m.X < 0) Assert.InRange(Math.Abs(n.AimX - m.AimX) + Math.Abs(n.AimY - m.AimY), 0, 0.05);
        }
        // In the same direction, although it does not reach so far.
        Assert.True(Snet2Motion.TryDecode(Snet2Motion.Encode(Walker with { AimX = -5234.566f, AimY = 4321.1f, AimZ = 33.25f }, 513, 7), Card, 0, out Snet2MovementNode far));
        Assert.Equal((-650, 0), (Math.Round(far.AimX - far.X), Math.Round(far.AimY - far.Y, 1)));
    }

    [Fact]
    public void ItMeasuresAThirdOfTheWholeOne()
    {
        int whole = Snet2NodeCodecs.EncodeMovement(Walker).Length, brief = Snet2Motion.Encode(Walker with { HasAimTarget = false, Armour = 0 }, 513, 7).Length;
        Assert.InRange(whole, 120, 150);
        Assert.InRange(brief, 20, 36);
        Assert.InRange(Snet2Motion.Encode(Driver, 513, 7).Length, 36, 48);
    }

    [Fact]
    public void WhatIsBrokenIsNotRead()
    {
        byte[] brief = Snet2Motion.Encode(Walker, 513, 7);
        for (int n = 0; n < brief.Length; n++) Assert.False(Snet2Motion.TryDecode(brief.AsSpan(0, n), Card, 0, out _));
        Assert.False(Snet2Motion.TryDecode([.. brief, 0], Card, 0, out _));
        Assert.False(Snet2Motion.TryDecode(brief, Card with { Slot = 3 }, 0, out _));
        var rnd = new Random(4);
        byte[] noise = new byte[100];
        for (int i = 0; i < 50_000; i++) { rnd.NextBytes(noise); (noise[0], noise[1]) = (1, 2); _ = Snet2Motion.TryDecode(noise.AsSpan(0, rnd.Next(100)), Card, 0, out _); }
    }

    [Fact]
    public void ACardGoesWithTheFirstOne_AndAfterEachChange()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(clock: () => now);
        List<byte> Turn(byte revision, bool brief = true)
        {
            now += 15;
            pacer.OfferMovement("me", 0, 0, 0, 0, (uint)now, [1]);
            pacer.OfferMovement("other", 0, 5, 0, 0, (uint)now, [1, 1, 1], new ShortMove([2], revision, [3, revision]));
            pacer.BeginTurn();
            return pacer.TakeTurn("me", 0, 350, brief).Select(t => t.Tag).ToList();
        }
        const byte Full = (byte)Snet2Tag.NodeMovement, Short = (byte)Snet2Tag.NodeMotion, Name = (byte)Snet2Tag.PlayerCard;
        Assert.Equal([Name, Full], Turn(1));
        Assert.Equal([Short], Turn(1));
        Assert.Equal([Name, Full], Turn(2));
        Assert.Equal([Short], Turn(2));
        Assert.Equal([Full], Turn(2, brief: false));
        pacer.Forget("me");   // it comes back with another connection
        Assert.Equal([Name, Full], Turn(2));
    }

    [Fact]
    public void WhoeverStandsStillIsSaidLessOften_AndAtOnceWhenItMoves()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(clock: () => now);
        int Run(int ms, bool still)
        {
            int heard = 0;
            for (long end = now + ms; now < end; now += 15)
            {
                pacer.OfferMovement("me", 0, 0, 0, 0, (uint)now, [1]);
                pacer.OfferMovement("other", 0, 5, 0, 0, (uint)now, [2], still: still);
                pacer.BeginTurn();
                heard += pacer.TakeTurn("me", 0, 350).Count;
            }
            return heard;
        }
        Assert.InRange(Run(3000, still: false), 198, 201);
        Assert.InRange(Run(3000, still: true), 16, 20);
        Assert.Equal(1, Run(15, still: false));
    }

    [Fact]
    public void OnlyWhoeverStaysAsItWas_StandsStill()
    {
        Snet2MovementNode m = Walker with { VelX = 0, VelY = 0, VelZ = 0 };
        Assert.True(Snet2Motion.IsStill(m, m with { Sequence = 9, StampMs = 5, X = m.X + 0.003, HeadingRad = m.HeadingRad + 0.004 }));
        Assert.False(Snet2Motion.IsStill(m, m with { X = m.X + 0.02 }));
        Assert.False(Snet2Motion.IsStill(m, m with { HeadingRad = m.HeadingRad + 0.03 }));
        Assert.False(Snet2Motion.IsStill(m, m with { AimZ = m.AimZ + 1 }));
        Assert.False(Snet2Motion.IsStill(m, m with { Health = 120 }));
        Assert.False(Snet2Motion.IsStill(m, m with { CombatFlags = 1 }));
        Assert.False(Snet2Motion.IsStill(Driver, Driver));
    }

    [Fact]
    public void TheRivalIsHeardAsIfItWereBeside()
    {
        long now = 1000;
        var pacer = new DeliveryPacer(clock: () => now);
        int Run(int ms)
        {
            int heard = 0;
            for (long end = now + ms; now < end; now += 15)
            {
                pacer.OfferMovement("me", 0, 0, 0, 0, (uint)now, [1]);
                pacer.OfferMovement("sniper", 0, 320, 0, 0, (uint)now, [2]);
                pacer.BeginTurn();
                heard += pacer.TakeTurn("me", 0, 350).Count;
            }
            return heard;
        }
        Assert.InRange(Run(3000), 20, 27);
        pacer.Fight("sniper", "me");
        Assert.InRange(Run(3000), 190, 201);
        Run(8000);
        Assert.InRange(Run(3000), 20, 27);
    }

    [Fact]
    public void ClothesAreToldOnceToWhoeverIsNear()
    {
        var book = new AppearanceBook();
        book.Say("A", [1]);
        Assert.Equal([1], Assert.Single(book.Missing("B", ["A", "B"], 0)));
        Assert.Empty(book.Missing("B", ["A"], 30_000));
        Assert.Empty(book.Missing("A", ["A"], 0));
        book.Say("A", [1]);
        Assert.Empty(book.Missing("B", ["A"], 30_000));
        book.Say("A", [2]);
        Assert.Equal([2], Assert.Single(book.Missing("B", ["A"], 30_000)));
        Assert.Single(book.Missing("C", ["A"], 30_000));
        Assert.Single(book.Missing("B", ["A"], 95_000));       // and again after a minute, in case its game forgot
        book.Forget("B", left: false);
        Assert.Single(book.Missing("B", ["A"], 95_000));
        book.Forget("A", left: true);
        Assert.Empty(book.Missing("C", ["A"], 200_000));
    }

    /// <summary>A line that carries so many bytes each second, with its queue.</summary>
    private static (double LateMs, int Budget) Drive(int lineBytes, double lost, bool adaptive, int neighbours)
    {
        long now = 1000;
        var pacer = new DeliveryPacer(clock: () => now);
        var budget = new LinkBudget(pacer.BytesPerSecond);
        var rnd = new Random(2);
        double queued = 0, late = 0, arrived = 0;
        int turns = 0;
        for (int i = 0; i < 2000; i++, now += 15)
        {
            pacer.OfferMovement("me", 0, 0, 0, 0, (uint)i + 1, [1]);
            if (i % 2 == 0) for (int p = 0; p < neighbours; p++) pacer.OfferMovement($"p{p}", 0, 5, 0, 0, (uint)i + 1, new byte[120]);
            pacer.BeginTurn();
            int sent = pacer.TakeTurn("me", 0, 350).Sum(t => t.Payload.Length + 3);
            double carried = Math.Min(queued + sent, lineBytes * 0.015);
            queued = Math.Min(queued + sent - carried, lineBytes * 2.0);   // the router keeps two seconds
            arrived += carried;
            double queueMs = queued * 1000 / lineBytes;
            if (i > 1000) { late += queueMs; turns++; }
            if (i % 66 != 65) continue;
            if (adaptive) pacer.SetBudget("me", budget.Hear(new LinkReport((ushort)(1000 * (rnd.NextDouble() < 0.9 ? lost : lost / 2)), (ushort)(40 + queueMs), 40, (uint)arrived), pacer.TakeWaited("me"), now));
            arrived = 0;
        }
        return (late / turns, budget.BytesPerSecond);
    }

    [Fact]
    public void ABadLineDoesNotPileUpDelay()
    {
        (double before, _) = Drive(60_000, 0, adaptive: false, neighbours: 30);
        (double after, int budget) = Drive(60_000, 0, adaptive: true, neighbours: 30);
        Assert.True(before > 1500, $"{before:0} ms with the same for everybody");
        Assert.True(after < 80, $"{after:0} ms");
        Assert.InRange(budget, 30_000, 70_000);
    }

    [Fact]
    public void AWifiThatLosesAFewPacketsKeepsItsShare_AndAGoodLineGetsMore()
    {
        Assert.InRange(Drive(5_000_000, 0.05, adaptive: true, neighbours: 20).Budget, 150_000, LinkBudget.Most);
        const int WhatTheyAllSay = 64 * 123 * 1000 / 30;
        Assert.InRange(Drive(5_000_000, 0, adaptive: true, neighbours: 64).Budget, WhatTheyAllSay * 95 / 100, WhatTheyAllSay * 130 / 100);
        Assert.Equal(150_000, Drive(5_000_000, 0, adaptive: true, neighbours: 5).Budget);   // nothing waits: there is no reason to give more
        var calm = new LinkBudget(150_000);
        for (int i = 0; i < 100; i++) calm.Hear(new LinkReport(900, 2000, 20, 0), false, 1000 + i);
        Assert.InRange(calm.BytesPerSecond, 60_000, 150_000);   // insisting in the same second changes nothing
        Assert.True(LinkReport.TryDecode(new LinkReport(12, 80, 40, 99_000).Encode(), out LinkReport r) && r == new LinkReport(12, 80, 40, 99_000));
        Assert.False(LinkReport.TryDecode(new byte[9], out _));
    }

    [Fact]
    public async Task InTheRealServer_TheShortOnesTravel_UntilTheyAreSwitchedOff()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient a = await srv.EnterAsync("a", "Alice"), b = await srv.EnterAsync("b", "B", 5), old = await srv.EnterAsync("old", "Old", 6, caps: Snet2Caps.AllImplemented & ~Snet2Caps.ShortMotion);
        uint seq = 0;
        async Task Walk(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                await a.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(Walker with { PlayerId = "a", Sequence = ++seq, X = seq * 0.1, Y = 0, Z = 0, DisplayName = "other", StampMs = seq * 30 })));
                await Task.Delay(30);
            }
        }
        await b.SendAsync(Movement("b", 1, 5));
        await old.SendAsync(Movement("old", 1, 6));
        static List<Snet2MovementNode> Moves(List<Snet2Tlv> all) => all.Where(t => t.Tag == (byte)Snet2Tag.NodeMovement).Select(t => { Assert.True(Snet2NodeCodecs.TryDecodeMovement(t.Payload, out Snet2MovementNode m)); return m; }).Where(m => m.PlayerId == "a").ToList();
        await Walk(40);
        List<Snet2MovementNode> heard = Moves(await Collect(b, 200));
        Assert.InRange(heard.Count, 25, 40);
        Assert.InRange(b.ShortMovements, 20, 40);
        Assert.All(heard, m => Assert.Equal(("Alice", 0x1122334455667788UL, 150, 50u), (m.DisplayName, m.PedModel, m.Health, m.WeaponHash)));
        Assert.Equal(heard.Select(m => m.Sequence).Order(), heard.Select(m => m.Sequence));
        Assert.Equal(4.0, heard[^1].X, 0.11);
        Assert.InRange(Moves(await Collect(old, 200)).Count, 25, 40);
        Assert.Equal(0, old.ShortMovements);

        Assert.True(ConsoleCommandProcessor.TryExecute("/netsave off", srv.Host, srv.Config));
        await Task.Delay(50);
        long before = b.ShortMovements;
        await Walk(15);
        Assert.InRange(Moves(await Collect(b, 200)).Count, 8, 15);
        Assert.InRange(b.ShortMovements, before, before + 1);
    }

    [Fact]
    public async Task TheDentsOfACar_GoToWhoeverIsNear_AndToTheOthersWhenTheyCome()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient a = await srv.EnterAsync("a", "Alice"), near = await srv.EnterAsync("near", "Near", 5), far = await srv.EnterAsync("far", "Far", 6);
        uint seq = 0;
        Task At(Snet2UdpClient who, string id, double x, uint car = 0) => who.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(
            Walker with { PlayerId = id, Sequence = ++seq, X = x, Y = 0, Z = 0, VehNetId = car, VehModel = car == 0 ? 0UL : 0x1234UL, Seat = car == 0 ? -1 : 0 })));
        static int Dents(List<Snet2Tlv> all, uint car) => all.Count(t => t.Tag == (byte)Snet2Tag.NodeVehicleDamage && Snet2NodeCodecs.TryDecodeVehicleDamage(t.Payload, out Snet2VehicleDamageNode d) && d.VehNetId == car && d.EngineHp == 700);
        await Task.WhenAll(At(a, "a", 0, 77), At(near, "near", 10), At(far, "far", 2000));
        await Task.Delay(100);
        await a.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeVehicleDamage, Snet2NodeCodecs.EncodeVehicleDamage(new Snet2VehicleDamageNode(77, 700, 800, 1, 2, 3, new byte[8]))));
        Assert.InRange(Dents(await Collect(near, 700), 77), 1, 2);   // at once, and again the sure way
        Assert.Equal(0, Dents(await Collect(far, 100), 77));
        Assert.Equal(0, Dents(await Collect(near, 600), 77));

        await At(far, "far", 20);
        Assert.Equal(1, Dents(await Collect(far, 700), 77));

        // Whoever comes when it is already on foot is not told of a car that it is not in.
        await At(a, "a", 0);
        Snet2UdpClient late = await srv.EnterAsync("late", "Late", 7);
        await At(late, "late", 10);
        Assert.Equal(0, Dents(await Collect(late, 700), 77));
    }
}
