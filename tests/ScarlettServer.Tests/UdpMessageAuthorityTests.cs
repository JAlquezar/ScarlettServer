using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>F1.6 and F1.7: the server decides who says what, and survives hostile traffic.</summary>
public sealed class UdpMessageAuthorityTests
{
    [Theory]
    [InlineData("CHAT:[Server]|hello", "CHAT:Mallory|hello")]
    [InlineData("SHOT:victim|1|2|3|4|5|6|0x1", "SHOT:mallory|1|2|3|4|5|6|0x1")]
    [InlineData("HIT:third|victim|0x1|40", "HIT:mallory|victim|0x1|40")]
    [InlineData("HIT:third|victim|0x1|40|21030", "HIT:mallory|victim|0x1|40|21030")]
    [InlineData("HIT:third|victim|0x1|40|-1", "HIT:mallory|victim|0x1|40")]
    [InlineData("HIT:third|victim|0x1|40|x|9", "HIT:mallory|victim|0x1|40")]
    [InlineData("REVIVE:third|victim", "REVIVE:mallory|victim")]
    [InlineData("OUTFIT:victim|0xA14F843D", "OUTFIT:mallory|0xA14F843D")]
    [InlineData("VEH_LOOK:victim|0x00001234|none|0", "VEH_LOOK:mallory|0x00001234|none|0")]
    [InlineData("VEHDMG:victim|0x00001234|900|900|0|0|0", "VEHDMG:mallory|0x00001234|900|900|0|0|0")]
    [InlineData("VOICE:victim|1|0|AAAA", "VOICE:mallory|1|0|AAAA")]
    [InlineData("AMB_HIT:victim|P|1|10|0x1|1", "AMB_HIT:mallory|P|1|10|0x1|1")]
    [InlineData("AMB_CLAIM:victim|7", "AMB_CLAIM:mallory|7")]
    public async Task SenderIsAlwaysTheSessionOwner(string sent, string expected)
    {
        await using var srv = new UdpTestServer(c => { if (sent.StartsWith("AMB_", StringComparison.Ordinal)) c.EntityAuthority = "off"; }) /* the registry replaces these */;
        Snet2UdpClient victim = await srv.EnterAsync("victim", "Victim", 5);
        Snet2UdpClient mallory = await srv.EnterAsync("mallory", "Mallory");
        await Collect(victim, 700); // area host assignment
        if (sent.StartsWith("REVIVE:", StringComparison.Ordinal))
        {
            await victim.SendTextAsync(Sync("victim", 5, health: 0));
            await Task.Delay(100);
        }
        await mallory.SendTextAsync(sent);
        List<string> got = await CollectText(victim);
        Assert.Contains(expected, got);
        Assert.DoesNotContain(sent, got);
    }

    [Fact]
    public async Task Sync_CannotMoveOrRenameAnotherPlayer()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient victim = await srv.EnterAsync("victim", "Victim", 5);
        Snet2UdpClient mallory = await srv.EnterAsync("mallory", "Mallory");
        await Collect(victim, 50);
        await mallory.SendTextAsync(Sync("victim", 77, name: "Admin"));
        Assert.Contains(await CollectText(victim), t => t.StartsWith("SYNC:mallory|77|") && t.Contains("|Mallory|"));
        Assert.Equal(5, srv.Host.WorldSync.GetSnapshot().Entities.Single(e => e.PlayerId == "victim").X, 1);
    }

    [Fact]
    public async Task BinaryNodes_CarryTheSessionIdentity()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient victim = await srv.EnterAsync("victim", "Victim", 5);
        Snet2UdpClient mallory = await srv.EnterAsync("mallory", "Mallory");
        await Collect(victim, 50);
        await mallory.SendAsync(Node(Movement("victim", 3) with { DisplayName = "[Server]", BucketId = 9 }));
        await mallory.SendAsync(new Snet2Tlv((byte)Snet2Tag.NodeAppearance, Snet2NodeCodecs.EncodeAppearance(new Snet2AppearanceNode("victim", 1, [5]) { Worn = [7, 8] })));
        await mallory.SendAsync(new Snet2Tlv((byte)Snet2Tag.VoiceOpusFrame, Snet2NodeCodecs.EncodeVoiceFrame(new Snet2VoiceFrame("victim", 1, 0, 1, [1, 2, 3]))));

        List<Snet2Tlv> got = await Collect(victim);
        Snet2Tlv mvTlv = Assert.Single(got, t => t.Tag == (byte)Snet2Tag.NodeMovement);
        Assert.True(Snet2NodeCodecs.TryDecodeMovement(mvTlv.Payload, out Snet2MovementNode mv));
        Assert.Equal(("mallory", "Mallory", 0), (mv.PlayerId, mv.DisplayName, mv.BucketId));
        Assert.True(Snet2NodeCodecs.TryDecodeAppearance(Assert.Single(got, t => t.Tag == (byte)Snet2Tag.NodeAppearance).Payload, out Snet2AppearanceNode ap));
        Assert.Equal("mallory", ap.PlayerId);
        Assert.Equal([7UL, 8UL], ap.Worn);
        Assert.True(Snet2NodeCodecs.TryDecodeVoiceFrame(Assert.Single(got, t => t.Tag == (byte)Snet2Tag.VoiceOpusFrame).Payload, out Snet2VoiceFrame vf));
        Assert.Equal("mallory", vf.SenderId);
    }

    [Fact]
    public async Task ServerMessages_AreNotRelayedFromClients()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient victim = await srv.EnterAsync("victim", "Victim", 5);
        Snet2UdpClient mallory = await srv.EnterAsync("mallory", "Mallory");
        await Collect(victim, 50);
        foreach (string s in new[] { "EVENT:kill|Mallory|Victim", "EVENT:join|Ghost", "VOICEMUTE:1", "WORLD:{\"weather\":\"storm\"}", "AREAHOST:1|mallory|1|99", "HELLO:x", "free text" })
            await mallory.SendTextAsync(s);
        await Task.Delay(250);
        while (victim.Inbox.TryRead(out Snet2Tlv t))
        {
            Assert.DoesNotContain("storm", Text(t));
            Assert.DoesNotContain("|99", Text(t));
            Assert.False(Text(t).StartsWith("EVENT:") || Text(t).StartsWith("VOICEMUTE") || Text(t) == "free text", Text(t));
        }
        Assert.Empty(srv.Host.WorldSync.GetScoreboardSummary());
    }

    [Fact]
    public async Task Kill_ComesFromARelayedHitAndTheVictimsDeath()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient victim = await srv.EnterAsync("victim", "Victim", 5);
        Snet2UdpClient killer = await srv.EnterAsync("killer", "Killer");

        await victim.SendTextAsync(Sync("victim", 5, health: 0)); // nobody hit them
        await victim.SendTextAsync(Sync("victim", 5));
        await Task.Delay(100);
        Assert.Empty(srv.Host.WorldSync.GetScoreboardSummary());

        await killer.SendTextAsync("HIT:x|victim|0x1|200");
        await killer.SendTextAsync("HIT:x|killer|0x1|200"); // cannot hit oneself
        await Task.Delay(100);
        await Collect(killer, 0);
        await victim.SendTextAsync(Sync("victim", 5, health: 0));
        Assert.Contains("EVENT:kill|Killer|Victim", await CollectText(killer));
        PlayerScore score = Assert.Single(srv.Host.WorldSync.GetScoreboardSummary(), s => s.Player == "Killer");
        Assert.Equal(1, score.Kills);
    }

    /// <summary>Without this each one leaves their character standing for half a minute in the game of the other.</summary>
    [Fact]
    public async Task WhoeverNoLongerSharesTheWorld_IsTakenAwayFromTheGameOfTheOther()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient a = await srv.EnterAsync("alice", "Alice"), b = await srv.EnterAsync("bob", "Bob", 2), c = await srv.EnterAsync("carl", "Carl", 4);
        uint n = 100;
        async Task Move() { n++; await a.SendAsync(UdpTestServer.Movement("alice", n, 0)); await b.SendAsync(UdpTestServer.Movement("bob", n, 2)); await c.SendAsync(UdpTestServer.Movement("carl", n, 4)); }
        await Move();
        await Task.Delay(200);
        srv.Relay.SetPlayerRoutingBucket("alice", 7);
        srv.Relay.SetPlayerRoutingBucket("bob", 7);
        await Move();
        List<string>[] heard = await Task.WhenAll(CollectText(a, 1200), CollectText(b, 1200), CollectText(c, 1200));
        static string[] Gone(List<string> said) => [.. said.Where(t => t.StartsWith("PEERLEFT:", StringComparison.Ordinal)).Select(t => t[9..]).Order()];
        Assert.Equal(["carl"], Gone(heard[0]));
        Assert.Equal(["carl"], Gone(heard[1]));
        Assert.Equal(["alice", "bob"], Gone(heard[2]));

        // There and back before anybody notices: nothing is said.
        srv.Relay.SetPlayerRoutingBucket("bob", 0);
        srv.Relay.SetPlayerRoutingBucket("bob", 7);
        Assert.Empty(Gone(await CollectText(a, 900)));
    }

    [Fact]
    public async Task Bucket_IsForgottenWithWhoeverLeaves()
    {
        await using var srv = new UdpTestServer();
        await srv.EnterAsync("bob", "Bob");
        int BucketOf(string id) => srv.Relay.Snet2Transport!.TryGetSessionByPlayerId(id, out Snet2ServerSession? s) ? s!.BucketId : -1;
        Assert.True(srv.Relay.SetPlayerRoutingBucket("bob", 7));
        Assert.Equal(7, BucketOf("bob"));
        srv.Relay.DisconnectPlayer("bob", "left");
        await srv.EnterAsync("bob", "Bob");
        Assert.Equal(0, BucketOf("bob"));
    }

    [Fact]
    public async Task Bucket_IsChosenByTheServer_AndReturnsToTheAssignedOne()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient a = await srv.EnterAsync("alice", "Alice");
        Snet2UdpClient b = await srv.EnterAsync("bob", "Bob", 2);
        Assert.True(srv.Relay.SetPlayerRoutingBucket("bob", 7));
        int BucketOf(string id) => srv.Relay.Snet2Transport!.TryGetSessionByPlayerId(id, out Snet2ServerSession? s) ? s!.BucketId : -1;

        await a.SendAsync(Bucket(7)); // asks for Bob's
        await WaitUntil(() => BucketOf("alice") != 0);
        Assert.NotEqual(7, BucketOf("alice"));
        await a.SendAsync(Bucket(0));
        await WaitUntil(() => BucketOf("alice") == 0);

        await b.SendAsync(Bucket(5));
        await WaitUntil(() => BucketOf("bob") is not 7 and not 5);
        await b.SendAsync(Bucket(0)); // back to where the admin put them, not to the public world
        await WaitUntil(() => BucketOf("bob") == 7);
    }

    [Fact]
    public async Task HostileTraffic_NeitherStopsTheRelayNorGrowsMemory()
    {
        await using var srv = new UdpTestServer();
        var errors = new List<string>();
        srv.Relay.Line += l => { if (l.Contains("packet discarded")) lock (errors) errors.Add(l); };
        Snet2UdpClient alice = await srv.EnterAsync("alice", "Alice");
        Snet2UdpClient bob = await srv.EnterAsync("bob", "Bob", 2);
        var rnd = new Random(20261222);

        using var raw = new UdpClient(0);
        for (int i = 0; i < 3000; i++)
        {
            byte[] junk = new byte[rnd.Next(0, 1400)];
            rnd.NextBytes(junk);
            if (junk.Length > 4 && i % 2 == 0) { junk[0] = (byte)'S'; junk[1] = (byte)'2'; junk[2] = new byte[] { 1, 2, 3, 4, 0x10, 0x7F }[rnd.Next(6)]; }
            await raw.SendAsync(junk, srv.RelayEndPoint);
            if (i % 300 == 0) await Task.Delay(20);
        }

        string[] kinds = ["SYNC", "SHOT", "HIT", "REVIVE", "OUTFIT", "VEH_LOOK", "VEHDMG", "VOICE", "CHAT", "AMB_VEH", "AMB_PED", "AMB_HIT", "AMB_CLAIM", "EVENT"];
        byte[] tags = [0x01, 0x03, 0x04, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x20, 0xEE];
        for (int i = 0; i < 1500; i++)
        {
            byte[] body = new byte[rnd.Next(0, 300)];
            rnd.NextBytes(body);
            if (i % 2 == 0) await alice.SendAsync(new Snet2Tlv(tags[rnd.Next(tags.Length)], body));
            else await alice.SendTextAsync($"{kinds[rnd.Next(kinds.Length)]}:{new string('|', rnd.Next(0, 30))}NaN|{Encoding.Latin1.GetString(body)}");
            if (i % 200 == 0) await Task.Delay(100);
        }
        await alice.SendTextAsync("SYNC:alice|NaN|Infinity|1e308|0");

        Assert.True(srv.Relay.IsRunning);
        Assert.Equal(2, srv.Relay.Snet2Transport!.ActiveSessionCount);
        Assert.True(srv.Relay.Snet2Transport.Nodes.TrackedVehicleCount <= Snet2NodeStore.MaxTrackedVehicles);
        await Task.Delay(1100); // quota windows
        await alice.SendAsync(Bucket(0)); // some random messages were valid requests for a private bucket
        Snet2UdpClient carol = await srv.EnterAsync("carol", "Carol", 4); // newcomers still get in
        await Collect(alice, 100);
        await bob.SendTextAsync("CHAT:x|alive");
        Assert.Contains("CHAT:Bob|alive", await CollectText(alice, 400));
        Assert.Contains("CHAT:Bob|alive", await CollectText(carol, 0));
        Assert.Empty(errors);
    }

    [Fact]
    public void Transport_SurvivesMutatedHandshakesAndTruncatedPackets()
    {
        var sessions = new InMemorySessionAuthority();
        byte[] seed = SHA256.HashData("s"u8);
        sessions.Grant("tok", "p1", "P1", Snet2Ed25519.GetPublicKey(seed));
        var srv = new Snet2ServerTransport(new byte[32]) { Authority = sessions };
        var sink = new CaptureSink();
        var ep = new IPEndPoint(IPAddress.Loopback, 5000);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var client = new Snet2ClientSession("p1", "tok", seed);
        srv.TryHandlePacket(ep, client.BuildHello(), sink, 0, now, out _);
        var replies = new List<byte[]>();
        client.OnDatagram(sink.Sent[^1], 0, replies);
        byte[] auth = replies[0];

        for (int len = 0; len < auth.Length; len++) srv.TryHandlePacket(ep, auth.AsSpan(0, len), sink, 0, now, out _);
        for (int i = 0; i < auth.Length; i++)
        {
            byte[] bad = [.. auth];
            bad[i] ^= 0x41;
            srv.TryHandlePacket(ep, bad, sink, 0, now, out _);
        }
        Assert.Equal(0, srv.ActiveSessionCount);

        // A repeated packet gets the same answer and never a second session.
        srv.TryHandlePacket(ep, auth, sink, 0, now, out _);
        byte[] hello = sink.Sent.Last(p => p[2] == (byte)Snet2PacketKind.ServerHello);
        srv.TryHandlePacket(ep, auth, sink, 0, now, out _);
        Assert.Equal(hello, sink.Sent[^1]);
        Assert.Equal(1, srv.HandshakesCompleted);

        // The same packet from another address fails its cookie; after the session ends it cannot reopen it.
        srv.TryHandlePacket(new IPEndPoint(IPAddress.Loopback, 5001), auth, sink, 0, now, out _);
        Assert.True(srv.TryGetSessionByPlayerId("p1", out Snet2ServerSession? s));
        Assert.True(srv.CloseSession(s!));
        srv.TryHandlePacket(ep, auth, sink, 0, now, out _);
        Assert.Equal(0, srv.ActiveSessionCount);
    }

    [Fact]
    public void Session_IsLimited_AndOnlyTheNewestPacketMovesItsAddress()
    {
        var sessions = new InMemorySessionAuthority();
        byte[] seed = SHA256.HashData("s"u8);
        sessions.Grant("tok", "p1", "P1", Snet2Ed25519.GetPublicKey(seed));
        var srv = new Snet2ServerTransport(new byte[32]) { Authority = sessions };
        var sink = new CaptureSink();
        var home = new IPEndPoint(IPAddress.Loopback, 5000);
        var moved = new IPEndPoint(IPAddress.Loopback, 6000);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var client = new Snet2ClientSession("p1", "tok", seed);
        var replies = new List<byte[]>();
        srv.TryHandlePacket(home, client.BuildHello(), sink, 5000, now, out _);
        client.OnDatagram(sink.Sent[^1], 0, replies);
        srv.TryHandlePacket(home, replies[0], sink, 5000, now, out _);
        client.OnDatagram(sink.Sent.Last(p => p[2] == (byte)Snet2PacketKind.ServerHello), 0, replies);
        Assert.True(client.IsConnected);
        srv.TryGetSessionByPlayerId("p1", out Snet2ServerSession? sess);

        var tlv = new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, "PING"u8.ToArray());
        byte[] older = client.Seal([tlv]);
        srv.TryHandlePacket(home, client.Seal([tlv]), sink, 5000, now, out _);
        srv.TryHandlePacket(moved, older, sink, 5000, now, out _);
        Assert.Equal(home, sess!.EndPoint);
        srv.TryHandlePacket(moved, client.Seal([tlv]), sink, 5000, now, out _);
        Assert.Equal(moved, sess.EndPoint);

        int accepted = 0;
        for (int i = 0; i < 3000; i++)
        {
            srv.TryHandlePacket(moved, client.Seal([tlv]), sink, 5100, now, out Snet2InboundDispatch? d);
            if (d is not null) accepted++;
        }
        Assert.InRange(accepted, 1, Snet2ServerTransport.MaxPacketsPerSessionPerSecond);
        Assert.True(srv.RateLimited >= 1800);
    }

    [Fact]
    public void ReliableLane_IgnoresFramesFarAhead_AndReportsBacklog()
    {
        var lane = new Snet2ReliableChannel(0);
        for (uint seq = 2; seq < 20_000; seq += 1)
        {
            byte[] f = new byte[8];
            BitConverter.TryWriteBytes(f.AsSpan(1, 4), seq);
            Assert.Empty(lane.OnIncomingFrame(f, out _));
        }
        Assert.True(lane.BufferedFrames <= Snet2ReliableChannel.MaxReorderAhead);
        Assert.False(lane.IsBacklogged);
        for (int i = 0; i <= Snet2ReliableChannel.MaxPending; i++) lane.EnqueueSend(1, []);
        Assert.True(lane.IsBacklogged);
    }

    [Fact]
    public void TrafficGuard_LimitsEachAddress_AndKeepsABoundedTable()
    {
        var guard = new UdpTrafficGuard();
        IPAddress noisy = IPAddress.Parse("10.0.0.1"), quiet = IPAddress.Parse("10.0.0.2");
        Assert.Equal(UdpTrafficGuard.HandshakeBurst, Enumerable.Range(0, 500).Count(_ => guard.TryAccept(noisy, 100, true, 1000)));
        Assert.True(guard.TryAccept(quiet, 100, true, 1000));
        Assert.True(guard.TryAccept(noisy, 100, true, 2000)); // recovers
        Assert.InRange(Enumerable.Range(0, 9000).Count(_ => guard.TryAccept(quiet, 100, false, 1000)), 4000, UdpTrafficGuard.PacketsPerSecond);
        Assert.False(guard.TryAccept(quiet, UdpTrafficGuard.MaxDatagramBytes + 1, false, 9000));

        for (int i = 0; i < 20_000; i++) guard.TryAccept(new IPAddress(0x0B000000L + i), 50, false, 9000);
        Assert.True(guard.TrackedAddresses <= UdpTrafficGuard.MaxTrackedAddresses);
    }

    /// <summary>A copy stood there half a minute after its player went to another part of the world.</summary>
    [Fact]
    public async Task WhoeverGoesToAnotherWorld_IsNothingForTheOnesOfAThird()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient ana = await srv.EnterAsync("ana", "Ana", 5), bea = await srv.EnterAsync("bea", "Bea", 9), far = await srv.EnterAsync("far", "Far", 12);
        srv.Host.UdpRelay!.SetPlayerRoutingBucket("far", 3);
        await Task.WhenAll(Collect(ana, 300), Collect(bea, 300), Collect(far, 300));
        srv.Host.UdpRelay.SetPlayerRoutingBucket("ana", 4);
        List<string>[] got = await Task.WhenAll(CollectText(ana, 1200), CollectText(bea, 1200), CollectText(far, 1200));
        Assert.Contains("PEERLEFT:bea", got[0]);
        Assert.Contains("PEERLEFT:ana", got[1]);
        Assert.DoesNotContain(got[0].Concat(got[2]), t => t is "PEERLEFT:far" or "PEERLEFT:ana");
        srv.Host.UdpRelay.SetPlayerRoutingBucket("ana", 4);  // it is already there
        Assert.DoesNotContain(await CollectText(bea, 900), t => t.StartsWith("PEERLEFT:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WhoeverIsHidden_SeesTheRest_AndIsNotThereForAnybody()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient boss = await srv.EnterAsync("boss", "Boss", 5), ana = await srv.EnterAsync("ana", "Ana", 9);
        await ana.SendAsync(Node(Movement("ana", 9)));
        await boss.SendAsync(Node(Movement("boss", 5)));
        await Task.WhenAll(Collect(boss, 300), Collect(ana, 300));
        srv.Host.UdpRelay!.Hide("boss", true);
        Assert.Contains("PEERLEFT:boss", await CollectText(ana));
        async Task<(bool Sees, bool Seen)> Look(double at)
        {
            await boss.SendAsync(Node(Movement("boss", at) with { Sequence = (uint)(at * 10) }));
            await ana.SendAsync(Node(Movement("ana", at) with { Sequence = (uint)(at * 10) }));
            await boss.SendTextAsync("HIT:boss|ana|0x1|40");
            List<Snet2Tlv>[] got = await Task.WhenAll(Collect(boss, 500), Collect(ana, 500));
            bool From(List<Snet2Tlv> all, string id) => all.Any(t => t.Tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(t.Payload, out Snet2MovementNode m) && m.PlayerId == id);
            Assert.DoesNotContain(got[0], t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel && Encoding.UTF8.GetString(t.Payload) == "PEERLEFT:ana");
            return (From(got[0], "ana"), From(got[1], "boss") || got[1].Any(t => t.Tag == (byte)Snet2Tag.LegacyTextTunnel && Encoding.UTF8.GetString(t.Payload).StartsWith("HIT:boss", StringComparison.Ordinal)));
        }
        Assert.Equal((true, false), await Look(20));
        srv.Host.UdpRelay.Hide("boss", false);
        Assert.Equal((true, true), await Look(40));
    }

    private static Snet2MovementNode Movement(string id, double x) => new(
        id, 1, x, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 1, 0, 200, 0, 0, 0, 0, 0);
    private static Snet2Tlv Node(Snet2MovementNode m) => new((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(m));
    private static Snet2Tlv Bucket(int id) => new((byte)Snet2Tag.BucketAssign, Snet2NodeCodecs.EncodeBucketAssign(new Snet2BucketAssign(id, "storm", 3, 0)));

    private sealed class CaptureSink : ISnet2PacketSink
    {
        public List<byte[]> Sent { get; } = [];
        public void SendRaw(IPEndPoint remote, ReadOnlyMemory<byte> datagram) => Sent.Add(datagram.ToArray());
    }
}
