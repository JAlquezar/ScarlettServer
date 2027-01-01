using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>Who may say each thing of the full synchronization, and who hears it.</summary>
public sealed class LiveHubTests
{
    private readonly EntityRegistry _registry = new();
    private readonly LiveHub _hub;
    private long _now = 100_000;

    public LiveHubTests()
    {
        _registry.SetMode(EntityAuthorityMode.All);
        _registry.AcceptPursuit = true;
        _hub = new LiveHub(_registry);
    }

    private void Enter(string id, double x, int bucket = 0, int wanted = 0, bool listens = true)
    {
        _registry.UpdatePeer(new EntityPeerUpdate(id, bucket, x, 0, 0, -1, 0, Capable: true, IsBot: false, Wanted: wanted), _now);
        _hub.UpdatePeer(id, bucket, x, 0, 0);
        if (listens) _hub.Listen(id);
    }

    private Snet2SpawnPermit Spawn(string id, double x, Snet2EntityKind kind, uint request, Snet2EntityOrigin origin = Snet2EntityOrigin.Player, Snet2SpawnFlags flags = 0)
    {
        EntityOutboundBatch b = _registry.HandleSpawn(id, new Snet2EntitySpawnReq { RequestId = request, Kind = kind, Origin = origin, Flags = (ushort)flags, ModelHash = 0x77, X = x, Health = 200 }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        return permit;
    }

    /// <summary>Something of A that the others have already created.</summary>
    private uint Shared(Snet2EntityKind kind, uint request, params string[] viewers)
    {
        bool ped = kind == Snet2EntityKind.Ped;
        if (ped) Enter("A", 0, wanted: 1);  // the police of a player is accepted without holding the cell
        uint net = Spawn("A", 0, kind, request, ped ? Snet2EntityOrigin.Ambient : Snet2EntityOrigin.Player, ped ? Snet2SpawnFlags.Pursuit : 0).NetId;
        Assert.NotEqual(0u, net);
        _registry.Tick(_now += 500);
        Assert.True(_registry.TryGet(net, out EntityView e));
        foreach (string id in viewers) _registry.HandleState(id, [new Snet2EntityStateItem(net, e.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
        return net;
    }

    private List<string> Say(string from, Snet2Tag tag, byte[] payload)
    {
        EntityOutboundBatch b = _hub.Handle(from, new Snet2Tlv((byte)tag, payload), _now);
        Assert.All(b.Messages, m => Assert.Equal((byte)tag, m.Tag));
        return b.Messages.Select(m => m.PlayerId).Order().ToList();
    }

    private List<string> Act(string from, uint seq, LiveMove move = LiveMove.Normal, double x = 0) => Say(from, Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Seq = seq, Move = move, X = x }));

    [Fact]
    public void TheLogOfTheWorld_HasEachActionOnce()
    {
        var lines = new List<string>();
        _registry.Journal = new EntityJournal(lines.Add, () => 7);
        Enter("somebody-1", 0);
        Enter("B", 10);
        void Jumped(uint seq, byte jumps) => Say("somebody-1", Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Seq = seq, Jumps = jumps }));
        lines.Clear();
        Jumped(1, 1); Jumped(2, 1); Jumped(3, 1);  // repeated in case it is lost
        Jumped(4, 2);
        Assert.Equal(2, lines.Count);
        Assert.Equal("{\"t\":7,\"at\":\"server\",\"tag\":\"act\",\"ev\":\"relayed\",\"who\":\"somebody\",\"move\":0,\"jumps\":2,\"climbs\":0,\"strikes\":0,\"reloads\":0,\"flags\":0,\"x\":0.00,\"y\":0.00,\"z\":0.00,\"to\":1}", lines[1]);
    }

    [Fact]
    public void AnActReachesWhoeverIsNear_WithTheNameOfItsAuthor()
    {
        Enter("A", 0); Enter("B", 20); Enter("Far", 900); Enter("Other", 5, bucket: 3); Enter("Old", 8, listens: false);
        EntityOutboundBatch b = _hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Player = "B", Seq = 1, Jumps = 1 })), _now);
        EntityOutboundMessage m = Assert.Single(b.Messages);
        Assert.True(Snet2LiveWire.TryDecode(m.Payload, out LivePlayerAct act));
        Assert.Equal(("B", "A", (byte)1), (m.PlayerId, act.Player, act.Jumps));
        Assert.Empty(Act("Old", 1));      // it never said that it understands this
    }

    [Fact]
    public void AnActThatIsOldOrFarFromItsPlayerIsRefused()
    {
        Enter("A", 0); Enter("B", 20);
        Assert.Single(Act("A", uint.MaxValue));
        Assert.Empty(Act("A", uint.MaxValue));
        Assert.Single(Act("A", 1));       // the number starts again
        Assert.Empty(Act("A", uint.MaxValue - 3));
        Assert.Empty(Act("A", 2, LiveMove.Climb, x: 100));
        Assert.Single(Act("A", 3, LiveMove.Climb, x: 10));
    }

    [Fact]
    public void NobodyCanFloodTheOthers()
    {
        Enter("A", 0); Enter("B", 20);
        Assert.Equal(40, Enumerable.Range(1, 200).Count(i => Act("A", (uint)i).Count == 1));
        _now += 1000;
        Assert.Single(Act("A", 500));
    }

    [Fact]
    public void OnlyTheOwnerSpeaksForACharacterOrAVehicle()
    {
        Enter("A", 0); Enter("B", 20); Enter("C", 30);
        uint ped = Shared(Snet2EntityKind.Ped, 1, "B"), car = Shared(Snet2EntityKind.Vehicle, 2, "B", "C");
        byte[] npc = Snet2LiveWire.Encode(new LiveNpcAct { NetId = ped, Seq = 1, Flags = LiveNpcFlags.Aiming }), state = Snet2LiveWire.Encode(new LiveVehicleAct { NetId = car, Seq = 1 });
        Assert.Empty(Say("B", Snet2Tag.NpcAct, npc));
        Assert.Empty(Say("B", Snet2Tag.VehicleAct, state));
        Assert.Equal(["B"], Say("A", Snet2Tag.NpcAct, npc));       // C has not created it yet
        Assert.Equal(["B", "C"], Say("A", Snet2Tag.VehicleAct, state));
        Assert.Empty(Say("A", Snet2Tag.VehicleAct, state));        // the same number again
        _hub.Listen("A");
        Assert.Equal(["B", "C"], Say("A", Snet2Tag.VehicleAct, state));  // it came back, and counts from the beginning
        Assert.Empty(Say("A", Snet2Tag.VehicleAct, Snet2LiveWire.Encode(new LiveVehicleAct { NetId = ped, Seq = 9 })));
    }

    [Fact]
    public void WhoeverArrivesLaterIsToldHowEachVehicleIs()
    {
        Enter("A", 0);
        uint car = Shared(Snet2EntityKind.Vehicle, 1);
        Say("A", Snet2Tag.VehicleAct, Snet2LiveWire.Encode(new LiveVehicleAct { NetId = car, Seq = 1, Flags = LiveVehicleFlags.Wreck }));
        Enter("B", 20);
        Assert.True(_hub.Tick(_now += 600).IsEmpty);               // it has no copy yet
        _registry.Tick(_now += 500);
        Assert.True(_registry.TryGet(car, out EntityView e));
        _registry.HandleState("B", [new Snet2EntityStateItem(car, e.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
        EntityOutboundMessage m = Assert.Single(_hub.Tick(_now += 600).Messages);
        Assert.True(Snet2LiveWire.TryDecode(m.Payload, out LiveVehicleAct told));
        Assert.Equal(("B", LiveVehicleFlags.Wreck), (m.PlayerId, told.Flags));
        Assert.True(_hub.Tick(_now += 600).IsEmpty);               // once
        _registry.SetMode(EntityAuthorityMode.Off);                // nothing is registered any more
        _hub.Tick(_now += 600);
        Assert.Equal("vehicles=1/0", _hub.Format().Split(' ')[4]);            // and it is forgotten with the vehicle
    }

    private static byte[] Bent(int points)
    {
        byte[] b = new byte[6 + points * 6 + (points > 0 ? 2 : 0)];
        (b[0], b[1], b[2]) = ((byte)points, (byte)(points >> 8), (byte)(points > 0 ? 1 : 0));
        return b;
    }

    /// <summary>Sends the whole shape and gives who heard all of it.</summary>
    private List<string> Dent(string from, uint net, uint version, byte[] shape)
    {
        List<string> heard = [];
        foreach (LiveVehicleShape piece in LiveShape.Split(net, version, shape)) heard.AddRange(Say(from, Snet2Tag.VehicleShape, Snet2LiveWire.Encode(piece)));
        return heard;
    }

    [Fact]
    public void TheDentsOfAVehicleComeFromItsOwner_WholeAndForLateArrivalsToo()
    {
        Enter("A", 0); Enter("B", 20);
        uint car = Shared(Snet2EntityKind.Vehicle, 1, "B");
        Assert.Empty(Dent("B", car, 1, Bent(3)));
        LiveVehicleShape[] pieces = LiveShape.Split(car, 1, Bent(200)).ToArray();
        Assert.Equal(2, pieces.Length);
        Assert.Empty(Say("A", Snet2Tag.VehicleShape, Snet2LiveWire.Encode(pieces[1])));    // half of a car is no car
        Assert.Equal(["B", "B"], Say("A", Snet2Tag.VehicleShape, Snet2LiveWire.Encode(pieces[0])));
        Assert.Empty(Dent("A", car, 1, Bent(3)));                    // the same number again
        Assert.Empty(Dent("A", car, 2, [9, 0, 1, 0, 0, 0, 1]));      // it is not a shape
        Assert.Equal(["B"], Dent("A", car, 3, Bent(0)));             // repaired

        Enter("C", 30);
        _registry.Tick(_now += 500);
        Assert.True(_registry.TryGet(car, out EntityView e));
        Assert.DoesNotContain(_hub.Tick(_now += 600).Messages, m => m.Tag == (byte)Snet2Tag.VehicleShape);
        _registry.HandleState("C", [new Snet2EntityStateItem(car, e.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
        EntityOutboundMessage told = Assert.Single(_hub.Tick(_now += 600).Messages);
        Assert.Equal(("C", (byte)Snet2Tag.VehicleShape, true), (told.PlayerId, told.Tag, told.Reliable));
        Assert.True(_hub.Tick(_now += 600).IsEmpty);
        Assert.Contains("shapes=2/1", _hub.Format());
        _registry.SetMode(EntityAuthorityMode.Off);
        _hub.Tick(_now += 600);
        Assert.Contains("shapes=2/0", _hub.Format());
    }

    [Fact]
    public void AnObjectHasOneHandAtATime_AndStaysWhereItWasLeft()
    {
        Enter("A", 0); Enter("B", 10);
        List<string> Push(string from, uint seq, double x, bool rest = false) =>
            Say(from, Snet2Tag.ObjectMove, Snet2LiveWire.Encode(new LiveObjectMove { Seq = seq, Rest = rest, Model = 0x99, HomeX = 5, X = x }));
        Assert.Equal(["B"], Push("A", 1, 5.2));
        Assert.Empty(Push("A", 1, 5.3));
        Assert.Empty(Push("B", 1, 5.1));                             // A is moving it
        Assert.Equal(["B"], Push("A", 2, 6, rest: true));
        Assert.Equal(["A"], Push("B", 2, 6.4));                      // now it is the turn of B
        Assert.Empty(Push("A", 3, 200));                             // nobody pushes that far
        Enter("C", 30);
        Assert.True(_hub.Tick(_now += 500).IsEmpty);                 // it is still moving
        var late = _hub.Tick(_now += 600).Messages.Select(m => { Assert.True(Snet2LiveWire.TryDecode(m.Payload, out LiveObjectMove o)); return (m.PlayerId, o.X, o.Rest); }).Order().ToList();
        Assert.Equal([("A", 6.4, true), ("C", 6.4, true)], late);    // the last message of B never arrived
        Assert.True(_hub.Tick(_now += 600).IsEmpty);
    }

    [Fact]
    public void WhoeverCountsAgainFromTheBeginning_CanStillPushWhatItPushedBefore()
    {
        Enter("A", 0); Enter("B", 10);
        List<string> Push(uint seq, double x, double homeZ = 0) =>
            Say("A", Snet2Tag.ObjectMove, Snet2LiveWire.Encode(new LiveObjectMove { Seq = seq, Rest = true, Model = 0x99, HomeX = 5, HomeZ = homeZ, X = x, Z = homeZ }));
        Assert.Equal(["B"], Push(500_000, 6));
        Assert.Empty(Push(9, 7));
        _hub.Listen("A");                                            // its computer was started again
        Assert.Equal(["B"], Push(9, 7));
        Assert.Equal(["B"], Push(10, 5, homeZ: 0.5));                // the box on top of it is another one
        Assert.Contains("moved=3/2", _hub.Format());
    }

    [Fact]
    public void OnlyAVehicleThatIsNearCanCarryAPlayer()
    {
        Enter("A", 0); Enter("B", 20);
        uint car = Shared(Snet2EntityKind.Vehicle, 1, "B");
        uint Ride(string from, uint seq, uint on)
        {
            EntityOutboundBatch b = _hub.Handle(from, new Snet2Tlv((byte)Snet2Tag.PlayerAct, Snet2LiveWire.Encode(new LivePlayerAct { Seq = seq, Ride = on, RideZ = 1 })), _now);
            Assert.True(Snet2LiveWire.TryDecode(Assert.Single(b.Messages).Payload, out LivePlayerAct act));
            return act.Ride;
        }
        Assert.Equal(car, Ride("A", 1, car));
        Assert.Equal(0u, Ride("A", 2, 0xE0009999));
        Enter("A", 300);
        Assert.Equal(0u, Ride("A", 3, car));
    }

    [Fact]
    public void WhoeverIsAboutToHitACarTakesIt_ButOnlyFromTheWheel()
    {
        Enter("A", 0); Enter("B", 20);
        uint car = Shared(Snet2EntityKind.Vehicle, 1, "B");
        _now += 3000;
        bool Take(string id) { _registry.HandleClaim(id, new Snet2OwnerClaimReq { NetId = car, RequestId = 1, Reason = Snet2OwnerClaimReason.Impact }, _now); _registry.TryGet(car, out EntityView e); return e.Owner == id; }
        Assert.False(Take("B"));                                     // on foot
        uint own = Spawn("B", 20, Snet2EntityKind.Vehicle, 5).NetId;
        _registry.UpdatePeer(new EntityPeerUpdate("B", 0, 20, 0, 0, 0, own, Capable: true, IsBot: false, Wanted: 0), _now);
        Assert.True(Take("B"));
        Assert.False(Take("A"));
    }

    [Fact]
    public void ThePartsAreSwitchedByName()
    {
        Assert.Equal(LiveParts.Dents | LiveParts.Rooms, FullSyncParts.Off("rooms, Dents,nothing"));
        Assert.Equal("dents,rooms", FullSyncParts.With("rooms", "dents", on: false));
        Assert.Equal("rooms", FullSyncParts.With("dents,rooms", "DENTS", on: true));
        Assert.Equal(LiveParts.None, FullSyncParts.Off(null));
        Assert.Equal(34, FullSyncParts.Names.Count);
        Assert.Equal(LiveParts.Posture, FullSyncParts.Off("posture"));
        Assert.Equal(LiveParts.People | LiveParts.Dents, FullSyncParts.Off("people,dents"));
        Assert.Equal(8589934592UL, (ulong)FullSyncParts.Off("crashcam"));  // kPartCrashcam of LiveWire.h
    }

    [Fact]
    public void TheCharactersOfOneGameHurtAnotherPlayer_WithinReason()
    {
        Enter("A", 0); Enter("B", 20); Enter("C", 900);
        uint ped = Shared(Snet2EntityKind.Ped, 1, "B");
        List<string> Hit(string from, string victim, ushort amount) => Say(from, Snet2Tag.NpcHit, Snet2LiveWire.Encode(new LiveNpcHit(ped, victim, 50, amount)));
        Assert.Equal(["B"], Hit("A", "B", 25));
        Assert.Empty(Hit("B", "A", 25));                            // it is not the character of B
        Assert.Empty(Hit("A", "A", 25));
        Assert.Empty(Hit("A", "C", 25));                            // too far from the character
        Assert.Empty(Hit("A", "nobody", 25));
        _now += 1000;
        EntityOutboundBatch big = _hub.Handle("A", new Snet2Tlv((byte)Snet2Tag.NpcHit, Snet2LiveWire.Encode(new LiveNpcHit(ped, "B", 50, 5000))), _now);
        Assert.True(Snet2LiveWire.TryDecode(Assert.Single(big.Messages).Payload, out LiveNpcHit hit));
        Assert.Equal(80, hit.Amount);
        Assert.Equal(["B"], Hit("A", "B", 80));
        Assert.Empty(Hit("A", "B", 1));                             // all of them together have a limit too
    }

    [Fact]
    public void AnExplosionThatTwoPlayersSeeIsToldOnce()
    {
        Enter("A", 0); Enter("B", 20); Enter("C", 30);
        List<string> Blast(string from, double x, uint type = 5) => Say(from, Snet2Tag.WorldEvent, Snet2LiveWire.Encode(new LiveWorldEvent { Id = 1, Kind = LiveEventKind.Blast, What = type, X = x }));
        Assert.Equal(["B", "C"], Blast("A", 10));
        Assert.Empty(Blast("B", 11));
        Assert.Equal(["A", "C"], Blast("B", 18));                   // another place
        Assert.Equal(["B", "C"], Blast("A", 10));                   // its author may cause two
        _now += 2000;
        Assert.Equal(["A", "C"], Blast("B", 11));
        Assert.Empty(Blast("A", 3000));                             // it cannot happen that far away
    }

    [Fact]
    public void ABrokenObjectIsRememberedForWhoeverComes()
    {
        Enter("A", 0); Enter("B", 20);
        byte[] post = Snet2LiveWire.Encode(new LiveWorldEvent { Id = 1, Kind = LiveEventKind.ObjectBroken, Model = 0x99, X = 5 });
        Assert.Equal(["B"], Say("A", Snet2Tag.WorldEvent, post));
        Assert.Empty(Say("B", Snet2Tag.WorldEvent, post));          // the same one
        Enter("C", 30);
        Assert.Equal("C", Assert.Single(_hub.Tick(_now += 600).Messages).PlayerId);
        Assert.True(_hub.Tick(_now += 600).IsEmpty);
        Enter("B", 600, listens: false);                            // far away the game puts it back
        _hub.Tick(_now += 600);
        Enter("B", 20, listens: false);
        Assert.Equal("B", Assert.Single(_hub.Tick(_now += 600).Messages).PlayerId);
        Assert.True(_hub.Tick(_now += 700_000).IsEmpty);
        Assert.Contains("broken=0", _hub.Format());
    }

    [Fact]
    public void ThePoliceOfAWantedPlayerIsAcceptedEverywhere()
    {
        Enter("Host", 0);
        _registry.Tick(_now += 3000);
        Enter("A", 20);
        _registry.Tick(_now += 500);
        Snet2SpawnPermitResult Cop(uint request, Snet2SpawnFlags flags, double x = 30) => Spawn("A", x, Snet2EntityKind.Ped, request, Snet2EntityOrigin.Ambient, flags).Result;
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Cop(1, 0));                       // the cell belongs to Host
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Cop(2, Snet2SpawnFlags.Pursuit)); // nobody is after A
        Enter("A", 20, wanted: 2);
        Assert.Equal(Snet2SpawnPermitResult.Granted, Cop(3, Snet2SpawnFlags.Pursuit));
        Assert.Equal(Snet2SpawnPermitResult.Granted, Cop(4, Snet2SpawnFlags.Pursuit | Snet2SpawnFlags.Seated));
        Assert.NotEqual(Snet2SpawnPermitResult.Granted, Cop(5, Snet2SpawnFlags.Pursuit, x: 900));
        _now += 2000;
        var more = Enumerable.Range(10, 60).Select(i => { _now += 200; return Cop((uint)i, Snet2SpawnFlags.Pursuit); }).ToList();
        Assert.Contains(Snet2SpawnPermitResult.Quota, more);
        Assert.InRange(more.Count(r => r == Snet2SpawnPermitResult.Granted), 1, 18);
        _registry.AcceptPursuit = false;
        Assert.Equal(Snet2SpawnPermitResult.NotSpawner, Cop(99, Snet2SpawnFlags.Pursuit));
    }
}
