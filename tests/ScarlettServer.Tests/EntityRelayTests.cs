using System.IO;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The registry inside the real server: HTTP join, encrypted UDP and console.</summary>
public sealed class EntityRelayTests
{
    private static bool IsRegistryTag(Snet2Tlv t) => t.Tag is >= (byte)Snet2Tag.EntitySpawnReq and <= (byte)Snet2Tag.EntityDamage;

    private static string Drive(string id, double x, int seat, uint net, int health = 200) =>
        FormattableString.Invariant($"SYNC:{id}|{x}|0|0|0|0x1|0|n|0|0|0|0|0|1|0|0|0|{seat}|0x{net:x8}|0x0|{health}");

    /// <summary>Feeds the inbox of a real client to the shared client logic and sends what it answers.</summary>
    private sealed class Driver(string id, Snet2UdpClient link)
    {
        public EntityClient Entities { get; } = new(id) { CreateDelayMs = 30 };
        public List<Snet2Tlv> Seen { get; } = [];

        public async Task Pump(Func<bool> until, int timeoutMs = 5000)
        {
            for (long end = Environment.TickCount64 + timeoutMs; !until();)
            {
                Assert.True(Environment.TickCount64 < end, $"{id}: condition not met in time");
                while (link.Inbox.TryRead(out Snet2Tlv tlv))
                {
                    Seen.Add(tlv);
                    Entities.OnMessage(tlv, Environment.TickCount64);
                }
                await link.SendAsync(Entities.Step(Environment.TickCount64));
                await Task.Delay(15);
            }
        }

        public async Task PumpFor(int ms)
        {
            long end = Environment.TickCount64 + ms;
            await Pump(() => Environment.TickCount64 >= end, ms + 5000);
        }
    }

    [Fact]
    public async Task Off_NoClientReceivesAnythingNew()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "off");
        var a = new Driver("a", await srv.EnterAsync("a", "A"));
        var b = new Driver("b", await srv.EnterAsync("b", "B", 5));
        a.Entities.RequestSpawn(1, 0, 0, 0, 0);
        a.Entities.Claim(EntityRegistry.FirstNetId, Snet2OwnerClaimReason.DriverSeat);
        a.Entities.SendDamage(EntityRegistry.FirstNetId, Snet2EntityDamageKind.Body, 10);
        await Task.WhenAll(a.PumpFor(1500), b.PumpFor(1500));
        Assert.NotEmpty(b.Seen);
        Assert.DoesNotContain(a.Seen.Concat(b.Seen), IsRegistryTag);
        Assert.Equal(0, srv.Relay.Entities.Count);
    }

    [Fact]
    public async Task Console_TurnsItOnAndOff_WithPlayersInside()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "off");
        string path = Path.Combine(Path.GetTempPath(), $"ss-ent-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        try
        {
            Snet2UdpClient linkA = await srv.EnterAsync("a", "A"), linkB = await srv.EnterAsync("b", "B", 5);
            var a = new Driver("a", linkA);
            var b = new Driver("b", linkB);
            Assert.True(Run("/entities vehicles"));
            await Task.WhenAll(a.Pump(() => a.Entities.Mode == EntityAuthorityMode.Vehicles), b.Pump(() => b.Entities.Mode == EntityAuthorityMode.Vehicles));
            Assert.Equal("vehicles", ServerConfigStore.Load(path).EntityAuthority);

            a.Entities.RequestSpawn(0xABCDEF0123456789, 1, 0, 0, 0);
            await a.Pump(() => a.Entities.Copies.Count == 1);
            uint car = a.Entities.Copies.Keys.Single();
            await linkA.SendTextAsync(Drive("a", 1, 0, car));
            await b.Pump(() => b.Entities.Copies.TryGetValue(car, out EntityClient.Copy? c) && c.Ready);
            Assert.Equal(0xABCDEF0123456789, b.Entities.Copies[car].ModelHash);
            a.Entities.SetPose(car, 9, 0, 0, 0, 5, 0);
            await Task.WhenAll(a.PumpFor(600), b.Pump(() => Math.Abs(b.Entities.Copies[car].X - 9) < 0.01));

            // A leaves: B, who has the car, keeps it.
            srv.Relay.DisconnectPlayer("a", "test");
            await b.Pump(() => b.Entities.Owns(car));

            Assert.True(Run("/entities off"));
            await b.Pump(() => b.Entities.Mode == EntityAuthorityMode.Off);
            Assert.Empty(b.Entities.Copies);
            Assert.Equal("off", ServerConfigStore.Load(path).EntityAuthority);
            b.Seen.Clear();
            await b.PumpFor(800);
            Assert.DoesNotContain(b.Seen, IsRegistryTag);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task LiveMenus_ChangeFromTheConsole_AndReachThePlayersInside()
    {
        await using var srv = new UdpTestServer(c => c.LiveMenus = false);
        string path = Path.Combine(Path.GetTempPath(), $"ss-menus-{Guid.NewGuid():N}.json");
        try
        {
            Assert.DoesNotContain("liveMenus", srv.Host.WorldSync.SerializeCompactState());
            var a = new Driver("a", await srv.EnterAsync("a", "A"));
            Assert.True(ConsoleCommandProcessor.TryExecute("/livemenus on", srv.Host, srv.Config, path));
            Assert.Contains("\"liveMenus\":true", srv.Host.WorldSync.SerializeCompactState());  // the same key that ScarlettNet.cpp reads
            Assert.True(srv.Host.WorldSync.GetSnapshot().LiveMenus);                         // and the HTTP state says the same
            Assert.True(ServerConfigStore.Load(path).LiveMenus);
            await a.PumpFor(300);                                                              // CollectText leaves the environment out
            Assert.Contains(a.Seen.Select(Text), t => t.StartsWith("WORLD:") && t.Contains("\"liveMenus\":true"));

            Assert.True(ConsoleCommandProcessor.TryExecute("/livemenus", srv.Host, srv.Config, path));
            Assert.True(srv.Config.LiveMenus);                                                 // asking does not change it
            Assert.True(ConsoleCommandProcessor.TryExecute("/livemenus off", srv.Host, srv.Config, path));
            Assert.False(ServerConfigStore.Load(path).LiveMenus);
            Assert.DoesNotContain("liveMenus", srv.Host.WorldSync.SerializeCompactState());
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("off", "off")]
    [InlineData("TRAFFIC", "traffic")]
    [InlineData(" all ", "all")]
    [InlineData("yes", "off")]
    [InlineData(null, "off")]
    [InlineData("3", "off")]
    public void Option_AnythingUnknownMeansOff(string? text, string expected) => Assert.Equal(expected, EntityAuthorityOption.Normalize(text));

    [Fact]
    public async Task Traffic_StopsUsingThePreviousSystemOnlyForWhatItCovers()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "off");
        Snet2UdpClient a = await srv.EnterAsync("a", "A"), b = await srv.EnterAsync("b", "B", 5);
        await WaitUntil(() => srv.Relay.AreaHost.TryGetAssignment("a", out _) && srv.Relay.AreaHost.TryGetAssignment("b", out _), 5000);
        bool aHosts = srv.Relay.AreaHost.TryGetAssignment("a", out AreaHostAssignment host) && host.IsHost;
        (Snet2UdpClient from, Snet2UdpClient to) = aHosts ? (a, b) : (b, a);
        async Task<List<string>> Relayed()
        {
            await Collect(to, 50);
            await from.SendTextAsync("AMB_VEH:x|1");
            await from.SendTextAsync("AMB_PED:x|1");
            return (await CollectText(to)).Where(t => t.StartsWith("AMB_", StringComparison.Ordinal)).Select(t => t[..7]).Order().ToList();
        }
        Assert.Equal(["AMB_PED", "AMB_VEH"], await Relayed());
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Vehicles);
        Assert.Equal(["AMB_PED", "AMB_VEH"], await Relayed());
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Traffic);
        Assert.Equal(["AMB_PED"], await Relayed());
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.All);
        Assert.Empty(await Relayed());
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Off);
        Assert.Equal(["AMB_PED", "AMB_VEH"], await Relayed());
    }

    [Fact]
    public async Task Off_NothingOfTheRegistryTravels_AndAClientThatDoesNotKnowItOnlyGetsTheOffer()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "off");
        Snet2UdpClient a = await srv.EnterAsync("a", "A"), b = await srv.EnterAsync("b", "B", 5);
        async Task<List<Snet2Tlv>> Registry()
        {
            for (int i = 0; i < 5; i++) { await a.SendTextAsync(Sync("a", i)); await Task.Delay(60); }
            return (await Collect(b, 600)).Where(t => t.Tag is >= (byte)Snet2Tag.EntitySpawnReq and <= (byte)Snet2Tag.EntityDamage).ToList();
        }
        // The same greeting as before the registry, and three things that an older client leaves out of its answer.
        Assert.Equal(0xFFu | (uint)(Snet2Caps.Posture | Snet2Caps.ShortMotion | Snet2Caps.VoiceManners | Snet2Caps.NpcPosture), (uint)Snet2Caps.AllImplemented);
        Assert.Empty(await Registry());
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Vehicles);
        Assert.Equal((byte)Snet2Tag.EntityRules, Assert.Single(await Registry()).Tag);
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Off);
        Assert.Empty(await Registry());
    }

    [Fact]
    public async Task Revive_OnlyTheDead_InTime_AndByTheLiving()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient down = await srv.EnterAsync("down", "Down", 5), medic = await srv.EnterAsync("medic", "Medic");
        async Task<bool> Revived()
        {
            await Collect(down, 30);
            await medic.SendTextAsync("REVIVE:medic|down");
            return (await CollectText(down)).Contains("REVIVE:medic|down");
        }
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Vehicles);
        Assert.False(await Revived());                              // alive
        await down.SendTextAsync(Sync("down", 5, health: 0));
        Assert.True(await Revived());                               // just died
        await medic.SendTextAsync(Sync("medic", 0, health: 0));
        Assert.False(await Revived());                              // the rescuer is dead too
        await medic.SendTextAsync(Sync("medic", 0));
        Assert.True(await Revived());
        await down.SendTextAsync(Sync("down", 5));
        Assert.False(await Revived());                              // back on its feet
        await down.SendTextAsync(Sync("down", 5, health: 0));
        await Task.Delay(ScarlettUdpRelay.ReviveWindow + TimeSpan.FromMilliseconds(300));
        Assert.False(await Revived());                              // too late: the hospital is already on its way
        srv.Relay.SetEntityAuthority(EntityAuthorityMode.Off);
        Assert.True(await Revived());                               // the previous rules are back, without a restart
    }

    [Fact]
    public async Task Revive_WithTheRegistryOff_IsPassedOnAsBefore()
    {
        await using var srv = new UdpTestServer(c => c.EntityAuthority = "off");
        Snet2UdpClient down = await srv.EnterAsync("down", "Down", 5), medic = await srv.EnterAsync("medic", "Medic");
        Assert.Equal(EntityAuthorityMode.Off, srv.Relay.Entities.Mode);
        async Task<bool> Revived()
        {
            await Collect(down, 30);
            await medic.SendTextAsync("REVIVE:medic|down");
            return (await CollectText(down)).Contains("REVIVE:medic|down");
        }
        Assert.True(await Revived());                               // the server did not look at who was dead
        await medic.SendTextAsync(Sync("medic", 0, health: 0));
        Assert.True(await Revived());
        await medic.SendTextAsync(Sync("medic", 0));
        await down.SendTextAsync(Sync("down", 5, health: 0));
        await Task.Delay(ScarlettUdpRelay.ReviveWindow + TimeSpan.FromMilliseconds(300));
        Assert.True(await Revived());                               // nor at how long ago
    }
}
