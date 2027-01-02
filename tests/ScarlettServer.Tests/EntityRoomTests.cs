using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

/// <summary>What fits in the game of each player. A game refuses the car 101 of those that it did not make by itself.</summary>
public sealed class EntityRoomTests
{
    private const int Fits = 76;
    private long _now = 100_000;
    private uint _request;

    private static EntityRegistry New(int limit = 110)
    {
        var r = new EntityRegistry(new EntityRegistryOptions { SpawnsPerSecond = 100_000, StatesPerSecond = 100_000, AmbientVehiclesPerCell = 200 });
        r.SetMode(EntityAuthorityMode.All);
        r.SetTrafficLimit(limit);
        return r;
    }

    private void Place(EntityRegistry r, string id, double x, double y = 80) => r.UpdatePeer(new EntityPeerUpdate(id, 0, x, y, 0, -1, 0, true), _now);

    private uint Car(EntityRegistry r, string id, double x, double y = 80, Snet2EntityOrigin origin = Snet2EntityOrigin.Ambient)
    {
        EntityOutboundBatch b = r.HandleSpawn(id, new Snet2EntitySpawnReq
        {
            RequestId = ++_request, Kind = Snet2EntityKind.Vehicle, Origin = origin, ModelHash = 0x77, X = x, Y = y, Health = 1000,
        }, _now);
        Assert.True(Snet2EntityCodecs.TryDecodeSpawnPermit(b.Messages.Single(m => m.Tag == (byte)Snet2Tag.SpawnPermit).Payload, out Snet2SpawnPermit permit));
        return permit.NetId;
    }

    /// <summary>Time goes by, and each game makes what it is told and says where its own cars are.</summary>
    private void Run(EntityRegistry r, int ms = 1000)
    {
        for (int i = 0; i < ms / 250; i++)
        {
            _now += 250;
            foreach (EntityView e in r.GetAll().Where(e => e.Owner.Length > 0))
                r.HandleSnapshot(e.Owner, new Snet2EntitySnapshot { NetId = e.NetId, OwnerEpoch = e.OwnerEpoch, Sequence = e.Sequence + 1, X = e.X, Y = e.Y, Health = 1000 }, _now);
            EntityOutboundBatch b = r.Tick(_now);
            foreach (EntityOutboundMessage m in b.Messages.Where(m => m.Tag == (byte)Snet2Tag.EntityCreate))
            {
                Assert.True(Snet2EntityCodecs.TryDecodeEntityCreate(m.Payload, out Snet2EntityCreate c));
                r.HandleState(m.PlayerId, [new Snet2EntityStateItem(c.NetId, c.OwnerEpoch, Snet2EntityStateKind.Ready)], _now);
            }
        }
    }

    private static List<EntityView> SeenBy(EntityRegistry r, string id) => [.. r.GetAll().Where(e => e.Kind == Snet2EntityKind.Vehicle && e.Scope.Contains(id))];

    [Fact]
    public void WhoeverMakesTheStreet_MakesNoMoreThanTheOtherGameCanShow()
    {
        // The night of the first of January: one had 111 cars, 82 fitted in the other game, and those that were left out were
        // not the far ones. Of 190 that appeared closer than 80 metres, 167 had been waiting, 12 seconds each.
        EntityRegistry r = New();
        Place(r, "a", 80);
        Run(r);
        Place(r, "b", 90);
        Run(r);
        for (int i = 0; i < 110; i++) Car(r, "a", 20 + i, 60 + i % 5 * 10);
        Run(r, 4000);
        Assert.Equal(Fits, SeenBy(r, "a").Count);
        Assert.Equal(SeenBy(r, "a").Select(e => e.NetId), SeenBy(r, "b").Select(e => e.NetId));
    }

    [Fact]
    public void ACarThatComesNear_GetsThePlaceOfOneThatIsFar_InTheGameThatIsFull()
    {
        EntityRegistry r = New();
        Place(r, "a", 80);
        Run(r);
        Place(r, "b", 90);
        Run(r);
        for (int i = 0; i < Fits; i++) Assert.NotEqual(0u, Car(r, "a", i < 70 ? 40 + i : 150 + i * 2));
        Run(r, 3000);
        Assert.Equal(0u, Car(r, "a", 285));  // almost as far as those
        uint near = Car(r, "a", 100);
        Assert.NotEqual(0u, near);
        Run(r);
        Assert.Contains(near, SeenBy(r, "b").Select(e => e.NetId));
        Assert.Equal(Fits, SeenBy(r, "b").Count);
    }

    [Fact]
    public void WhatIsOutOfTheSightOfTheOther_TakesNoneOfTheirPlaces()
    {
        EntityRegistry r = New();
        Place(r, "a", 80);
        Run(r);
        Place(r, "b", 470);
        Run(r);
        for (int i = 0; i < 100; i++) Assert.NotEqual(0u, Car(r, "a", 20 + i % 100));
        Run(r);
        Assert.Empty(SeenBy(r, "b"));
    }

    [Fact]
    public void WhoeverMakesTheStreet_SeesEverythingThatTheOthersMake()
    {
        // The same night: with 110 of their own there was only place for 16 of the other, although their game had 80 free.
        EntityRegistry r = New();
        Place(r, "b", 400);
        Run(r);
        Place(r, "a", 80);
        Run(r);
        for (int i = 0; i < 100; i++) Assert.NotEqual(0u, Car(r, "a", i % 2 == 0 ? 2 + i : -2 - i));
        uint[] theirs = [.. Enumerable.Range(0, 50).Select(i => Car(r, "b", 170 + i))];
        Assert.DoesNotContain(0u, theirs);
        Run(r, 3000);
        Assert.Subset(SeenBy(r, "a").Select(e => e.NetId).ToHashSet(), theirs.ToHashSet());
    }

    [Fact]
    public void WhatTheGameRemoves_ComesBackSoonAsACopyOfTheOther()
    {
        EntityRegistry r = New();
        Place(r, "a", 80);
        Run(r);
        Place(r, "b", 90);
        Run(r);
        uint[] cars = [.. Enumerable.Range(0, 70).Select(i => Car(r, "a", 40 + i))];
        Run(r, 3000);
        // One after another, as it was: 251 in 23 minutes.
        foreach (uint id in cars.Take(60))
        {
            r.HandleState("a", [new Snet2EntityStateItem(id, 1, Snet2EntityStateKind.Gone)], _now);
            Assert.True(r.TryGet(id, out EntityView e));
            Assert.Equal("b", e.Owner);
            Run(r, 250);
        }
        Run(r, 2000);
        Assert.Equal(70, SeenBy(r, "a").Count);
        Assert.Equal(70, SeenBy(r, "b").Count);
    }

    [Fact]
    public void CarsOfPlayersAndResources_AlsoTakePlaces()
    {
        EntityRegistry r = New();
        Place(r, "a", 80);
        Run(r);
        Place(r, "b", 90);
        Run(r);
        for (int i = 0; i < 4; i++) Assert.NotEqual(0u, Car(r, "a", 82 + i, 80, Snet2EntityOrigin.Player));
        Run(r);
        for (int i = 0; i < 110; i++) Car(r, "a", 20 + i);
        Run(r, 4000);
        Assert.Equal(Fits, SeenBy(r, "b").Count);
    }
}
