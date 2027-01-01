using System.IO;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>Holding the key beside the car of another player: who gets the wheel, when not, and what the one who drove is told.</summary>
public sealed class CarTheftTests
{
    private const uint Car = EntityRegistry.FirstNetId;
    private long _now = 100_000;
    private readonly EntityRegistry _r = new();

    public CarTheftTests()
    {
        _r.SetMode(EntityAuthorityMode.All);
        At("A", 0);
        At("B", 3);
        At("C", 6);
        _r.HandleSpawn("A", new Snet2EntitySpawnReq { RequestId = 1, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = 0x77, Health = 1000 }, _now);
        At("A", 0, 0);
        _now += 500;
        _r.Tick(_now);
        foreach (string id in new[] { "B", "C" }) _r.HandleState(id, [new Snet2EntityStateItem(Car, 1, Snet2EntityStateKind.Ready)], _now);
        _now += 5000;
        foreach ((string id, double x, int seat) in new[] { ("A", 0.0, 0), ("B", 3.0, -1), ("C", 6.0, -1) }) At(id, x, seat);
    }

    private EntityOutboundBatch At(string id, double x, int seat = -1) => _r.UpdatePeer(new EntityPeerUpdate(id, 0, x, 0, 0, seat, seat >= 0 ? Car : 0, true), _now);

    private EntityOutboundBatch Steal(string id) => _r.HandleClaim(id, new Snet2OwnerClaimReq { NetId = Car, RequestId = 1, Reason = Snet2OwnerClaimReason.Steal }, _now);

    private EntityView See() { Assert.True(_r.TryGet(Car, out EntityView e)); return e; }

    private static Snet2OwnerTransfer? Told(EntityOutboundBatch b, string to) => b.Messages.Where(m => m.PlayerId == to && m.Tag == (byte)Snet2Tag.OwnerTransfer)
        .Select(m => { Assert.True(Snet2EntityCodecs.TryDecodeOwnerTransfer(m.Payload, out Snet2OwnerTransfer t)); return t; }).LastOrDefault();

    private void Refused(string id)
    {
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(Steal(id), id)?.Reason);
        Assert.Equal("A", See().Players[0]);
        _now += 1500;
    }

    [Fact]
    public void TheWheelChangesHands_AndTheDriverIsNotSentToAnotherSeat()
    {
        EntityOutboundBatch b = Steal("B");
        Assert.All(new[] { "A", "B", "C" }, id => Assert.Equal((Snet2OwnerTransferReason.Stolen, "B"), (Told(b, id)!.Reason, Told(b, id)!.OwnerPeerId)));
        Assert.Empty(See().Players);
        // A is getting out and still says that it drives. Nobody tells it to change seats, and it does not get the wheel back.
        for (int i = 0; i < 30; i++) { _now += 100; Assert.Null(Told(At("A", 0, 0), "A")); }
        Assert.Equal("B", See().Owner);
        At("B", 1, 0);
        Assert.Equal("B", See().Players[0]);
        _now += 1500;
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(At("A", 0, 0), "A")!.Reason); // it should be out by now
        At("A", 2);
        Assert.Equal("B", See().Players[0]);
    }

    [Fact]
    public void WhileTheThiefGetsIn_NobodyElseTakesTheWheel_AndLaterAnybodyCan()
    {
        Steal("B");
        At("A", 2);
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(At("C", 1, 0), "C")!.Reason);
        Assert.Empty(See().Players);
        _now += 8000;
        At("C", 1, 0);
        Assert.Equal(("C", "C"), (See().Players[0], See().Owner));
    }

    [Fact]
    public void WhileTheThiefGetsIn_TheCarIsNotGivenToWhoeverAsks()
    {
        Steal("B");
        At("A", 2);
        _now += 2500;
        foreach (Snet2OwnerClaimReason why in new[] { Snet2OwnerClaimReason.DriverSeat, Snet2OwnerClaimReason.Interaction })
        {
            EntityOutboundBatch b = _r.HandleClaim("C", new Snet2OwnerClaimReq { NetId = Car, RequestId = 2, Reason = why }, _now);
            Assert.Equal((Snet2OwnerTransferReason.Denied, "B"), (Told(b, "C")!.Reason, See().Owner));
            _now += 1100;
        }
    }

    [Fact]
    public void AThiefWhoLeavesTheServer_DoesNotKeepTheWheel()
    {
        Steal("B");
        At("A", 2);
        _r.RemovePeer("B", _now);
        At("C", 1, 0);
        Assert.Equal(("C", "C"), (See().Players[0], See().Owner));
    }

    [Fact]
    public void ItCanBeTakenBack_ButNotAtOnce()
    {
        Steal("B");
        At("A", 2);
        At("B", 0, 0);
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(Steal("A"), "A")!.Reason);
        _now += 8000;
        At("B", 0, 0);
        Assert.Equal(Snet2OwnerTransferReason.Stolen, Told(Steal("A"), "B")!.Reason);
        Assert.Equal("A", See().Owner);
    }

    [Fact]
    public void NotFromFar_NorAtSpeed_NorFromInside_NorWithoutPvp_NorWhenItIsOff()
    {
        At("B", 12);
        Refused("B");
        At("B", 3);
        _r.HandleSnapshot("A", new Snet2EntitySnapshot { NetId = Car, OwnerEpoch = 1, Sequence = 1, VelX = 12, Health = 1000 }, _now);
        Refused("B");
        _r.HandleSnapshot("A", new Snet2EntitySnapshot { NetId = Car, OwnerEpoch = 1, Sequence = 2, Health = 1000 }, _now);
        At("B", 0, 1);
        Refused("B");
        At("B", 3);
        _r.MayHurt = (_, _) => false;
        Refused("B");
        _r.MayHurt = null;
        _r.PvpAllowed = false;
        Refused("B");
        _r.PvpAllowed = true;
        _r.AllowCarTheft = false;
        Refused("B");
        _r.AllowCarTheft = true;
        Assert.Equal(Snet2OwnerTransferReason.Stolen, Told(Steal("B"), "B")!.Reason);
    }

    [Fact]
    public void ThereIsNobodyToPullOut()
    {
        At("A", 2);
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(Steal("B"), "B")!.Reason);
    }

    /// <summary>In the fifth game the network of a player went down at the wheel, and for 25 seconds nobody else could drive that car.</summary>
    [Fact]
    public void WhoeverWentSilentAtTheWheel_LosesItWhenAnotherOneSitsDown()
    {
        _now += 3000;
        At("B", 1, 0);
        Assert.Equal("A", See().Players[0]);
        _now += 2500;
        At("B", 1, 0);
        Assert.Equal(("B", "B"), (See().Players[0], See().Owner));
        Assert.Equal(Snet2OwnerTransferReason.Denied, Told(At("A", 0, 0), "A")!.Reason); // back, but too late
    }

    [Fact]
    public async Task Command_TurnsItOff_WithPlayersInside()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "all");
        string path = Path.Combine(Path.GetTempPath(), $"ss-carsteal-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Assert.True(srv.Config.CarTheft && srv.Relay.Entities.AllowCarTheft);
            Assert.True(Run("/carsteal off"));
            Assert.False(srv.Relay.Entities.AllowCarTheft);
            Assert.False(ServerConfigStore.Load(path).CarTheft);
            Assert.True(Run("/carsteal on"));
            Assert.True(srv.Relay.Entities.AllowCarTheft);
        }
        finally { File.Delete(path); }
    }
}
