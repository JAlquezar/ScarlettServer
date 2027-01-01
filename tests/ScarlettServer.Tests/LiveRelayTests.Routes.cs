using System.Text;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

public sealed partial class LiveRelayTests
{
    [Fact]
    public async Task ABotDoesAgainWhatWasRecorded_WhereItWas()
    {
        await using var srv = new UdpTestServer(c => { c.FullSync = true; c.EntityAuthority = "all"; });
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        await me.Until(() => me.Offer is { On: true } && me.Entities.Mode == EntityAuthorityMode.All);
        me.Entities.RequestSpawn(0xE35F4C932B2E9C3F, 8, 0, 0, 0);
        await me.Until(() => me.Entities.Copies.Values.Any(me.Entities.IsMine));
        uint mine = me.Entities.Copies.Values.Single(me.Entities.IsMine).NetId;

        Assert.True(ConsoleCommandProcessor.TryExecute("/bot record Mi_Ruta", srv.Host, srv.Config));
        await me.For(100);
        uint seq = 0;
        for (int i = 0; i < 20; i++)
        {
            me.X += 0.2;
            if (i == 5) await me.Do(new LivePlayerAct { Move = LiveMove.Climb, Climbs = 1 });
            if (i == 10) await me.Do(new LivePlayerAct { Flags = LivePlayerFlags.Strike, Strikes = 1, Climbs = 1, Strike = 77, TargetPlayer = "me" });
            await me.Say(Snet2Tag.Posture, BodyPoseTests.Pose(++seq, me.X, 0, 1.25), reliable: false);
            await me.For(45);
        }
        await me.Text("SHOT:me|1|2|3|4|5|6|0x00000032");
        (me.Car, me.X) = (mine, 8);
        await me.For(200);
        await me.Say(Snet2Tag.VehicleAct, Snet2LiveWire.Encode(new LiveVehicleAct { NetId = mine, Seq = 1, Flags = LiveVehicleFlags.Left }), reliable: true);
        for (int i = 0; i < 20; i++) { me.X += 1; await me.For(45); }
        (me.Car, me.X) = (0, 30);
        await me.For(300);
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot save", srv.Host, srv.Config));
        Assert.Equal("mi_ruta", Assert.Single(srv.Host.Routes.All()).Name);

        // The player looks from one side.
        me.Seen.Clear();
        me.X = 15;
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot play mi_ruta once", srv.Host, srv.Config));
        string bot = srv.Host.Bot.GetActiveBots().Single().BotId;
        await me.Until(() => me.Moves(bot).Any(m => m.Seat == 0 && m.X > 25), 15_000);
        List<Snet2MovementNode> moves = me.Moves(bot);
        Assert.InRange(moves[0].X, -0.1, 1);
        Assert.Contains(moves, m => m.Seat == -1 && m.X is > 2 and < 3.9);
        Assert.Contains(me.Acts(bot), a => a.Move == LiveMove.Climb);
        LivePlayerAct blow = me.Acts(bot).First(a => a.Strike == 77);
        Assert.Equal("", blow.TargetPlayer);
        Assert.Contains(me.Seen, t => t.Tag == (byte)Snet2Tag.Posture && Snet2BodyPose.TryRead(t.Payload, out BodyPoseHeader h) && h.X is > 2 and < 3.9 && Math.Abs(h.Z - 1.25) < 0.01);
        Assert.Contains(me.Seen, t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel && Encoding.UTF8.GetString(t.Payload).StartsWith($"SHOT:{bot}|1", StringComparison.Ordinal));
        uint twin = moves.Last(m => m.Seat == 0).VehNetId;
        Assert.NotEqual(mine, twin);
        Assert.Equal(0xE35F4C932B2E9C3FUL, me.Entities.Copies[twin].ModelHash);
        Assert.Contains(me.Seen, t => t.Tag == (byte)Snet2Tag.VehicleAct && Snet2LiveWire.TryDecode(t.Payload, out LiveVehicleAct a) && a.NetId == twin && a.Flags == LiveVehicleFlags.Left);

        // Once is once: it goes with its car.
        await me.Until(() => srv.Host.Bot.ActiveCount == 0, 9000);
        await me.Until(() => !me.Entities.Copies.ContainsKey(twin), 9000);
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot forget mi_ruta", srv.Host, srv.Config));
        Assert.Empty(srv.Host.Routes.All());
    }

    [Fact]
    public async Task WhoeverLeavesWhileItIsRecorded_DoesNotLoseIt()
    {
        await using var srv = new UdpTestServer(c => c.FullSync = true);
        var me = new Person("me", await srv.EnterAsync("me", "Me"));
        await me.Until(() => me.Offer is { On: true });
        Assert.True(ConsoleCommandProcessor.TryExecute("/bot record salida me", srv.Host, srv.Config));
        await me.For(300);
        srv.Host.UdpRelay!.DisconnectPlayer("me", "test");
        Assert.Null(srv.Host.UdpRelay.Route);
        Assert.True(srv.Host.Routes.Has("salida"));
    }
}
