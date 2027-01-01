using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Whoever is out, or does not get in, is told why with a word that the launcher says in the language of the player.</summary>
public sealed class SessionEndTests
{
    private static async Task<JsonElement> PollAsync(UdpTestServer srv, string token)
    {
        using HttpResponseMessage res = await srv.Http.GetAsync($"/api/commands/poll?token={token}&consumer=launcher");
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
    }

    private static string Text(JsonElement e, string name) => e.GetProperty(name).GetString()!;

    [Fact]
    public async Task EachWayOfLeaving_HasItsWord()
    {
        await using var srv = new UdpTestServer();
        string kicked = await srv.JoinAsync("a", "Ana"), asked = await srv.JoinAsync("b", "Bea"), banned = await srv.JoinAsync("c", "Carla"), reset = await srv.JoinAsync("d", "Dora"), twice = await srv.JoinAsync("e", "Eva");

        srv.Host.KickPlayer("a");
        srv.Host.KickPlayer("b", "Driving on the pavement");
        srv.Host.BanPlayer("c", "Carla", null, "Cheats", null, includeIp: false);
        srv.Host.ResetPlayerIdentity("d");
        await srv.JoinAsync("e", "Eva");  // from another PC

        JsonElement e = await PollAsync(srv, kicked);
        Assert.Equal(("kicked", "", true), (Text(e, "code"), Text(e, "said"), e.GetProperty("kicked").GetBoolean()));
        Assert.NotEqual("", Text(e, "reason"));  // what the launchers from before show
        e = await PollAsync(srv, asked);
        Assert.Equal(("kicked", "Driving on the pavement"), (Text(e, "code"), Text(e, "said")));
        e = await PollAsync(srv, banned);
        Assert.Equal("banned", Text(e, "code"));
        Assert.Contains("Cheats", Text(e, "said"));
        Assert.Equal("identity_reset", Text(await PollAsync(srv, reset), "code"));
        e = await PollAsync(srv, twice);
        Assert.Equal(("elsewhere", false), (Text(e, "code"), e.GetProperty("kicked").GetBoolean()));
        Assert.Equal("unknown", Text(await PollAsync(srv, "of-another-run"), "code"));
    }

    /// <summary>The ping of the list of the launcher (GamePortPing.cs there) is this same datagram.</summary>
    [Fact]
    public async Task TheGamePort_TellsItsVersionToWhoeverAsks()
    {
        await using var srv = new UdpTestServer();
        using var launcher = new UdpClient();
        launcher.Connect(IPAddress.Loopback, srv.Config.RelayPort);
        byte[] nonce = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];
        await launcher.SendAsync((byte[])[(byte)'S', (byte)'2', 1, 3, 1, 0, 0xFF, 0xFF, .. nonce, 4, .. "ping"u8]);
        byte[] answer = (await launcher.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5))).Buffer;
        Assert.Equal(54, answer.Length);
        Assert.Equal((byte[])[(byte)'S', (byte)'2', 2, 3, (byte)Snet2Wire.CurrentProtocol, 0, .. nonce], answer[..22]);
        Assert.Equal(0, srv.Relay.Snet2Transport!.ActiveSessionCount);
    }

    [Fact]
    public async Task EachWayOfNotEntering_HasItsWord()
    {
        await using var srv = new UdpTestServer(c =>
        {
            (c.PasswordSalt, c.PasswordHash) = PasswordHasher.CreateHash("open");
            (c.MaxPlayers, c.EnableQueue) = (1, false);
        });
        async Task<(HttpStatusCode, string)> Try(string id, string password)
        {
            using HttpResponseMessage res = await srv.Http.JoinAsync(new { playerId = id, playerName = id, password });
            JsonElement e = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
            return (res.StatusCode, e.TryGetProperty("code", out JsonElement c) ? c.GetString()! : "");
        }
        Assert.Equal((HttpStatusCode.Unauthorized, "wrong_password"), await Try("a", "no"));
        Assert.Equal((HttpStatusCode.OK, ""), await Try("a", "open"));
        Assert.Equal((HttpStatusCode.Forbidden, "server_full"), await Try("b", "open"));
        srv.Host.BanPlayer("z", "Z", null, "Cheats", null, includeIp: false);
        Assert.Equal((HttpStatusCode.Forbidden, "banned"), await Try("z", "open"));
        srv.Config.EnableWhitelist = true;
        srv.Host.UpdateConfig(srv.Config);
        Assert.Equal((HttpStatusCode.Forbidden, "not_whitelisted"), await Try("w", "open"));
    }
}
