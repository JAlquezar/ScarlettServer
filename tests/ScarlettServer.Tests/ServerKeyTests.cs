using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>One key for each server, that the hub, the launcher and the game know, and a join that says for which server it is.</summary>
public sealed class ServerKeyTests
{
    private static readonly object Alice = new { playerId = "alice", playerName = "Alice" };

    private static async Task<string> CodeOf(HttpResponseMessage res) => JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()!;

    [Fact]
    public async Task TheGame_TheHubAndTheJoin_SeeTheSameKey_AlsoAfterARestart()
    {
        await using var srv = new UdpTestServer();
        async Task<string> SaidAsync()
        {
            string game = JoinHelper.Hex(srv.Relay.Snet2Transport!.ServerPublicKey.ToArray());
            SignedHeartbeatEnvelope notice = srv.Host.HubIntegration.BuildSignedHeartbeatPayload((await srv.Http.GetFromJsonAsync<ServerInfoPayload>("/api/info"))!);
            using JsonDocument ch = JsonDocument.Parse(await srv.Http.GetStringAsync("/api/join/challenge"));
            Assert.Equal([game, game, game], [notice.PublicKeyHex, notice.GameKeyHex, ch.RootElement.GetProperty("serverKeyHex").GetString()!]);
            return game;
        }
        string key = await SaidAsync();
        await srv.RestartAsync();
        Assert.Equal(key, await SaidAsync());
    }

    [Fact]
    public async Task AJoinForOneServer_IsNotGoodInAnother()
    {
        await using var one = new UdpTestServer();
        await using var other = new UdpTestServer();
        Assert.NotEqual(one.Host.HubIntegration.ServerPublicKeyHex, other.Host.HubIntegration.ServerPublicKeyHex);

        // Even with the challenge of the other one.
        using JsonDocument ch = JsonDocument.Parse(await other.Http.GetStringAsync("/api/join/challenge"));
        string challenge = ch.RootElement.GetProperty("challenge").GetString()!, key = one.Host.HubIntegration.ServerPublicKeyHex;
        byte[] identity = JoinHelper.IdentitySeedOf("alice");
        string identityHex = JoinHelper.Hex(Snet2Ed25519.GetPublicKey(identity)), sessionHex = JoinHelper.Hex(Snet2Ed25519.GetPublicKey(JoinHelper.SessionSeedOf("alice")));
        JsonObject Body(string? named) => new()
        {
            ["playerId"] = "alice", ["playerName"] = "Alice", ["publicKeyHex"] = identityHex, ["sessionPublicKeyHex"] = sessionHex, ["joinChallenge"] = challenge,
            ["identitySignatureHex"] = JoinHelper.Hex(Snet2Ed25519.Sign(identity, JoinProofService.BuildMessage("alice", identityHex, sessionHex, challenge, key))), ["serverKeyHex"] = named,
        };

        using HttpResponseMessage asItIs = await other.Http.PostAsJsonAsync("/api/join", Body(key));
        Assert.Equal((HttpStatusCode.Unauthorized, "other_server"), (asItIs.StatusCode, await CodeOf(asItIs)));
        foreach (string? changed in new[] { other.Host.HubIntegration.ServerPublicKeyHex, null, "" })
        {
            using HttpResponseMessage res = await other.Http.PostAsJsonAsync("/api/join", Body(changed));
            Assert.Equal((HttpStatusCode.Unauthorized, "identity_invalid"), (res.StatusCode, await CodeOf(res)));
        }
        Assert.False(other.Host.IsPlayerOnline("alice"));
        await one.JoinAsync("alice", "Alice");
    }

    [Fact]
    public async Task ALauncherFromBefore_GetsIn_WithALineInTheLog_UntilTheOwnerSaysNo()
    {
        await using var srv = new UdpTestServer();
        var log = new List<string>();
        srv.Host.Log += line => { lock (log) log.Add(line); };
        bool Said() { lock (log) return log.Any(l => l.Contains("/oldlaunchers")); }

        await srv.JoinAsync("bob", "Bob");
        Assert.False(Said());
        using HttpResponseMessage old = await srv.Http.PostAsJsonAsync("/api/join", await JoinHelper.SignAsync(srv.Http, Alice, namesServer: false));
        Assert.Equal(HttpStatusCode.OK, old.StatusCode);
        Assert.True(Said());
        using JsonDocument doc = JsonDocument.Parse(await old.Content.ReadAsStringAsync());
        Assert.True(await srv.Client("alice", doc.RootElement.GetProperty("sessionToken").GetString()!).ConnectAsync(TimeSpan.FromSeconds(3)));

        Assert.True(ConsoleCommandProcessor.TryExecute("/oldlaunchers off", srv.Host, srv.Config));
        using HttpResponseMessage no = await srv.Http.PostAsJsonAsync("/api/join", await JoinHelper.SignAsync(srv.Http, Alice, namesServer: false));
        Assert.Equal((HttpStatusCode.UpgradeRequired, "launcher_update_required"), (no.StatusCode, await CodeOf(no)));
        await srv.JoinAsync("bob", "Bob");
    }

    [Fact]
    public void AProfileInUse_GoesOnWithTheKeyThatItsPlayersKnow_AndANewOneHasItsOwn()
    {
        string dir = Directory.CreateTempSubdirectory("ss-key-").FullName;
        try
        {
            string Data(string name) => Directory.CreateDirectory(Path.Combine(dir, name, "data")).FullName;
            File.WriteAllBytes(Path.Combine(Data("program"), HubIntegrationService.KeyFile), new byte[32]);
            File.WriteAllBytes(Path.Combine(Data("used"), "server_identity.json"), new byte[32]);
            foreach (string name in new[] { "used", "new" }) HubIntegrationService.BringKey(Path.Combine(dir, "program"), Data(name));
            Assert.Equal(JoinHelper.Hex(Snet2Ed25519.GetPublicKey(new byte[32])), new HubIntegrationService(Data("used")).ServerPublicKeyHex);
            Assert.False(File.Exists(Path.Combine(Data("new"), HubIntegrationService.KeyFile)));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>The same words as SignedJoinTests in the launcher.</summary>
    [Fact]
    public void TheText_IsTheOneOfTheLauncher()
    {
        Assert.Equal("scarlett-join-v1\np1\naa\nbb\ncc", System.Text.Encoding.UTF8.GetString(JoinProofService.BuildMessage("p1", "AA", "BB", "cc")));
        Assert.Equal("scarlett-join-v2\np1\naa\nbb\ncc\ndd", System.Text.Encoding.UTF8.GetString(JoinProofService.BuildMessage("p1", "AA", "BB", "cc", "DD")));
    }
}
