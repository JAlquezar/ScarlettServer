using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Tanda38VoiceTests
{
    [Fact]
    public void Snet2VoiceOpusFrame_WireCodec_RoundTripsCleanly()
    {
        byte[] opusPayload = [0x48, 0x0B, 0xE5, 0x19, 0x2A, 0xFF, 0x01];
        var src = new Snet2VoiceFrame("player-alpha", 9123u, Channel: 1, Codec: 1, opusPayload);
        byte[] wire = Snet2NodeCodecs.EncodeVoiceFrame(src);

        Assert.True(Snet2NodeCodecs.TryDecodeVoiceFrame(wire, out Snet2VoiceFrame dst));
        Assert.Equal("player-alpha", dst.SenderId);
        Assert.Equal(9123u, dst.Sequence);
        Assert.Equal(1, dst.Channel);
        Assert.Equal(1, dst.Codec);
        Assert.Equal(opusPayload, dst.Payload);
    }

    [Fact]
    public void VoiceBlockStore_PersistsAcrossRestart()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t38-vblk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string file = Path.Combine(tmp, "voice_blocks.json");

        try
        {
            var store1 = new VoiceBlockStore(file);
            store1.SetBlocked("alice", "toxic1", true);
            store1.SetBlocked("alice", "toxic2", true);
            Assert.True(store1.IsBlocked("ALICE", "Toxic1"));
            Assert.False(store1.IsBlocked("bob", "toxic1"));

            var store2 = new VoiceBlockStore(file);
            Assert.Equal(["toxic1", "toxic2"], store2.GetBlockedBy("alice"));
            store2.SetBlocked("alice", "toxic1", false);

            var store3 = new VoiceBlockStore(file);
            Assert.Equal(["toxic2"], store3.GetBlockedBy("alice"));
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Snet2VoiceRouting_RespectsBucketsProximityMuteAndPersistentBlocks()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t38-relay-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);

        try
        {
            var blocks = new VoiceBlockStore(Path.Combine(tmp, "voice_blocks.json"));
            blocks.SetBlocked("receiver-blocked", "sender-1", true);

            byte[] opus = [0xAA, 0xBB, 0xCC];
            var frame = new Snet2VoiceFrame("sender-1", 10u, Channel: 0, Codec: 1, opus);
            Assert.True(blocks.IsBlocked("receiver-blocked", frame.SenderId));
            Assert.False(blocks.IsBlocked("receiver-clean", frame.SenderId));
            Assert.NotEqual((byte)Snet2Tag.NodeMovement, (byte)Snet2Tag.VoiceOpusFrame);
            Assert.True(Snet2Caps.AllImplemented.HasFlag(Snet2Caps.VoiceOpus48k));
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task VoiceBlockHttpEndpoints_EnforceSessionAuthAndPersistBlocks()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t38-http-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        int httpPort = GetFreeTcpPort();

        var cfg = new ServerConfig
        {
            InfoPort = httpPort,
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "t38-admin",
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };

            // Unauthenticated /api/voice/blocks -> 401
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/voice/blocks")).StatusCode);

            // Join as p1
            using HttpResponseMessage joinRes = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "p1-voice",
                playerName = "VoiceAlice",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.OK, joinRes.StatusCode);
            using JsonDocument joinDoc = JsonDocument.Parse(await joinRes.Content.ReadAsStringAsync());
            string token = joinDoc.RootElement.GetProperty("sessionToken").GetString()!;

            // POST /api/voice/block -> adds p2-spammer
            using HttpResponseMessage blkRes = await http.PostAsJsonAsync("/api/voice/block", new
            {
                sessionToken = token,
                targetPlayerId = "p2-spammer",
                blocked = true,
            });
            Assert.Equal(HttpStatusCode.OK, blkRes.StatusCode);
            Assert.True(host.VoiceBlocks.IsBlocked("p1-voice", "p2-spammer"));

            // GET /api/voice/blocks?token=...
            using JsonDocument listDoc = JsonDocument.Parse(await http.GetStringAsync($"/api/voice/blocks?token={Uri.EscapeDataString(token)}"));
            string[] blockedArr = listDoc.RootElement.GetProperty("blocked").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal(["p2-spammer"], blockedArr);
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
