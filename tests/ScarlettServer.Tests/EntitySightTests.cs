using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What a script changes of who sees what.</summary>
public sealed class EntitySightTests
{
    private long _now = 100_000;
    private readonly EntityRegistry _r = new(null);
    private readonly uint _car;

    public EntitySightTests()
    {
        _r.SetMode(EntityAuthorityMode.All);
        Place("near", 0);
        Place("far", 700);
        _car = _r.CreateScripted("shop", Snet2EntityKind.Vehicle, 0x1_2345_6789, 0, 0, 0, 0, 0, _now).NetId;
        Tick();
    }

    private void Place(string id, double x, int bucket = 0) => _r.UpdatePeer(new EntityPeerUpdate(id, bucket, x, 0, 0, -1, 0, true), _now);
    private EntityOutboundBatch Tick() { _now += 500; return _r.Tick(_now); }
    private string Who() { Assert.True(_r.TryGet(_car, out EntityView e)); return string.Join(',', e.Scope.Order()); }

    [Fact]
    public void Distances_OfTheEntityAndOfThePlayer()
    {
        Assert.Equal("near", Who());
        _r.SetEntitySight(_car, 800);
        Tick();
        Assert.Equal("far,near", Who());
        _r.SetEntitySight(_car, 0);
        Tick();
        Assert.Equal("near", Who());
        _r.SetPlayerSight("far", 710);
        Tick();
        Assert.Equal("far,near", Who());
        Place("far", 755);  // there is some room to leave, or it would come and go at the edge
        Tick();
        Assert.Equal("far,near", Who());
        Place("far", 765);
        Tick();
        Assert.Equal("near", Who());
        _r.SetPlayerSight("far", 1000);
        _r.SetEntitySight(_car, 50);  // the one of the entity wins
        Tick();
        Assert.Equal("near", Who());
    }

    [Fact]
    public void AnotherInstance_TakesItAwayFromWhoStays()
    {
        Assert.True(_r.SetBucket(_car, 4));
        EntityOutboundBatch b = Tick();
        Assert.Contains(b.Messages, m => m.PlayerId == "near" && m.Tag == (byte)Snet2Tag.EntityDespawn);
        Assert.Equal("", Who());
        Place("near", 0, bucket: 4);
        Tick();
        Assert.Equal("near", Who());
        Assert.False(_r.SetBucket(999_999, 1));
    }

    [Fact]
    public void Watching_ShowsWhatIsAroundTheOther_WhileTheyShareTheInstance()
    {
        _r.Watch("far", "near");
        Tick();
        Assert.Equal("far,near", Who());
        Place("near", 0, bucket: 2);
        Tick();
        Assert.Equal("", Who());
        Place("near", 0);
        Tick();
        Assert.Equal("far,near", Who());
        _r.Watch("far", null);
        Tick();
        Assert.Equal("near", Who());
        _r.Watch("far", "nobody");
        Tick();
        Assert.Equal("near", Who());
    }

    [Fact]
    public void Movements_OfWhoIsNearTheWatchedOne_ComeAtTheirRate()
    {
        var pacer = new DeliveryPacer(null, () => _now);
        uint sequence = 0;
        int Got(int turns)
        {
            int got = 0;
            for (int i = 0; i < turns; i++)
            {
                _now += 33;
                pacer.BeginTurn();
                sequence++;
                pacer.OfferMovement("me", 0, 5000, 0, 0, sequence, [1]);
                pacer.OfferMovement("star", 0, 0, 0, 0, sequence, [2]);
                pacer.OfferMovement("friend", 0, 3, 0, 0, sequence, [3]);
                got += pacer.TakeTurn("me", 0, 350).Count(t => t.Payload[0] == 3);
            }
            return got;
        }
        int before = Got(60);
        pacer.Watch("me", "star");
        int during = Got(60);
        pacer.Watch("me", null);
        Got(5);
        int after = Got(60);
        Assert.True(before <= 3 && after <= 3, $"{before} and {after}");
        Assert.True(during > 40, $"{during}");
    }
}
