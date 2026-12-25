using System.Net.Http;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>F1.1 to F1.5: who gets into the UDP relay and how they leave it.</summary>
public sealed class UdpSessionSecurityTests
{
    private static readonly TimeSpan Refused = TimeSpan.FromMilliseconds(900);

    [Fact]
    public async Task Relay_OnlyAcceptsSessionsCreatedByJoin()
    {
        await using var srv = new UdpTestServer();
        string alice = await srv.JoinAsync("alice", "Alice");
        string bob = await srv.JoinAsync("bob", "Bob");

        Assert.False(await srv.Client("alice", "made-up-token").ConnectAsync(Refused), "fake token");
        Assert.False(await srv.Client("alice", bob).ConnectAsync(Refused), "someone else's token");
        Assert.False(await srv.Client("bob", alice, JoinHelper.SessionSeedOf("alice")).ConnectAsync(Refused), "own token, other player id");
        Assert.True(await srv.Client("alice", alice).ConnectAsync(TimeSpan.FromSeconds(3)), "the legitimate session");

        srv.Host.GetOnlineSessions().Single(s => s.PlayerId == "bob").LastSeenUtc = DateTimeOffset.UtcNow - ServerApiHost.SessionLifetime - TimeSpan.FromSeconds(1);
        Assert.False(await srv.Client("bob", bob).ConnectAsync(Refused), "expired token");
        Assert.Equal(1, srv.Relay.Snet2Transport!.ActiveSessionCount);
    }

    [Fact]
    public async Task Relay_WithoutAuthority_AcceptsNobody()
    {
        await using var srv = new UdpTestServer();
        string token = await srv.JoinAsync("alice", "Alice");
        srv.Relay.Authority = null;
        Assert.False(await srv.Client("alice", token).ConnectAsync(Refused));
    }

    [Fact]
    public async Task Relay_ClosesSession_WhenItExpiresWhileConnected()
    {
        await using var srv = new UdpTestServer();
        await srv.EnterAsync("alice", "Alice");
        srv.Host.UnregisterInternalSession("nobody");
        srv.Host.GetOnlineSessions().Single().LastSeenUtc = DateTimeOffset.UtcNow - ServerApiHost.SessionLifetime - TimeSpan.FromSeconds(1);
        await WaitUntil(() => srv.Relay.Snet2Transport!.ActiveSessionCount == 0, 9000);
    }

    [Fact]
    public async Task StolenToken_WithAnotherKey_CannotEnter()
    {
        await using var srv = new UdpTestServer();
        string token = await srv.JoinAsync("alice", "Alice");
        (byte[] thiefSeed, _) = Snet2Ed25519.GenerateKeyPair();
        Assert.False(await srv.Client("alice", token, thiefSeed).ConnectAsync(Refused));
        Assert.True(srv.Relay.Snet2Transport!.SessionsRejected > 0);
    }

    [Fact]
    public void ClientAuth_DoesNotCarryTheToken_AndMatchesSharedVector()
    {
        // Same inputs and digest as SelfCheckSnet2Wire in the native client.
        byte[] nonce = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        byte[] cookie = Enumerable.Range(0, 32).Select(i => (byte)(0x20 + i)).ToArray();
        byte[] xPub = Enumerable.Range(0, 32).Select(i => (byte)(0x40 + i)).ToArray();
        byte[] seed = Enumerable.Repeat((byte)7, 32).ToArray();
        byte[] auth = Snet2Wire.BuildClientAuth(
            3, nonce, cookie, xPub, Snet2Ed25519.GetPublicKey(seed), Snet2Caps.AllImplemented, seed, "p-gold", "golden-token");

        Assert.Equal(225, auth.Length);
        Assert.Equal("b6d11d61b36f8ce057b5c229916ead1751f2e35d2064c3b5ad5d2de49d44c7ae", Convert.ToHexString(SHA256.HashData(auth)).ToLowerInvariant());
        Assert.DoesNotContain("golden-token", Encoding.Latin1.GetString(auth));
        Assert.True(Snet2Wire.TryParseClientAuth(auth, out Snet2ClientAuth? parsed));
        Assert.True(Snet2Wire.VerifyClientAuthSignature(auth, parsed));
        Assert.Equal(Snet2SessionReference.Compute("golden-token"), parsed.SessionReference);
        auth[130] ^= 1;
        Assert.True(Snet2Wire.TryParseClientAuth(auth, out parsed));
        Assert.False(Snet2Wire.VerifyClientAuthSignature(auth, parsed));
    }

    [Fact]
    public async Task Impersonator_CannotEvict_ButSameIdentityReplacesItsOwnSession()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient first = await srv.EnterAsync("alice", "Alice");
        Snet2UdpClient bob = await srv.EnterAsync("bob", "Bob", 5);

        (byte[] strangerSeed, _) = Snet2Ed25519.GenerateKeyPair();
        using (HttpResponseMessage res = await srv.Http.JoinAsync(new { playerId = "alice", playerName = "Alice" }, strangerSeed))
        {
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
            Assert.Contains("identity_mismatch", await res.Content.ReadAsStringAsync());
        }
        using (HttpResponseMessage res = await srv.Http.PostAsJsonAsync("/api/join", new { playerId = "alice", playerName = "Alice" }))
            Assert.Equal(HttpStatusCode.UpgradeRequired, res.StatusCode);

        await Collect(first, 50);
        await bob.SendTextAsync("CHAT:x|still here");
        Assert.Contains("CHAT:Bob|still here", await CollectText(first));

        byte[] newSessionSeed = SHA256.HashData("another launch"u8);
        Snet2UdpClient second = await srv.EnterAsync("alice", "Alice", 1, newSessionSeed);
        await Collect(first, 50);
        await bob.SendTextAsync("CHAT:x|after rejoin");
        Assert.Contains("CHAT:Bob|after rejoin", await CollectText(second));
        Assert.Empty(await CollectText(first, 0));
        Assert.Equal(2, srv.Relay.Snet2Transport!.ActiveSessionCount);
    }

    [Fact]
    public async Task JoinProof_CannotBeReplayedOrAltered()
    {
        await using var srv = new UdpTestServer();
        JsonObject signed = await JoinHelper.SignAsync(srv.Http, new { playerId = "alice", playerName = "Alice" });
        using HttpResponseMessage ok = await srv.Http.PostAsJsonAsync("/api/join", signed);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using HttpResponseMessage replay = await srv.Http.PostAsJsonAsync("/api/join", signed);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        JsonObject swapped = await JoinHelper.SignAsync(srv.Http, new { playerId = "alice", playerName = "Alice" });
        swapped["sessionPublicKeyHex"] = JoinHelper.Hex(Snet2Ed25519.GenerateKeyPair().PublicKey);
        using HttpResponseMessage altered = await srv.Http.PostAsJsonAsync("/api/join", swapped);
        Assert.Equal(HttpStatusCode.Unauthorized, altered.StatusCode);
    }

    [Fact]
    public async Task ResetIdentity_LetsThePlayerBindANewKey()
    {
        await using var srv = new UdpTestServer();
        await srv.JoinAsync("alice", "Alice");
        (byte[] newSeed, _) = Snet2Ed25519.GenerateKeyPair();
        Assert.True(ConsoleCommandProcessor.TryExecute("/resetkey alice", srv.Host, srv.Config));
        Assert.False(srv.Host.IsPlayerOnline("alice"));
        await srv.JoinAsync("alice", "Alice", newSeed);
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("ban")]
    [InlineData("ip")]
    public async Task RemovedPlayer_StopsSendingAndReceiving(string how)
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient alice = await srv.EnterAsync("alice", "Alice");
        string aliceIp = srv.Host.GetOnlineSessions().Single().Ip;
        string bobToken = srv.Host.RegisterInternalSession("bob", "Bob", Snet2Ed25519.GetPublicKey(JoinHelper.SessionSeedOf("bob")));
        Snet2UdpClient bob = srv.Client("bob", bobToken);
        Assert.True(await bob.ConnectAsync(TimeSpan.FromSeconds(3)));

        if (how == "kick") srv.Host.KickPlayer("alice");
        else if (how == "ban") srv.Host.BanPlayer("alice", "Alice", null, "test", null, includeIp: false);
        else
        {
            // Bob shares the loopback address: only check that Alice is removed by address.
            srv.Host.BanPlayer(null, null, aliceIp, "test", null, includeIp: true);
            Assert.False(srv.Relay.Snet2Transport!.TryGetSessionByPlayerId("alice", out _));
            return;
        }

        await Collect(alice, 100);
        await Collect(bob, 0);
        await alice.SendTextAsync("CHAT:x|can you hear me");
        await alice.SendTextAsync(Sync("alice", 3));
        await bob.SendTextAsync("CHAT:x|private now");
        Assert.DoesNotContain(await CollectText(bob), t => t.Contains("hear me") || t.StartsWith("SYNC:alice"));
        Assert.Empty(await CollectText(alice, 0));
        Assert.DoesNotContain(srv.Host.WorldSync.GetSnapshot().Entities, e => e.PlayerId == "alice");
        Assert.False(await alice.ConnectAsync(Refused), "the old session must not reopen");
    }

    /// <summary>Same literal as TestPeerLeft in ScarlettLauncher/native/ScarlettNet/selfcheck_sync.cpp.</summary>
    [Fact]
    public void PeerLeft_TextIsTheOneTheClientParses() =>
        Assert.Equal("PEERLEFT:cbf7c950d8ce4c18872e43f7d5ea8e5f", ScarlettUdpRelay.FormatPeerLeft("cbf7c950d8ce4c18872e43f7d5ea8e5f"));

    [Fact]
    public async Task RemovedPlayer_IsAnnouncedOnceToTheOthersByName()
    {
        await using var srv = new UdpTestServer();
        await srv.EnterAsync("alice", "Alice");
        Snet2UdpClient bob = await srv.EnterAsync("bob", "Bob", 1);
        await Collect(bob, 100);

        srv.Host.KickPlayer("alice");
        List<string> seen = await CollectText(bob, 500);
        Assert.Single(seen, t => t == "PEERLEFT:alice");
        Assert.Single(seen, t => t.StartsWith("EVENT:leave|", StringComparison.Ordinal));
        Assert.Contains("EVENT:leave|Alice", seen);

        srv.Host.KickPlayer("alice");
        Assert.DoesNotContain(await CollectText(bob), t => t.StartsWith("PEERLEFT:", StringComparison.Ordinal) || t.StartsWith("EVENT:leave", StringComparison.Ordinal));
    }

    /// <summary>Same tag and content as in ScarlettLauncher/native/ScarlettNet/selfcheck_wire.cpp.</summary>
    [Fact]
    public async Task Goodbye_RemovesThePlayerAtOnce_AndTheSameSessionCanComeBack()
    {
        await using var srv = new UdpTestServer();
        Snet2UdpClient alice = await srv.EnterAsync("alice", "Alice");
        Snet2UdpClient bob = await srv.EnterAsync("bob", "Bob", 1);
        await Collect(bob, 100);

        Assert.Equal(5, (int)Snet2Tag.Goodbye);
        for (int i = 0; i < 3; i++) await alice.SendAsync(new Snet2Tlv((byte)Snet2Tag.Goodbye, []));
        List<string> seen = await CollectText(bob, 500);
        Assert.Single(seen, t => t == "PEERLEFT:alice");
        Assert.Single(seen, t => t == "EVENT:leave|Alice");
        Assert.False(srv.Relay.Snet2Transport!.TryGetSessionByPlayerId("alice", out _));
        Assert.DoesNotContain(srv.Host.WorldSync.GetSnapshot().Entities, e => e.PlayerId == "alice");
        Assert.True(srv.Relay.Snet2Transport!.TryGetSessionByPlayerId("bob", out _));

        // The game was closed and opened again while the launcher was still on the server.
        Assert.True(await alice.ConnectAsync(TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task PlainText_IsOffByDefault_AndReachesNobody()
    {
        await using var srv = new UdpTestServer();
        Assert.False(new ServerConfig().AllowLegacyTextProtocol);
        Snet2UdpClient alice = await srv.EnterAsync("alice", "Alice");
        string aliceToken = srv.Host.GetOnlineSessions().Single().SessionToken;
        await Collect(alice, 100);

        using var raw = new UdpClient(0);
        foreach (string msg in new[] { "HELLO:" + aliceToken, "PING", "CHAT:Admin|hi", Sync("alice", 9), "EVENT:kill|a|b", "WORLD:{}", "anything at all" })
            await raw.SendAsync(Encoding.UTF8.GetBytes(msg), srv.RelayEndPoint);
        Assert.Empty(await Collect(alice));
        Assert.Equal(0, raw.Available);
    }

    [Fact]
    public async Task PlainText_WhenEnabled_StillNeedsASession_AndNeverAKeyBoundOne()
    {
        await using var srv = new UdpTestServer(c => c.AllowLegacyTextProtocol = true);
        Snet2UdpClient alice = await srv.EnterAsync("alice", "Alice");
        string keyBound = srv.Host.GetOnlineSessions().Single().SessionToken;
        await Collect(alice, 100);

        using var raw = new UdpClient(0);
        foreach (string msg in new[] { "HELLO:unknown", "HELLO:" + keyBound, "CHAT:Admin|hi", Sync("alice", 9) })
            await raw.SendAsync(Encoding.UTF8.GetBytes(msg), srv.RelayEndPoint);
        Assert.Empty(await Collect(alice));
        Assert.Equal(0, raw.Available);
    }
}
