using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Tanda40HubClientTests
{
    [Fact]
    public void SignedHeartbeatPayload_ProducesValidEd25519Signature()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t40-hb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            var hub = new HubIntegrationService(tmp);
            var info = new ServerInfoPayload(
                "srv-40",
                "Vice Hub Test",
                "Desc",
                "MOTD",
                "EU",
                ["rp"],
                "203.0.113.40",
                27019,
                27020,
                3,
                32,
                false,
                "public",
                "1.0.2.1",
                120,
                "snet2",
                false,
                0,
                [],
                0);

            SignedHeartbeatEnvelope env = hub.BuildSignedHeartbeatPayload(info, timestampOverride: 1700000100);
            Assert.Equal(hub.ServerPublicKeyHex, env.PublicKeyHex);
            byte[] msg = HubIntegrationService.BuildHeartbeatSigningMessage(
                env.Id, env.Name, env.Host, env.InfoPort, env.RelayPort, env.HeartbeatTimestampUtc);
            byte[] sig = Convert.FromHexString(env.HeartbeatSignatureHex);
            Assert.True(Snet2Ed25519.Verify(hub.ServerPublicKey32, msg, sig));

            // Reloading from disk keeps the exact same server Ed25519 keypair
            var hub2 = new HubIntegrationService(tmp);
            Assert.Equal(hub.ServerPublicKeyHex, hub2.ServerPublicKeyHex);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task LanDiscoveryResponder_RepliesToDiscoverProbe()
    {
        int probePort = GetFreeUdpPort();
        using var responder = new LanDiscoveryResponder();
        bool started = responder.Start(probePort, () => new ServerInfoPayload(
            "srv-lan", "Local Couch Co-op", "LAN", "Welcome", "LAN", [], "192.168.1.50", 27019, 27020, 2, 16, false, "private", "1.0.2.1", 10, "snet2", false, 0, [], 0));
        Assert.True(started);

        using var client = new UdpClient();
        client.Client.ReceiveTimeout = 2000;
        byte[] probe = Encoding.UTF8.GetBytes(LanDiscoveryResponder.ProbeToken);
        await client.SendAsync(probe, probe.Length, new IPEndPoint(IPAddress.Loopback, probePort));

        UdpReceiveResult rx = await client.ReceiveAsync();
        string reply = Encoding.UTF8.GetString(rx.Buffer);
        Assert.StartsWith(LanDiscoveryResponder.ReplyPrefix, reply);

        using JsonDocument doc = JsonDocument.Parse(reply[LanDiscoveryResponder.ReplyPrefix.Length..]);
        Assert.Equal("srv-lan", doc.RootElement.GetProperty("id").GetString());
        Assert.Equal("Local Couch Co-op", doc.RootElement.GetProperty("name").GetString());
        Assert.Equal(27020, doc.RootElement.GetProperty("infoPort").GetInt32());
    }

    [Fact]
    public async Task Join_EnforcesOptInGlobalBanlistAndHubAttestation()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t40-join-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        int httpPort = GetFreeTcpPort();

        (byte[] hubSeed, byte[] hubPub) = Snet2Ed25519.GenerateKeyPair();
        string hubPubHex = Convert.ToHexString(hubPub).ToLowerInvariant();
        (_, byte[] playerPub) = Snet2Ed25519.GenerateKeyPair();
        string playerPubHex = Convert.ToHexString(playerPub).ToLowerInvariant();

        var cfg = new ServerConfig
        {
            InfoPort = httpPort,
            RelayPort = GetFreeUdpPort(),
            EnableMasterDirectory = false,
            EnableLanDiscovery = false,
            AutoBackupEnabled = false,
            UseGlobalBanlist = true,
            RequireHubVerifiedIdentity = true,
            HubPublicKeyHex = hubPubHex,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            host.HubIntegration.SeedGlobalBansForTest(
            [
                new GlobalBanCacheEntry("banned-global-1", "", "Confirmed cheater", "HubAdmin", null),
            ]);

            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };

            // 1. Global ban rejected with 403
            HttpResponseMessage bannedRes = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "banned-global-1",
                playerName = "Griefer",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.Forbidden, bannedRes.StatusCode);

            // 2. Missing Hub attestation rejected with 403
            HttpResponseMessage unverifiedRes = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "clean-player-40",
                playerName = "CleanJason",
                publicKeyHex = playerPubHex,
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.Forbidden, unverifiedRes.StatusCode);

            // 3. Valid Hub-signed attestation passes with 200
            long issued = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            byte[] attestMsg = Encoding.UTF8.GetBytes($"attest-v1|clean-player-40|CleanJason|{playerPubHex}|{issued}");
            string attestSigHex = Convert.ToHexString(Snet2Ed25519.Sign(hubSeed, attestMsg)).ToLowerInvariant();

            HttpResponseMessage verifiedRes = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "clean-player-40",
                playerName = "CleanJason",
                publicKeyHex = playerPubHex,
                hubAttestationIssuedUtc = issued,
                hubAttestationSignatureHex = attestSigHex,
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.OK, verifiedRes.StatusCode);
        }
        finally
        {
            host.Stop();
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    private static int GetFreeTcpPort()
    {
        using var sock = new TcpListener(IPAddress.Loopback, 0);
        sock.Start();
        return ((IPEndPoint)sock.LocalEndpoint).Port;
    }

    private static int GetFreeUdpPort()
    {
        using var sock = new UdpClient(0);
        return ((IPEndPoint)sock.Client.LocalEndPoint!).Port;
    }
}
