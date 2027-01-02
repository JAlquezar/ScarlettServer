using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>The rules of the entity contract, one by one.</summary>
public sealed class EntityRegistryTests
{
    private long _now = 100_000;

    private EntityRegistry New(EntityAuthorityMode mode = EntityAuthorityMode.All, EntityRegistryOptions? options = null)
    {
        var r = new EntityRegistry(options);
        r.SetMode(mode);
        return r;
    }

    private EntityOutboundBatch Place(EntityRegistry r, string id, double x, double y = 0, int seat = -1, uint veh = 0, int bucket = 0, bool capable = true, bool bot = false) =>
        r.UpdatePeer(new EntityPeerUpdate(id, bucket, x, y, 0, seat, veh, capable, bot), _now);

    private Snet2SpawnPermit Spawn(
        EntityRegistry r, string id, double x, double y = 0, Snet2EntityOrigin origin = Snet2EntityOrigin.Player,
        Snet2EntityKind kind = Snet2EntityKind.Vehicle, uint request = 1, Snet2SpawnFlags flags = 0, ulong model = 0x77, byte[]? metadata = null)
    {
        EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq
        {
            RequestId = request, Kind = kind, Origin = origin, Flags = (ushort)flags, ModelHash = model, X = x, Y = y, Health = 1000, Metadata = metadata ?? [],
        }, _now);
        EntityOutboundMessage m = b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit);
        Assert.Equal(id, m.PlayerId);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(m.Payload, out Snet2SpawnPermit permit));
        return permit;
    }

    private EntityOutboundBatch Pose(EntityRegistry r, string id, uint net, uint epoch, uint seq, double x, double y = 0, Snet2SeatOccupant[]? seats = null, uint link = 0) =>
        r.HandleSnapshot(id, new Snet2EntitySnapshot { NetId = net, OwnerEpoch = epoch, Sequence = seq, X = x, Y = y, Health = 900, SeatOccupants = seats, LinkedNetId = link }, _now);

    private EntityOutboundBatch Say(EntityRegistry r, string id, uint net, Snet2EntityStateKind state = Snet2EntityStateKind.Ready, uint? epoch = null) =>
        r.HandleState(id, [new Snet2EntityStateItem(net, epoch ?? See(r, net).OwnerEpoch, state)], _now);

    private EntityOutboundBatch Tick(EntityRegistry r, int ms = 500)
    {
        _now += ms;
        return r.Tick(_now);
    }

    private static EntityView See(EntityRegistry r, uint net)
    {
        Assert.True(r.TryGet(net, out EntityView e), $"0x{net:x} is not registered");
        return e;
    }

    private static List<Snet2OwnerTransfer> Transfers(EntityOutboundBatch b, string to) =>
        b.Messages.Where(m => m.PlayerId == to && m.Tag == (byte)Snet2Tag.OwnerTransfer)
            .Select(m => { Assert.True(Snet2EntityCodecs.TryDecodeOwnerTransfer(m.Payload, out Snet2OwnerTransfer t)); return t; }).ToList();

    private static List<uint> Despawned(EntityOutboundBatch b, string to) =>
        b.Messages.Where(m => m.PlayerId == to && m.Tag == (byte)Snet2Tag.EntityDespawn)
            .Select(m => { Assert.True(Snet2EntityCodecs.TryDecodeEntityDespawn(m.Payload, out Snet2EntityDespawn d)); return d.NetId; }).ToList();

    private static int Count(EntityOutboundBatch b, string to, Snet2Tag tag) => b.Messages.Count(m => m.PlayerId == to && m.Tag == (byte)tag);

    /// <summary>A drives its own car and B, next to it, has a copy.</summary>
    private (EntityRegistry R, uint Net) CarOfA(EntityAuthorityMode mode = EntityAuthorityMode.All)
    {
        EntityRegistry r = New(mode);
        Place(r, "A", 0);
        Place(r, "B", 10);
        uint net = Spawn(r, "A", 0).NetId;
        Place(r, "A", 0, seat: 0, veh: net);
        Tick(r);
        Say(r, "B", net);
        return (r, net);
    }

    [Fact]
    public void Offer_IsMadeOnlyWhenTurnedOn_AndCountsOnceAnswered()
    {
        EntityRegistry r = New(EntityAuthorityMode.Off);
        EntityOutboundBatch Move(string id) => r.UpdatePeer(new EntityPeerUpdate(id, 0, 1, 0, 0, -1, 0, Capable: false, Offer: true), _now);
        static int RulesFor(EntityOutboundBatch b, string id) => b.Messages.Count(m => m.PlayerId == id && m.Tag == (byte)Snet2Tag.EntityRules);
        Assert.True(Move("new").IsEmpty);
        Assert.True(Move("old").IsEmpty); // a client from before the registry: it never answers

        EntityOutboundBatch on = r.SetMode(EntityAuthorityMode.Vehicles);
        Assert.Equal((1, 1), (RulesFor(on, "new"), RulesFor(on, "old")));
        Assert.True(Move("new").IsEmpty); // offered once, the channel repeats it if it gets lost
        EntityOutboundBatch Ask(string id, uint request) =>
            r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = request, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 1, X = 1 }, _now);
        Assert.True(Ask("new", 1).IsEmpty);

        Assert.True(Snet2EntityCodecs.TryDecodeEntityRules(on.Messages.First(m => m.PlayerId == "new").Payload, out Snet2EntityRules rules));
        r.HandleState("new", [new(0, rules.Generation + 1, Snet2EntityStateKind.Ready)], _now); // answers something else
        Assert.True(Ask("new", 2).IsEmpty);
        r.HandleState("new", [new(0, rules.Generation, Snet2EntityStateKind.Ready)], _now);
        Move("new");
        Assert.Equal(Snet2SpawnPermitResult.Granted, Spawn(r, "new", 1, request: 3).Result);

        EntityOutboundBatch off = r.SetMode(EntityAuthorityMode.Off);
        Assert.Equal((1, 0), (RulesFor(off, "new"), RulesFor(off, "old")));
        Assert.Equal(1, RulesFor(r.SetMode(EntityAuthorityMode.All), "new"));
        Assert.Equal(Snet2SpawnPermitResult.Granted, Spawn(r, "new", 1, request: 4).Result); // known for the rest of the session
    }

    [Fact]
    public void Off_AnswersNothingAndStoresNothing()
    {
        EntityRegistry r = New(EntityAuthorityMode.Off);
        Assert.True(Place(r, "A", 0).IsEmpty);
        Assert.True(r.HandleSpawn("A", new Snet2EntitySpawnReq { RequestId = 1, ModelHash = 1 }, _now).IsEmpty);
        Assert.True(r.HandleClaim("A", new Snet2OwnerClaimReq { NetId = 1 }, _now).IsEmpty);
        Assert.True(r.HandleDamage("A", new Snet2EntityDamage { NetId = 1, Amount = 5, Kind = Snet2EntityDamageKind.Body }, _now).IsEmpty);
        Assert.True(Tick(r).IsEmpty);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void ChangingTheMode_TellsEverybodyAndStartsAnotherGeneration()
    {
        (EntityRegistry r, _) = CarOfA();
        uint before = r.Generation;
        EntityOutboundBatch off = r.SetMode(EntityAuthorityMode.Off);
        Assert.Equal(0, r.Count);
        Assert.Equal(before + 1, r.Generation);
        foreach (string id in new[] { "A", "B" })
        {
            EntityOutboundMessage m = Assert.Single(off.Messages, m => m.PlayerId == id);
            Assert.True(Snet2EntityCodecs.TryDecodeEntityRules(m.Payload, out Snet2EntityRules rules));
            Assert.Equal(EntityAuthorityMode.Off, rules.Mode);
        }
        Assert.Equal(2, r.SetMode(EntityAuthorityMode.Vehicles).Messages.Count);
    }

    [Fact]
    public void ClientsWithoutTheCapability_GetNothing()
    {
        EntityRegistry r = New();
        Place(r, "A", 0);
        Assert.True(Place(r, "old", 5, capable: false).IsEmpty);
        uint net = Spawn(r, "A", 0).NetId;
        Assert.DoesNotContain(Tick(r).Messages, m => m.PlayerId == "old");
        Assert.DoesNotContain("old", See(r, net).Scope);
    }

    [Fact]
    public void Ids_AreNeverReusedNorMixedWithTheOnesOfThePreviousSystem()
    {
        EntityRegistry r = New();
        Place(r, "A", 0, seat: 0, veh: EntityRegistry.FirstNetId);
        uint first = Spawn(r, "A", 0).NetId;
        Assert.Equal(EntityRegistry.FirstNetId + 1, first);
        Say(r, "A", first, Snet2EntityStateKind.Gone);
        Assert.True(Spawn(r, "A", 0, request: 2).NetId > first);
    }

    [Fact]
    public void Spawn_ChecksDistanceModelMetadataAndRate()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { SpawnsPerSecond = 24 });
        Place(r, "A", 0);
        Assert.Equal(Snet2SpawnPermitResult.Scope, Spawn(r, "A", 26).Result);
        Assert.Equal(Snet2SpawnPermitResult.Scope, Spawn(r, "A", double.NaN, request: 2).Result);
        Assert.Equal(Snet2SpawnPermitResult.Model, Spawn(r, "A", 0, request: 3, model: 0).Result);
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Spawn(r, "A", 0, request: 4, kind: Snet2EntityKind.Ped).Result);
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Spawn(r, "A", 0, request: 5, origin: Snet2EntityOrigin.Script).Result);
        for (uint i = 6; i <= 24; i++) Spawn(r, "A", 26, request: i);
        Assert.Equal(Snet2SpawnPermitResult.RateLimit, Spawn(r, "A", 0, request: 25).Result);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void Spawn_TheSameRequestTwice_GivesTheSameCar()
    {
        EntityRegistry r = New();
        Place(r, "A", 0);
        Snet2SpawnPermit one = Spawn(r, "A", 0, request: 9), two = Spawn(r, "A", 0, request: 9);
        Assert.Equal(one.NetId, two.NetId);
        Assert.Equal(1, r.Count);
    }

    [Fact]
    public void Spawn_RepeatedAfterACut_NeverLeavesTwoOwners()
    {
        (EntityRegistry r, uint net) = CarOfA(); // request 1
        r.RemovePeer("B", _now);
        Place(r, "B", 10);
        Tick(r);
        Say(r, "B", net);
        Place(r, "A", 0);
        Tick(r, 4100);
        Assert.Equal("B", See(r, net).Owner);
        Snet2SpawnPermit back = Spawn(r, "A", 0, request: 1);
        Assert.Equal((net, "A", See(r, net).OwnerEpoch), (back.NetId, See(r, net).Owner, back.OwnerEpoch));

        Place(r, "B", 1, seat: 0, veh: net);
        Snet2SpawnPermit no = Spawn(r, "A", 0, request: 1);
        Assert.Equal((Snet2SpawnPermitResult.Quota, 0u, "B"), (no.Result, no.NetId, See(r, net).Owner));
    }

    [Fact]
    public void Spawn_PastTheLimit_RemovesTheOldestEmptyCar()
    {
        EntityRegistry r = New();
        Place(r, "A", 0);
        var ids = new List<uint>();
        for (uint i = 0; i < 6; i++) { ids.Add(Spawn(r, "A", 0, request: i + 1).NetId); _now += 200; }
        Place(r, "A", 0, seat: 0, veh: ids[0]);
        uint extra = Spawn(r, "A", 0, request: 50).NetId;
        Assert.Equal(6, r.Count);
        Assert.True(r.TryGet(ids[0], out _)); // somebody is inside
        Assert.False(r.TryGet(ids[1], out _));
        Assert.True(r.TryGet(extra, out _));
    }

    [Fact]
    public void Pose_OnlyTheOwnerWithTheCurrentEpochAndANewSequence()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Assert.Equal(1, Count(Pose(r, "A", net, 1, 5, 3), "B", Snet2Tag.EntitySnapshot));
        Assert.True(Pose(r, "A", net, 1, 5, 4).IsEmpty);
        Assert.True(Pose(r, "A", net, 1, 4, 4).IsEmpty);
        Assert.True(Pose(r, "A", net, 2, 6, 4).IsEmpty);
        Assert.True(Pose(r, "A", net, 0, 6, 4).IsEmpty);
        Assert.True(Pose(r, "B", net, 1, 6, 4).IsEmpty);
        Assert.True(Pose(r, "A", net, 1, 6, double.PositiveInfinity).IsEmpty);
        Assert.Equal((3.0, 5u), (See(r, net).X, See(r, net).Sequence));
    }

    [Fact]
    public void Pose_FarAwayViewersGetFewer()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "C", 150);
        Place(r, "D", 300);
        Tick(r);
        int near = 0, middle = 0, far = 0;
        for (uint s = 1; s <= 40; s++)
        {
            EntityOutboundBatch b = Pose(r, "A", net, 1, s, 0);
            near += Count(b, "B", Snet2Tag.EntitySnapshot);
            middle += Count(b, "C", Snet2Tag.EntitySnapshot);
            far += Count(b, "D", Snet2Tag.EntitySnapshot);
        }
        Assert.Equal((40, 20, 10), (near, middle, far));
    }

    [Fact]
    public void Wheel_FirstOneInDrives_AndTheOtherIsRefused()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "A", 0);
        Assert.Equal("A", See(r, net).Owner); // getting out does not change the owner
        Place(r, "C", 2);
        EntityOutboundBatch take = Place(r, "B", 1, seat: 0, veh: net);
        Assert.Equal(("B", 2u), (See(r, net).Owner, See(r, net).OwnerEpoch));
        Assert.Equal("B", Assert.Single(Transfers(take, "A")).OwnerPeerId);

        Snet2OwnerTransfer no = Assert.Single(Transfers(Place(r, "C", 2, seat: 0, veh: net), "C"));
        Assert.Equal((Snet2OwnerTransferReason.Denied, "B", 2u), (no.Reason, no.OwnerPeerId, no.OwnerEpoch));
        Assert.Equal("B", See(r, net).Players[0]);
        Assert.Single(r.GetAll()[0].Players);
    }

    [Fact]
    public void Seats_NeedToBeNear_AndEachPlayerHasOne()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "B", 16, seat: 1, veh: net);
        Assert.DoesNotContain(1, See(r, net).Players.Keys);
        Place(r, "B", 5, seat: 1, veh: net);
        Place(r, "B", 5, seat: 2, veh: net);
        Assert.Equal(["A", "B"], See(r, net).Players.Values.Order());
        Assert.Equal("B", See(r, net).Players[2]);
        Place(r, "B", 5);
        Assert.Equal(["A"], See(r, net).Players.Values);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void AfterACut_TheDriverGetsTheCarBackWhereverItIs()
    {
        (EntityRegistry r, uint net) = CarOfA();
        r.RemovePeer("A", _now);
        Assert.Equal("B", See(r, net).Owner);
        Place(r, "A", 900, seat: 0, veh: net);
        Assert.Equal("A", See(r, net).Owner);
        // Somebody who never drove it cannot do the same.
        Pose(r, "A", net, See(r, net).OwnerEpoch, 1, 900);
        Place(r, "A", 900);
        Place(r, "C", 0, seat: 0, veh: net);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void Driver_NeverLosesTheCar()
    {
        (EntityRegistry r, uint net) = CarOfA();
        for (int i = 0; i < 30; i++) Tick(r, 1000); // no poses at all
        Assert.Equal(("A", 1u), (See(r, net).Owner, See(r, net).OwnerEpoch));
        Assert.Equal(Snet2OwnerTransferReason.Denied, Assert.Single(Transfers(
            r.HandleClaim("B", new Snet2OwnerClaimReq { NetId = net, Reason = Snet2OwnerClaimReason.DriverSeat }, _now), "B")).Reason);
    }

    [Fact]
    public void Pushing_NeedsAnEmptyCarNearbyAndTime()
    {
        (EntityRegistry r, uint net) = CarOfA();
        var push = new Snet2OwnerClaimReq { NetId = net, Reason = Snet2OwnerClaimReason.Interaction };
        Place(r, "B", 3);
        r.HandleClaim("B", push, _now);
        Assert.Equal("A", See(r, net).Owner); // A is still inside
        Place(r, "A", 0);
        Place(r, "B", 9);
        r.HandleClaim("B", push, _now);
        Assert.Equal("A", See(r, net).Owner); // too far
        Place(r, "B", 3);
        _now += 2000;
        r.HandleClaim("B", push, _now);
        Assert.Equal("B", See(r, net).Owner);
        r.HandleClaim("A", push, _now + 100);
        Assert.Equal("B", See(r, net).Owner); // too soon
        _now += 2100;
        r.HandleClaim("A", push, _now);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void BeingCloser_IsNoReasonToChange()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "A", 100);
        Place(r, "B", 0);
        for (uint s = 1; s <= 120; s++) { Pose(r, "A", net, 1, s, 0); Tick(r, 250); }
        Assert.Equal(("A", 1u), (See(r, net).Owner, See(r, net).OwnerEpoch));
    }

    [Fact]
    public void OwnerFarAway_HandsOverOnlyToWhoHasTheCar()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "C", 1); // nearer than B, but its game has not created it yet
        Place(r, "A", 0);
        Tick(r, 2500);
        Pose(r, "A", net, 1, 1, 0);
        Place(r, "A", 401);
        EntityOutboundBatch b = Tick(r);
        Assert.Equal("B", See(r, net).Owner);
        Assert.Equal(Snet2OwnerTransferReason.OutOfRange, Assert.Single(Transfers(b, "B")).Reason);
    }

    [Fact]
    public void LateMovement_DoesNotTakeAnybodyOutOfTheCar()
    {
        (EntityRegistry r, uint net) = CarOfA();
        void Move(int seat, uint sequence) =>
            r.UpdatePeer(new EntityPeerUpdate("B", 0, 1, 0, 0, seat, seat < 0 ? 0 : net, true, Sequence: sequence), _now);
        string? Passenger() => See(r, net).Players.GetValueOrDefault(1);
        Move(-1, 10);
        Move(1, 12);
        Assert.Equal("B", Passenger());
        Move(-1, 11); // sent before sitting down
        Move(-1, 12); // the same number again
        Assert.Equal("B", Passenger());
        Move(-1, 13);
        Assert.Null(Passenger());
        Move(1, 14);
        r.ResetPeer("B"); // a new connection counts from the start
        Move(-1, 1);
        Assert.Null(Passenger());
    }

    [Fact]
    public void OwnerSilent_AnotherOneTakesOver_AndItDoesNotComeBackAtOnce()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "A", 0);
        Say(r, "B", net);
        Tick(r, 4100);
        Assert.Equal("B", See(r, net).Owner);
        Tick(r, 4100); // B is silent too, but A has shown no sign of life
        Assert.Equal("B", See(r, net).Owner);
    }

    [Fact]
    public void OwnerSilent_WhenItIsTheOnlyOneLeft_TakesTheCarBackAtOnce()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "A", 0);
        Say(r, "A", net);
        Say(r, "B", net);
        Tick(r, 4100);
        Assert.Equal("B", See(r, net).Owner);
        // A is back, but with nothing of its own it has no pose to send that would prove it.
        r.RemovePeer("B", _now);
        Tick(r, 300);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void PlayerCarWithoutCandidates_WaitsAndIsAdoptedOrRemoved()
    {
        (EntityRegistry r, uint net) = CarOfA();
        r.RemovePeer("B", _now);
        r.RemovePeer("A", _now);
        Assert.Equal("", See(r, net).Owner);
        Place(r, "C", 5);
        Tick(r, 60_000);
        Assert.Contains("C", See(r, net).Scope);
        Assert.Equal("", See(r, net).Owner);
        Assert.Equal(Snet2OwnerTransferReason.Adopted, Assert.Single(Transfers(Say(r, "C", net), "C")).Reason);
        Assert.Equal("C", See(r, net).Owner);

        r.RemovePeer("C", _now);
        Tick(r, 89_000);
        Assert.Equal(1, r.Count);
        Tick(r, 1500);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void Bots_NeverInherit_AndTheirCarsGoWithThem()
    {
        EntityRegistry r = New();
        Place(r, "bot", 0, bot: true);
        Place(r, "A", 5);
        uint mine = Spawn(r, "A", 5).NetId, its = Spawn(r, "bot", 0).NetId;
        Tick(r);
        Say(r, "bot", mine);
        Say(r, "A", its);
        Place(r, "bot", 0, seat: 0, veh: mine, bot: true);
        Assert.Equal("A", See(r, mine).Owner);
        r.RemovePeer("A", _now);
        Assert.Equal("", See(r, mine).Owner);
        r.RemovePeer("bot", _now);
        Assert.False(r.TryGet(its, out _));
    }

    [Fact]
    public void BotCar_CanBeTakenByAPlayer()
    {
        EntityRegistry r = New();
        Place(r, "bot", 0, bot: true);
        Place(r, "A", 5);
        uint net = Spawn(r, "bot", 0).NetId;
        Tick(r);
        Say(r, "A", net);
        Place(r, "A", 2, seat: 0, veh: net);
        Assert.Equal("A", See(r, net).Owner);
        r.RemovePeer("bot", _now);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void Scope_HasDifferentDistancesInAndOut_AndFollowsTheServerRadius()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "C", 345);
        Tick(r);
        Assert.DoesNotContain("C", See(r, net).Scope);
        Place(r, "C", 335);
        Assert.Equal(1, Count(Tick(r), "C", Snet2Tag.EntityCreate));
        Place(r, "C", 395);
        Tick(r);
        Assert.Contains("C", See(r, net).Scope);
        Place(r, "C", 405);
        Assert.Equal([net], Despawned(Tick(r), "C"));

        r.SetScopeRadius(100);
        Place(r, "B", 120);
        Assert.Equal([net], Despawned(Tick(r), "B"));
        Assert.Contains("A", See(r, net).Scope);
    }

    [Fact]
    public void OtherWorlds_DoNotSeeEachOther()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Place(r, "B", 10, bucket: 7);
        Tick(r);
        Assert.DoesNotContain("B", See(r, net).Scope);
        Place(r, "B", 1, seat: 0, veh: net, bucket: 7);
        Assert.Equal("A", See(r, net).Owner);
    }

    /// <summary>A race has a world of its own: the traffic of the street must not stay standing on the track.</summary>
    [Fact]
    public void WhoeverGoesToAnotherWorld_StopsHavingWhatWasInTheOne()
    {
        (EntityRegistry r, uint net) = CarOfA();
        uint own = Spawn(r, "B", 12, origin: Snet2EntityOrigin.Ambient, request: 2).NetId;
        Place(r, "B", 10, bucket: 7);
        EntityOutboundBatch b = Tick(r);
        Assert.Equal([net, own], Despawned(b, "B").Order());
        Assert.Empty(Despawned(Tick(r), "B"));
        Place(r, "B", 10);
        Assert.Equal(1, Count(Tick(r), "B", Snet2Tag.EntityCreate));
    }

    [Fact]
    public void WhoeverGoesWithTheirCar_KeepsIt_AndTheOnesThatGoTooDoNotSeeItGo()
    {
        (EntityRegistry r, uint net) = CarOfA();
        uint epoch = See(r, net).OwnerEpoch;
        r.SetBucket(net, 7);
        r.MovePeer("A", 7);
        r.MovePeer("B", 7);
        EntityOutboundBatch b = Tick(r);
        Place(r, "A", 0, seat: 0, veh: net, bucket: 7);
        Place(r, "B", 10, bucket: 7);
        EntityOutboundBatch later = Tick(r);
        Assert.Equal(("A", epoch), (See(r, net).Owner, See(r, net).OwnerEpoch));
        Assert.Empty(Despawned(b, "A").Concat(Despawned(b, "B")).Concat(Despawned(later, "A")).Concat(Despawned(later, "B")));
        Assert.Equal(0, Count(b, "B", Snet2Tag.EntityCreate) + Count(later, "B", Snet2Tag.EntityCreate));
        Assert.False(r.MovePeer("nobody", 7));
    }

    [Fact]
    public void CopyThatCannotBeCreated_StopsBeingSentForAWhile()
    {
        (EntityRegistry r, uint net) = CarOfA();
        Assert.Equal([net], Despawned(Say(r, "B", net, Snet2EntityStateKind.Failed), "B"));
        Assert.Equal(0, Count(Tick(r, 30_000), "B", Snet2Tag.EntityCreate));
        Assert.Equal(1, Count(Tick(r, 31_000), "B", Snet2Tag.EntityCreate));
    }

    [Fact]
    public void OwnerOfSomethingItNoLongerHas_SaysSo()
    {
        (EntityRegistry r, uint net) = CarOfA();
        var b = new EntityClient("B");
        Place(r, "A", 0);
        EntityOutboundBatch change = r.RemovePeer("A", _now);
        Say(r, "B", net, Snet2EntityStateKind.Gone, epoch: 1); // crossed with the change: too old
        Assert.Equal("B", See(r, net).Owner);
        foreach (EntityOutboundMessage m in change.Messages) b.OnMessage(new Snet2Tlv(m.Tag, m.Payload), _now);
        (Snet2Tlv answer, bool reliable) = Assert.Single(b.Step(_now));
        Assert.True(reliable);
        r.HandleState("B", Decode(answer), _now);
        Assert.Equal("", See(r, net).Owner);

        static Snet2EntityStateItem[] Decode(Snet2Tlv t)
        {
            Assert.True(Snet2EntityCodecs.TryDecodeEntityState(t.Payload, out Snet2EntityStateItem[] items));
            return items;
        }
    }

    [Fact]
    public void AfterReconnecting_APoseThatOvertakesTheCreation_DoesNotLoseTheCar()
    {
        var c = new EntityClient("B") { CreateDelayMs = 0 };
        Snet2Tlv Create(uint epoch) => new((byte)Snet2Tag.EntityCreate, Snet2EntityCodecs.EncodeEntityCreate(new Snet2EntityCreate
        {
            NetId = 7, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 1, OwnerPeerId = "A", OwnerEpoch = epoch,
        }));
        c.OnMessage(new Snet2Tlv((byte)Snet2Tag.EntityRules, Snet2EntityCodecs.EncodeEntityRules(new Snet2EntityRules { Mode = EntityAuthorityMode.Vehicles, Generation = 1 })), _now);
        c.OnMessage(Create(1), _now);
        Assert.Single(c.Step(_now));
        c.OnNewSession(_now);
        c.OnMessage(new Snet2Tlv((byte)Snet2Tag.EntitySnapshot, Snet2EntityCodecs.EncodeEntitySnapshot(
            new Snet2EntitySnapshot { NetId = 7, OwnerEpoch = 3, Sequence = 1, X = 4 })), _now);
        c.OnMessage(Create(2), _now);
        Assert.Single(c.Step(_now)); // says again that it has it
        c.Step(_now + 6000);
        Assert.Equal((3u, 4.0), (c.Copies[7].Epoch, c.Copies[7].X));
    }

    // ---- Traffic, pedestrians and trailers

    private (EntityRegistry R, uint Net) TrafficOfA(EntityAuthorityMode mode = EntityAuthorityMode.All)
    {
        EntityRegistry r = New(mode);
        Place(r, "A", 10);
        Tick(r);
        Place(r, "B", 30);
        Tick(r);
        Snet2SpawnPermit p = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient);
        Assert.Equal(Snet2SpawnPermitResult.Granted, p.Result);
        Tick(r);
        Say(r, "B", p.NetId);
        return (r, p.NetId);
    }

    [Fact]
    public void Traffic_OnlyTheHolderOfTheCellRegistersIt()
    {
        (EntityRegistry r, _) = TrafficOfA();
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Spawn(r, "B", 50, origin: Snet2EntityOrigin.Ambient).Result);
        Assert.Equal("A", r.GetCells()[(0, 0, 0)]);
        Place(r, "A", 270); // B is much closer now
        Tick(r, 600);
        Assert.Equal("A", r.GetCells()[(0, 0, 0)]);
        Place(r, "A", 160 + 281);
        Tick(r, 600);
        Assert.Equal("B", r.GetCells()[(0, 0, 0)]);
    }

    [Theory]
    [InlineData(EntityAuthorityMode.Vehicles, false, false, false)]
    [InlineData(EntityAuthorityMode.Traffic, true, true, false)]
    [InlineData(EntityAuthorityMode.All, true, true, true)]
    public void Mode_DecidesWhatIsRegistered(EntityAuthorityMode mode, bool cars, bool seated, bool walking)
    {
        EntityRegistry r = New(mode);
        Place(r, "A", 10);
        Tick(r);
        bool Granted(uint request, Snet2EntityKind kind, Snet2SpawnFlags flags) =>
            Spawn(r, "A", 20, origin: Snet2EntityOrigin.Ambient, kind: kind, request: request, flags: flags).Result == Snet2SpawnPermitResult.Granted;
        Assert.Equal(cars, Granted(1, Snet2EntityKind.Vehicle, 0));
        Assert.Equal(seated, Granted(2, Snet2EntityKind.Ped, Snet2SpawnFlags.Seated));
        Assert.Equal(walking, Granted(3, Snet2EntityKind.Ped, 0));
        Assert.Equal(walking, Granted(4, Snet2EntityKind.Vehicle, Snet2SpawnFlags.Trailer));
    }

    [Fact]
    public void Traffic_HasLimitsPerCellAndPerPlayer()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { SpawnsPerSecond = 1000, AmbientVehiclesPerCell = 5, AmbientVehiclesPerOwner = 8 });
        Place(r, "A", 80, 80);
        Tick(r);
        uint request = 0;
        int In(double x) => Enumerable.Range(0, 10).Count(_ =>
            Spawn(r, "A", x, 80, Snet2EntityOrigin.Ambient, request: ++request).Result == Snet2SpawnPermitResult.Granted);
        Assert.Equal(5, In(80));
        Assert.Equal(3, In(200));
        Assert.Equal(Snet2SpawnPermitResult.Granted, Spawn(r, "A", 80, 80, Snet2EntityOrigin.Ambient, Snet2EntityKind.Ped, ++request).Result);
    }

    [Fact]
    public void Traffic_WithAFullQuota_WhatIsFarGivesItsPlaceToWhatIsNear()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { SpawnsPerSecond = 1000, AmbientVehiclesPerCell = 3, AmbientVehiclesPerOwner = 4 });
        Place(r, "A", 10, 80);
        Tick(r);
        uint request = 0;
        Snet2SpawnPermit Ask(double x) => Spawn(r, "A", x, 80, Snet2EntityOrigin.Ambient, request: ++request);
        uint[] ids = new[] { 150.0, 155, 158, 300 }.Select(x => Ask(x).NetId).ToArray();
        Assert.All(ids, id => Assert.NotEqual(0u, id));
        // Not much closer than the farthest one: nothing changes.
        Assert.Equal(Snet2SpawnPermitResult.Quota, Ask(290).Result);
        // Its cell is full: one of the same cell leaves, although there is another one farther away.
        Assert.Equal(Snet2SpawnPermitResult.Granted, Ask(20).Result);
        Assert.Equal([ids[0], ids[1], ids[3]], r.GetAll().Where(e => e.X > 100).Select(e => e.NetId));
        // With somebody else beside them they are not far for everybody.
        Place(r, "B", 150, 80);
        Assert.Equal(Snet2SpawnPermitResult.Quota, Ask(25).Result);
        // Nor when somebody has them in sight, although the new one is much closer.
        Place(r, "B", 230, 80);
        Assert.Equal(Snet2SpawnPermitResult.Quota, Ask(25).Result);
        Assert.Equal(4, r.Count);
    }

    [Fact]
    public void Traffic_EachPlayerSeesTheNearestOnes()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions
        {
            SpawnsPerSecond = 1000, AmbientVehiclesPerCell = 100, AmbientVehiclesPerOwner = 100, AmbientVehiclesPerViewer = 4, CreatesPerPass = 100,
        });
        Place(r, "A", 10);
        Tick(r);
        uint[] ids = Enumerable.Range(0, 8).Select(i => Spawn(r, "A", 10 + i * 15, origin: Snet2EntityOrigin.Ambient, request: (uint)i + 1).NetId).ToArray();
        Place(r, "B", 0);
        Tick(r);
        Assert.Equal(ids[..4], r.GetAll().Where(e => e.Scope.Contains("B")).Select(e => e.NetId));
        Assert.All(ids, id => Assert.Contains("A", See(r, id).Scope));
    }

    [Fact]
    public void Traffic_WhoeverHasALotOfItsOwn_StillSeesTheNearestOfTheOthers()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { AmbientPedsPerViewer = 4, AmbientCopiesMin = 2, AmbientPedsPerOwner = 4, AmbientPedsPerGame = 4 });
        Place(r, "A", 10);
        Place(r, "B", 170); // the next cell
        Tick(r);
        for (uint i = 0; i < 4; i++) Assert.Equal(Snet2SpawnPermitResult.Granted, Spawn(r, "A", 20 + i, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 10 + i).Result);
        uint[] others = [.. Enumerable.Range(0, 3).Select(i => Spawn(r, "B", 180 + i * 10, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 20 + (uint)i).NetId)];
        Tick(r);
        Tick(r);
        // Its own four already fill the budget, and even so the two nearest ones are there.
        Assert.Equal([true, true, false], others.Select(id => See(r, id).Scope.Contains("A")));
    }

    [Fact]
    public void Traffic_OfAFullStreet_IsSharedAndSeenByWhoeverHasTheirOwn()
    {
        // As it was with players: one had 65 cars, and of those that the other one had beside them they only saw 16.
        EntityRegistry r = New(options: new EntityRegistryOptions { SpawnsPerSecond = 1000 });
        Place(r, "A", 10);
        Place(r, "B", 170); // the next cell
        Tick(r);
        for (uint i = 0; i < 35; i++) Assert.Equal(Snet2SpawnPermitResult.Granted, Spawn(r, "A", 5 + i * 4, origin: Snet2EntityOrigin.Ambient, request: 100 + i).Result);
        uint[] others = [.. Enumerable.Range(0, 40).Select(i => Spawn(r, "B", 165 + i, origin: Snet2EntityOrigin.Ambient, request: 200 + (uint)i).NetId)];
        Assert.DoesNotContain(0u, others);
        for (int i = 0; i < 6; i++) Tick(r);
        Assert.All(others, id => Assert.Contains("A", See(r, id).Scope));
        Assert.Equal(75, r.GetAll().Count(e => e.Scope.Contains("B")));
    }

    [Fact]
    public void Traffic_ThatTheOwnersGameRemoves_IsInheritedNearbyOrDeleted()
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        Say(r, "A", net, Snet2EntityStateKind.Gone, epoch: 0);
        Assert.Equal("A", See(r, net).Owner); // about another ownership
        Assert.Equal([net], Despawned(Say(r, "A", net, Snet2EntityStateKind.Gone), "A"));
        Assert.Equal("B", See(r, net).Owner);
        Assert.Equal([net], Despawned(Say(r, "B", net, Snet2EntityStateKind.Gone), "B"));
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void Traffic_IsNeverHandedBackToWhoeverGaveItUp()
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        Say(r, "A", net, Snet2EntityStateKind.Gone);
        Assert.Equal("B", See(r, net).Owner);
        // A sees it again as something of B, and its game makes a copy.
        for (int i = 0; i < 24; i++) { _now += 250; Pose(r, "B", net, 2, (uint)i + 1, 50); r.Tick(_now); }
        Say(r, "A", net);
        Assert.Contains("A", See(r, net).Ready);
        Say(r, "B", net, Snet2EntityStateKind.Gone, epoch: 2);
        Assert.Equal(0, r.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Traffic_DoesNotVanishInFrontOfWhoeverGaveItUpBefore(bool inside)
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        Say(r, "A", net, Snet2EntityStateKind.Gone);
        for (int i = 0; i < 24; i++) { _now += 250; Pose(r, "B", net, 2, (uint)i + 1, 50); r.Tick(_now); }
        Say(r, "A", net);
        if (inside) Place(r, "A", 50, seat: 1, veh: net);
        // Its owner did not give it up: they left the game.
        r.RemovePeer("B", _now);
        Tick(r);
        Assert.Equal("A", See(r, net).Owner);
    }

    [Fact]
    public void Traffic_WithAPassenger_IsNotDeletedWhenItsOwnerGivesItUp()
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        Say(r, "B", net, Snet2EntityStateKind.Gone);
        Place(r, "B", 50, seat: 1, veh: net);
        Say(r, "A", net, Snet2EntityStateKind.Gone);
        Assert.Equal("", See(r, net).Owner);
        // Its game has it again, and from then on it is the one in charge.
        for (int i = 0; i < 24; i++) { _now += 250; r.Tick(_now); }
        Say(r, "B", net);
        Tick(r);
        Assert.Equal("B", See(r, net).Owner);
    }

    [Fact]
    public void Traffic_WithoutPosesOrCandidates_IsDeleted()
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        r.RemovePeer("B", _now);
        Tick(r, 9000);
        Assert.True(r.TryGet(net, out _));
        Tick(r, 1500);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public void Traffic_BecomesAPlayerCarWhenSomebodyDrivesIt()
    {
        (EntityRegistry r, uint net) = TrafficOfA();
        Place(r, "B", 45, seat: 0, veh: net);
        EntityView e = See(r, net);
        Assert.Equal((Snet2EntityOrigin.Player, "B", 2u), (e.Origin, e.Owner, e.OwnerEpoch));
        Place(r, "B", 45);
        Assert.Equal(Snet2EntityOrigin.Player, See(r, net).Origin);
    }

    [Fact]
    public void Group_ChangesOwnerTogether()
    {
        (EntityRegistry r, uint truck) = TrafficOfA();
        uint ped = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 2, flags: Snet2SpawnFlags.Seated).NetId;
        uint trailer = Spawn(r, "A", 55, origin: Snet2EntityOrigin.Ambient, request: 3, flags: Snet2SpawnFlags.Trailer).NetId;
        Pose(r, "A", truck, 1, 1, 50, seats: [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = ped }]);
        Pose(r, "A", trailer, 1, 1, 55, link: truck);
        Assert.Equal(truck, See(r, ped).ParentNetId);
        Assert.Equal(truck, See(r, trailer).ParentNetId);
        r.RemovePeer("A", _now);
        Assert.All(new[] { truck, ped, trailer }, id => Assert.Equal(("B", 2u), (See(r, id).Owner, See(r, id).OwnerEpoch)));
    }

    /// <summary>In the sixth game a trailer changed hands 248 times in eight seconds: the game with the truck had removed the trailer.</summary>
    [Fact]
    public void Trailer_StaysWithWhoeverHasIt_WhenTheGameOfItsTruckRemovedIt()
    {
        (EntityRegistry r, uint truck) = TrafficOfA();
        uint trailer = Spawn(r, "A", 55, origin: Snet2EntityOrigin.Ambient, request: 3, flags: Snet2SpawnFlags.Trailer).NetId;
        Pose(r, "A", trailer, 1, 1, 55, link: truck);
        Tick(r);
        Say(r, "B", trailer, Snet2EntityStateKind.Ready);
        Say(r, "A", trailer, Snet2EntityStateKind.Gone);
        EntityView left = See(r, trailer);
        Assert.Equal("B", left.Owner);

        // The copy of B is still hitched to the copy of the truck, and B says so in each pose.
        for (uint i = 1; i <= 5; i++) Pose(r, "B", trailer, left.OwnerEpoch, i, 55, link: truck);
        Assert.Equal(("B", left.OwnerEpoch), (See(r, trailer).Owner, See(r, trailer).OwnerEpoch));
        Assert.Equal("A", See(r, truck).Owner);
    }

    [Fact]
    public void SeatedPed_NamesItsVehicle_WhenItAppearsAndInEveryPose()
    {
        (EntityRegistry r, uint car) = TrafficOfA();
        uint ped = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 2, flags: Snet2SpawnFlags.Seated).NetId;
        Pose(r, "A", car, 1, 1, 50, seats: [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = ped }]);

        EntityOutboundBatch seen = Tick(r);
        byte[] create = seen.Messages.Where(m => m.PlayerId == "B" && m.Tag == (byte)Snet2Tag.EntityCreate).Select(m => m.Payload)
            .Single(b => Snet2EntityCodecs.TryDecodeEntityCreate(b, out Snet2EntityCreate c) && c.NetId == ped);
        Assert.True(Snet2EntityCodecs.TryDecodeEntityCreate(create, out Snet2EntityCreate created));
        Assert.Equal(car, created.LinkedNetId);

        // The owner does not need to say it: the message about the seats may have been lost on its way to B.
        byte[] pose = Pose(r, "A", ped, 1, 1, 50).Messages.Single(m => m.PlayerId == "B").Payload;
        Assert.True(Snet2EntityCodecs.TryDecodeEntitySnapshot(pose, out Snet2EntitySnapshot sent));
        Assert.Equal(car, sent.LinkedNetId);
    }

    [Fact]
    public void BadRelations_AreIgnoredAndThePoseStillCounts()
    {
        (EntityRegistry r, uint car) = TrafficOfA();
        uint ped = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 2, flags: Snet2SpawnFlags.Seated).NetId;
        Snet2SeatOccupant Occupant(int seat, uint net) => new() { Seat = (sbyte)seat, OccupantKind = 1, EntityNetId = net };
        Pose(r, "A", car, 1, 1, 51, seats: [Occupant(0, ped), Occupant(0, ped), Occupant(1, ped), Occupant(2, 999), Occupant(3, car)], link: car);
        EntityView e = See(r, car);
        Assert.Equal(51, e.X);
        Assert.Equal(0u, e.ParentNetId);
        Assert.Equal([(sbyte)0], e.PedSeats.Select(s => s.Seat));

        uint other = Spawn(r, "A", 60, origin: Snet2EntityOrigin.Ambient, request: 3).NetId;
        Pose(r, "A", other, 1, 1, 60, link: car);
        Pose(r, "A", car, 1, 2, 52, link: other); // would make a circle
        Assert.Equal((52.0, 0u), (See(r, car).X, See(r, car).ParentNetId));
        Assert.True(r.Counters.RelationsIgnored >= 5);
    }

    [Fact]
    public void NpcDriver_IsOnlyTakenByWhoeverIsBesideIt()
    {
        (EntityRegistry r, uint car) = TrafficOfA(EntityAuthorityMode.Traffic);
        uint ped = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 2, flags: Snet2SpawnFlags.Seated).NetId;
        Pose(r, "A", car, 1, 1, 50, seats: [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = ped }]);
        uint own = Spawn(r, "B", 20, request: 7).NetId;
        Tick(r, 3000);
        bool Take(double x)
        {
            Place(r, "B", x, seat: 0, veh: own);
            r.HandleClaim("B", new Snet2OwnerClaimReq { NetId = car, RequestId = 1, Reason = Snet2OwnerClaimReason.Impact }, _now);
            return See(r, car).Owner == "B";
        }
        Assert.False(Take(20));
        Assert.True(Take(42));
    }

    [Fact]
    public void NpcDriver_LosesTheSeatToAPlayer()
    {
        (EntityRegistry r, uint car) = TrafficOfA(EntityAuthorityMode.Traffic);
        uint ped = Spawn(r, "A", 50, origin: Snet2EntityOrigin.Ambient, kind: Snet2EntityKind.Ped, request: 2, flags: Snet2SpawnFlags.Seated).NetId;
        Pose(r, "A", car, 1, 1, 50, seats: [new Snet2SeatOccupant { Seat = 0, OccupantKind = 1, EntityNetId = ped }]);
        Place(r, "B", 48, seat: 0, veh: car);
        Assert.Empty(See(r, car).PedSeats);
        Assert.Equal(("B", "B"), (See(r, car).Owner, See(r, car).Players[0]));
        Assert.Equal(0u, See(r, ped).ParentNetId);
        Tick(r, 5500); // on foot it is out of this mode
        Assert.False(r.TryGet(ped, out _));
    }

    // ---- Damage

    [Fact]
    public void Damage_GoesToTheOwnerWithTheRealAttacker()
    {
        (EntityRegistry r, uint net) = CarOfA();
        var hit = new Snet2EntityDamage { NetId = net, Amount = 60_000, Kind = Snet2EntityDamageKind.Engine, WeaponHash = 7, AttackerId = "somebody else" };
        EntityOutboundMessage m = Assert.Single(r.HandleDamage("B", hit, _now).Messages);
        Assert.Equal(("A", true), (m.PlayerId, m.Reliable));
        Assert.True(Snet2EntityCodecs.TryDecodeEntityDamage(m.Payload, out Snet2EntityDamage got));
        Assert.Equal(("B", 500), (got.AttackerId, got.Amount));
        Assert.Equal(1000 - 0, See(r, net).Health); // the owner decides the result, not the request
    }

    [Fact]
    public void Damage_IsRefusedWhenItMakesNoSense()
    {
        (EntityRegistry r, uint net) = CarOfA();
        bool Goes(string from, Snet2EntityDamageKind kind = Snet2EntityDamageKind.Body, ushort amount = 10, uint? target = null) =>
            !r.HandleDamage(from, new Snet2EntityDamage { NetId = target ?? net, Amount = amount, Kind = kind }, _now).IsEmpty;
        Assert.True(Goes("B"));
        Assert.False(Goes("A"));                                 // its own car
        Assert.False(Goes("B", amount: 0));
        Assert.False(Goes("B", Snet2EntityDamageKind.Health));   // a car has no health points of a person
        Assert.False(Goes("B", target: 0xE0009999));
        Assert.False(Goes("nobody"));
        Place(r, "B", 260);
        Assert.False(Goes("B"));
        Place(r, "B", 10);
        r.PvpAllowed = false;
        Assert.False(Goes("B"));                                 // A is inside
        Place(r, "A", 0);
        Assert.True(Goes("B"));
        Assert.True(Goes("B", Snet2EntityDamageKind.Wreck));
        Assert.InRange(Enumerable.Range(0, 200).Count(_ => Goes("B")), 40, 59);  // an explosion is many hits at once, but not without end
    }

    [Fact]
    public async Task ManyThreads_NeverRepeatAnId()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { SpawnsPerSecond = 1000, PlayerVehiclesPerPeer = 1000 });
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
        {
            string id = $"p{i}";
            r.UpdatePeer(new EntityPeerUpdate(id, 0, i, 0, 0, -1, 0, true), _now);
            for (uint n = 1; n <= 40; n++)
            {
                r.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = n, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 1, X = i }, _now);
                r.Tick(_now + n * 300);
            }
        })));
        Assert.Equal(320, r.GetAll().Select(e => e.NetId).Distinct().Count());
    }

    [Theory]
    [InlineData(EntityOrphanMode.Usual, true, true)]           // the traffic of who left goes away, and what a script made waits
    [InlineData(EntityOrphanMode.GoesWithOwner, true, false)]
    [InlineData(EntityOrphanMode.Stays, false, true)]
    public void OrphanMode_SaysWhatHappensWhenItsOwnerLeaves(EntityOrphanMode mode, bool trafficGoes, bool scriptedStays)
    {
        EntityRegistry r = New();
        Place(r, "a", 0);
        Tick(r);
        uint traffic = Spawn(r, "a", 50, origin: Snet2EntityOrigin.Ambient).NetId;
        uint car = r.CreateScripted("shop", Snet2EntityKind.Vehicle, 0x1_2345_6789, 5, 0, 0, 0, 0, _now).NetId;
        Tick(r);
        Say(r, "a", car);
        Tick(r);
        Assert.Equal("a", See(r, car).Owner);
        Assert.True(r.SetOrphanMode(traffic, mode) && r.SetOrphanMode(car, mode));
        Assert.Equal(mode, r.OrphanModeOf(car));
        r.RemovePeer("a", _now);
        Tick(r, 600_000);
        Assert.Equal(!trafficGoes, r.TryGet(traffic, out _));
        Assert.Equal(scriptedStays, r.TryGet(car, out _));
        Assert.False(r.SetOrphanMode(12345, mode));
    }

    [Fact]
    public void ScriptEntities_WaitForAnOwner_AndOnlyTheirResourceEndsThem()
    {
        EntityRegistry r = New(options: new EntityRegistryOptions { ScriptEntities = 3, ScriptEntitiesPerResource = 2 });
        var gone = new List<uint>();
        r.Removed = gone.Add;
        uint Make(string resource, double x = 0, ulong model = 0x1_2345_6789, Snet2EntityKind kind = Snet2EntityKind.Vehicle) => r.CreateScripted(resource, kind, model, x, 0, 0, 1, 0, _now).NetId;

        uint car = Make("shop");
        Assert.Equal(("", Snet2EntityOrigin.Script), (See(r, car).Owner, See(r, car).Origin));
        Tick(r, 600_000);                      // nobody has been near for ten minutes: it is still there
        Assert.Empty(gone);
        Place(r, "a", 10);
        Tick(r);
        Assert.Contains("a", See(r, car).Scope);
        Say(r, "a", car);
        Tick(r);
        Assert.Equal("a", See(r, car).Owner);
        _now += 60_000;
        Pose(r, "a", car, See(r, car).OwnerEpoch, 1, 0);
        Place(r, "a", 5000);
        Tick(r);
        Assert.Equal("", See(r, car).Owner);  // whoever took care of it left, and it stays
        Tick(r, 600_000);
        Assert.Empty(gone);

        // Limits, and places or models that make no sense.
        Assert.Equal(0u, Make("shop", double.NaN));
        Assert.Equal(0u, Make("shop", model: 0x1234));
        uint second = Make("shop");
        Assert.NotEqual(0u, second);
        Assert.Equal(0u, Make("shop"));
        uint other = Make("jobs");
        Assert.NotEqual(0u, other);
        Assert.Equal(0u, Make("more"));

        r.RemoveAllOf("shop");
        Assert.Equal([car, second], gone.Order());
        Assert.Equal(1, r.Count);
        r.SetMode(EntityAuthorityMode.Vehicles);
        Assert.Contains(other, gone);
        Assert.Equal(0u, Make("jobs", kind: Snet2EntityKind.Ped));  // people need the whole registry
        r.SetMode(EntityAuthorityMode.Off);
        Assert.Equal(0u, Make("jobs"));
    }

    /// <summary>A character that goes with a player is moved by the game of that player, if they have it and are near. The rest stays as it was.</summary>
    [Fact]
    public void Company_TakesACharacter_OnlyWhenItIsNear_AndInheritsItFirst()
    {
        EntityRegistry r = New();
        double b = 60;
        uint sequence = 0, ped = r.CreateScripted("shop", Snet2EntityKind.Ped, 0x1_2345_6789, 0, 0, 0, 1, 0, _now).NetId;
        List<Snet2OwnerTransfer> Go(int turns = 6)
        {
            var given = new List<Snet2OwnerTransfer>();
            for (; turns > 0; turns--)
            {
                Place(r, "A", 20);
                Place(r, "B", b);
                Place(r, "C", 15);
                if (See(r, ped).Owner is { Length: > 0 } owner) Pose(r, owner, ped, See(r, ped).OwnerEpoch, ++sequence, 0);
                given.AddRange(Transfers(Tick(r), "B"));
            }
            return given;
        }
        Go(1);
        Say(r, "A", ped);
        Go(1);
        Assert.Equal("A", See(r, ped).Owner);
        Say(r, "C", ped);
        r.SetCompany(ped, "B");
        Go();
        Assert.Equal("A", See(r, ped).Owner);  // B does not have it yet
        b = 200;
        Say(r, "B", ped);
        Go();
        Assert.Equal("A", See(r, ped).Owner);  // and now it is too far away
        b = 60;
        Assert.Equal(Snet2OwnerTransferReason.Script, Assert.Single(Go()).Reason);
        Assert.Equal("B", See(r, ped).Owner);
        r.SetCompany(ped, "A");
        r.RemovePeer("B", _now);
        Assert.Equal("A", See(r, ped).Owner);  // although C is nearer
    }
}
