using System.IO;
using System.Text;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The full synchronization inside the real server: encrypted UDP, console and the bot that repeats the player.</summary>
public sealed partial class LiveRelayTests
{
    private static bool IsLive(Snet2Tlv t) => Snet2LiveWire.IsLive(t.Tag);

    /// <summary>A person with a game that knows the registry and the full synchronization.</summary>
    private sealed class Person(string id, Snet2UdpClient link, bool answers = true)
    {
        private uint _seq, _act;
        public EntityClient Entities { get; } = new(id) { CreateDelayMs = 30 };
        public List<Snet2Tlv> Seen { get; } = [];
        public LiveHello? Offer { get; private set; }
        public double X;
        public uint Car, Flags;

        public async Task Until(Func<bool> done, int timeoutMs = 6000)
        {
            for (long end = Environment.TickCount64 + timeoutMs; !done(); await Task.Delay(20))
            {
                Assert.True(Environment.TickCount64 < end, $"{id}: condition not met in time");
                long now = Environment.TickCount64;
                while (link.Inbox.TryRead(out Snet2Tlv tlv))
                {
                    Seen.Add(tlv);
                    Entities.OnMessage(tlv, now);
                    if (tlv.Tag != (byte)Snet2Tag.LiveHello || !Snet2LiveWire.TryDecode(tlv.Payload, out LiveHello hello)) continue;
                    Offer = hello;
                    if (hello.On && answers) await Say(Snet2Tag.LiveHello, Snet2LiveWire.Encode(new LiveHello(true, hello.Generation)), reliable: true);
                }
                if (Car != 0) Entities.SetPose(Car, X, 0, 0, 0, 0, 0);
                await link.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(new Snet2MovementNode(
                    id, ++_seq, X, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, Car != 0 ? 0 : -1, Car, Car != 0 ? 0xE35F4C932B2E9C3FUL : 0UL, 1, 50, 200, 0, Flags, 0f, 0f, 0,
                    HasAimTarget: true, AimX: 10, AimY: 20))));
                await link.SendAsync(Entities.Step(now));
            }
        }

        public Task For(int ms)
        {
            long end = Environment.TickCount64 + ms;
            return Until(() => Environment.TickCount64 >= end, ms + 3000);
        }

        public Task Say(Snet2Tag tag, byte[] payload, bool reliable) => link.SendAsync([(new Snet2Tlv((byte)tag, payload), reliable)]);
        public Task Do(LivePlayerAct act) => Say(Snet2Tag.PlayerAct, Snet2LiveWire.Encode(act with { Seq = ++_act, X = X }), reliable: false);
        public Task Text(string text) => link.SendTextAsync(text);

        public List<LivePlayerAct> Acts(string of) => Seen.Where(t => t.Tag == (byte)Snet2Tag.PlayerAct)
            .Select(t => { Assert.True(Snet2LiveWire.TryDecode(t.Payload, out LivePlayerAct a)); return a; }).Where(a => a.Player == of).ToList();
        public List<Snet2MovementNode> Moves(string of) => Seen.Where(t => t.Tag == (byte)Snet2Tag.NodeMovement)
            .Select(t => { Assert.True(Snet2NodeCodecs.TryDecodeMovement(t.Payload, out Snet2MovementNode m)); return m; }).Where(m => m.PlayerId == of).ToList();
    }

    [Fact]
    public async Task Off_NothingOfThisIsSent()
    {
        await using var srv = new UdpTestServer(c => c.FullSync = false);
        var a = new Person("a", await srv.EnterAsync("a", "A"));
        var b = new Person("b", await srv.EnterAsync("b", "B", 5)) { X = 5 };
        await a.Do(new LivePlayerAct { Jumps = 1 });
        await a.Say(Snet2Tag.WorldEvent, Snet2LiveWire.Encode(new LiveWorldEvent { Kind = LiveEventKind.Blast, X = 3 }), reliable: true);
        await Task.WhenAll(a.For(1200), b.For(1200));
        Assert.NotEmpty(b.Seen);
        Assert.DoesNotContain(a.Seen.Concat(b.Seen), IsLive);
    }

    [Fact]
    public async Task Console_TurnsItOnAndOff_WithPlayersInside()
    {
        await using var srv = new UdpTestServer(c => c.FullSync = false);
        string path = Path.Combine(Path.GetTempPath(), $"ss-live-{Guid.NewGuid():N}.json");
        try
        {
            var a = new Person("a", await srv.EnterAsync("a", "A"));
            var b = new Person("b", await srv.EnterAsync("b", "B", 5)) { X = 5 };
            var old = new Person("old", await srv.EnterAsync("old", "Old", 6), answers: false) { X = 6 };
            Assert.True(ConsoleCommandProcessor.TryExecute("/fullsync on", srv.Host, srv.Config, path));
            Assert.True(ServerConfigStore.Load(path).FullSync);
            await Task.WhenAll(a.Until(() => a.Offer is { On: true }), b.Until(() => b.Offer is { On: true }), old.Until(() => old.Offer is { On: true }));
            await Task.WhenAll(a.For(200), b.For(200));
            await a.Do(new LivePlayerAct { Jumps = 1, Move = LiveMove.Jump });
            await b.Until(() => b.Acts("a").Any(x => x.Move == LiveMove.Jump));
            await old.For(200);
            Assert.Empty(old.Acts("a"));  // a client that does not answer keeps receiving only what it understands

            // Only one part of it, with everybody inside.
            Assert.True(ConsoleCommandProcessor.TryExecute("/fullsync dents off", srv.Host, srv.Config, path));
            await Task.WhenAll(a.Until(() => a.Offer is { On: true, Off: LiveParts.Dents }), b.Until(() => b.Offer is { On: true, Off: LiveParts.Dents }));
            Assert.Equal("dents", ServerConfigStore.Load(path).FullSyncWithout);
            Assert.True(ConsoleCommandProcessor.TryExecute("/fullsync dents on", srv.Host, srv.Config, path));
            await a.Until(() => a.Offer is { On: true, Off: LiveParts.None });

            Assert.True(ConsoleCommandProcessor.TryExecute("/fullsync off", srv.Host, srv.Config, path));
            Assert.False(ServerConfigStore.Load(path).FullSync);
            await Task.WhenAll(a.Until(() => a.Offer is { On: false }), b.Until(() => b.Offer is { On: false }));
            b.Seen.Clear();
            await a.Do(new LivePlayerAct { Jumps = 2, Move = LiveMove.Jump });
            await b.For(400);
            Assert.DoesNotContain(b.Seen, IsLive);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task WhoeverEntersWithItOnIsOfferedIt()
    {
        await using var srv = new UdpTestServer(c => c.FullSync = true);
        var a = new Person("a", await srv.EnterAsync("a", "A"));
        await a.Until(() => a.Offer is { On: true });
    }

    [Fact]
    public async Task TheDoubleDoesWhatThePlayerDoes_AFewMetersAside()
    {
        await using var srv = new UdpTestServer(c => { c.FullSync = true; c.EntityAuthority = "all"; });
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        await me.Until(() => me.Offer is { On: true });
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot double 6", srv.Host, srv.Config));
        string bot = srv.Host.Bot.GetActiveBots().Single().BotId;
        me.Flags = 2;  // aiming
        await me.Until(() => me.Moves(bot).Any(m => Math.Abs(m.X - 6) < 0.05 && m.CombatFlags == 2 && m.WeaponHash == 50 && m.Seat == -1));

        await me.Do(new LivePlayerAct { Move = LiveMove.Climb, Climbs = 1, AimX = 10, AimY = 20 });
        await me.Until(() => me.Acts(bot).Any(a => a.Move == LiveMove.Climb && Math.Abs(a.X - 6) < 0.05 && Math.Abs(a.AimX - 16) < 0.05));
        await me.Do(new LivePlayerAct { Flags = LivePlayerFlags.Strike, Strikes = 1, Strike = 77 });
        await me.Until(() => me.Acts(bot).Any(a => a.Strike == 77 && a.TargetPlayer == "me"));
        await me.Text("SHOT:me|1|2|3|4|5|6|0x00000032");
        await me.Until(() => me.Seen.Any(t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel && Encoding.UTF8.GetString(t.Payload).StartsWith($"SHOT:{bot}|7.00|2.00|3|10.00|5.00|6|", StringComparison.Ordinal)));
        await me.Say(Snet2Tag.WorldEvent, Snet2LiveWire.Encode(new LiveWorldEvent { Id = 4, Kind = LiveEventKind.Blast, What = 5, X = 20 }), reliable: true);
        await me.Until(() => me.Seen.Any(t => t.Tag == (byte)Snet2Tag.WorldEvent && Snet2LiveWire.TryDecode(t.Payload, out LiveWorldEvent e) && e.Player == bot && Math.Abs(e.X - 26) < 0.05));
    }

    [Fact]
    public async Task TheRealPostureOfAPlayerArrives_AndTheDoubleHasItToo()
    {
        await using var srv = new UdpTestServer(c => { c.FullSync = true; c.EntityAuthority = "all"; });
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        var near = new Person("near", await srv.EnterAsync("near", "Near", 5)) { X = 5 };
        var old = new Person("old", await srv.EnterAsync("old", "Old", 6, caps: Snet2Caps.AllImplemented & ~(Snet2Caps.Posture | Snet2Caps.ShortMotion))) { X = 6 };
        await Task.WhenAll(me.Until(() => me.Offer is { On: true }), near.Until(() => near.Offer is { On: true }), old.Until(() => old.Offer is { On: true }));
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot double 6", srv.Host, srv.Config));
        string bot = srv.Host.Bot.GetActiveBots().Single().BotId;
        await me.Until(() => me.Moves(bot).Count > 0);

        static ushort SlotOf(Person who, string of) => who.Seen.Where(t => t.Tag == (byte)Snet2Tag.PlayerCard)
            .Select(t => { Assert.True(Snet2LiveWire.TryDecode(t.Payload, out LivePlayerCard c)); return c; }).LastOrDefault(c => c.Player == of).Slot;
        static List<BodyPoseHeader> Poses(Person who, string of) => who.Seen.Where(t => t.Tag == (byte)Snet2Tag.Posture)
            .Select(t => { Assert.True(Snet2BodyPose.TryRead(t.Payload, out BodyPoseHeader h)); return h; }).Where(h => h.Slot == SlotOf(who, of) && h.Slot != 0).ToList();

        uint seq = 0;
        for (int i = 0; i < 40; i++)
        {
            await me.Say(Snet2Tag.Posture, BodyPoseTests.Pose(++seq, 0.5, 0, 1.25), reliable: false);
            await Task.WhenAll(me.For(25), near.For(25), old.For(25));
        }
        Assert.InRange(Poses(near, "me").Count, 25, 40);
        Assert.Equal((0.5, 1.25), (Math.Round(Poses(near, "me")[^1].X, 2), Math.Round(Poses(near, "me")[^1].Z, 2)));
        Assert.InRange(Poses(me, bot).Count, 20, 40);   // on the double one sees oneself
        Assert.Equal(6.5, Poses(me, bot)[^1].X, 0.01);
        Assert.Empty(Poses(me, "me"));
        Assert.DoesNotContain(old.Seen, t => t.Tag is (byte)Snet2Tag.Posture or (byte)Snet2Tag.PlayerCard);
    }

    [Fact]
    public async Task TheCarOfTheDoubleHasTheSameStateAsMine()
    {
        await using var srv = new UdpTestServer(c => { c.FullSync = true; c.EntityAuthority = "all"; });
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        await me.Until(() => me.Offer is { On: true } && me.Entities.Mode == EntityAuthorityMode.All);
        me.Entities.RequestSpawn(0xE35F4C932B2E9C3F, 0, 0, 0, 0);
        await me.Until(() => me.Entities.Copies.Values.Any(me.Entities.IsMine));
        me.Car = me.Entities.Copies.Values.Single(me.Entities.IsMine).NetId;
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot double", srv.Host, srv.Config));
        string bot = srv.Host.Bot.GetActiveBots().Single().BotId;
        await me.Until(() => me.Moves(bot).Any(m => m.Seat == 0 && m.VehNetId != 0 && Math.Abs(m.X - 4.5) < 0.05), 9000);
        uint twin = me.Moves(bot).Last(m => m.VehNetId != 0).VehNetId;
        await me.Say(Snet2Tag.VehicleAct, Snet2LiveWire.Encode(new LiveVehicleAct { NetId = me.Car, Seq = 1, Flags = LiveVehicleFlags.Left, Windows = 5, Doors = [255, 0, 0, 0, 0, 0] }), reliable: true);
        LiveVehicleAct? told = null;
        await me.Until(() => me.Seen.Any(t => t.Tag == (byte)Snet2Tag.VehicleAct && Snet2LiveWire.TryDecode(t.Payload, out told) && told.NetId == twin));
        Assert.Equal((LiveVehicleFlags.Left, (ushort)5, (byte)255), (told!.Flags, told.Windows, told.Doors[0]));
        Assert.Equal(0xE35F4C932B2E9C3FUL, me.Entities.Copies[twin].ModelHash);

        // It gets out with the player, and its car stays there.
        me.Car = 0;
        me.X = 3;
        await me.Until(() => me.Moves(bot).Last() is { Seat: -1 } m && Math.Abs(m.X - 7.5) < 0.05);
        Assert.Contains(twin, me.Entities.Copies.Keys);
    }

    [Fact]
    public async Task TheMirrorRepeatsTheFightsOfTheCharacters_AndTheyHurtALittle()
    {
        await using var srv = new UdpTestServer(c => { c.FullSync = true; c.EntityAuthority = "all"; });
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        await me.Until(() => me.Offer is { On: true } && me.Entities.Mode == EntityAuthorityMode.All && me.Entities.OwnCells.Count > 0, 9000);
        me.Entities.RequestSpawn(0x1234567890ABCDEF, 5, 5, 0, 0, Snet2EntityOrigin.Ambient, Snet2EntityKind.Ped);
        await me.Until(() => me.Entities.Copies.Values.Any(me.Entities.IsMine));
        uint cop = me.Entities.Copies.Values.Single(me.Entities.IsMine).NetId;
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot mirror", srv.Host, srv.Config));
        await me.Until(() => me.Entities.Copies.Values.Any(c => c.Ready && c.Kind == Snet2EntityKind.Ped && !me.Entities.IsMine(c)), 9000);
        uint twin = me.Entities.Copies.Values.Single(c => !me.Entities.IsMine(c)).NetId, seq = 0;
        LiveNpcAct? act = null;
        LiveNpcHit hit = default;
        for (int i = 0; i < 60 && (act is null || hit.NetId == 0); i++)
        {
            await me.Say(Snet2Tag.NpcAct, Snet2LiveWire.Encode(new LiveNpcAct { NetId = cop, Seq = ++seq, Flags = LiveNpcFlags.Aiming | LiveNpcFlags.Firing, Shots = (byte)seq, Weapon = 50, TargetPlayer = "me" }), reliable: false);
            await me.For(100);
            foreach (Snet2Tlv t in me.Seen)
            {
                if (t.Tag == (byte)Snet2Tag.NpcAct && Snet2LiveWire.TryDecode(t.Payload, out LiveNpcAct a)) act = a;
                if (t.Tag == (byte)Snet2Tag.NpcHit && Snet2LiveWire.TryDecode(t.Payload, out LiveNpcHit h)) hit = h;
            }
        }
        Assert.Equal((twin, 50u, "me"), (act!.NetId, act.Weapon, act.TargetPlayer));
        Assert.Equal(new LiveNpcHit(twin, "me", 50, 5), hit);
    }
}
