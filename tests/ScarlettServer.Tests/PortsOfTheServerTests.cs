using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Tests;

/// <summary>/ports in a whole server, with a router and a hub of these tests.</summary>
public sealed class PortsOfTheServerTests
{
    /// <summary>A hub that answers what each test says, and keeps what it was asked.</summary>
    private sealed class FakeHub : IDisposable
    {
        private readonly HttpListener _http = new();
        public string Url { get; } = $"http://127.0.0.1:{UdpTestServer.FreePort(tcp: true)}";
        public ConcurrentQueue<(string Path, string Body)> Asked { get; } = new();
        public string Answer { get; set; } = "{}";
        public string? LastPass { get; private set; }

        public FakeHub()
        {
            _http.Prefixes.Add(Url + "/");
            _http.Start();
            _ = ServeAsync();
        }

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    HttpListenerContext c = await _http.GetContextAsync();
                    LastPass = c.Request.Headers["X-Scarlett-Hosted"];
                    Asked.Enqueue((c.Request.Url!.AbsolutePath, await new StreamReader(c.Request.InputStream).ReadToEndAsync()));
                    await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(Answer));
                    c.Response.Close();
                }
            }
            catch (Exception ex) when (ex is ObjectDisposedException or HttpListenerException) { /* closed */ }
        }

        public void Dispose() => _http.Close();
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (int i = 0; i < 400 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    private static UdpTestServer Server(FakeRouter router, FakeHub hub) => new(c =>
    {
        (c.MasterServerUrl, c.Visibility, c.UseGlobalBanlist) = (hub.Url, "public", false);
        c.PublicHost = "";
    }, host => host.Ports.Ways = () => [router.Way]);

    private static bool Said(UdpTestServer server, string key) => server.Host.Logs.GetRecentEntries(200).Any(l => l.Message.Contains(Start(key), StringComparison.Ordinal));
    private static string Start(string key) => I18n.T(key).Split('{')[0];

    [Fact]
    public async Task ThePorts_OpenAlone_AndTheOrderTakesThemAway()
    {
        using var router = new FakeRouter();
        using var hub = new FakeHub();
        await using UdpTestServer server = Server(router, hub);

        await UntilAsync(() => server.Host.Ports.Report.State == RouterState.Open);
        Assert.Contains($"UDP {server.Config.RelayPort}", router.Entries.Keys);
        Assert.Contains($"TCP {server.Config.InfoPort}", router.Entries.Keys);

        Assert.True(ConsoleCommandProcessor.TryExecute("/ports off", server.Host, server.Config));
        await UntilAsync(() => router.Entries.IsEmpty);
        Assert.False(server.Config.OpenPorts);

        Assert.True(ConsoleCommandProcessor.TryExecute("/ports on", server.Host, server.Config));
        await UntilAsync(() => router.Entries.Count == 2);
        Assert.True(ConsoleCommandProcessor.TryExecute("/ports maybe", server.Host, server.Config));
        Assert.True(server.Config.OpenPorts);

        server.Host.Stop();
        await server.Host.Ports.CloseAsync();
        Assert.Empty(router.Entries);
    }

    [Fact]
    public async Task WhatTheHubSees_ComesWithTheNotice()
    {
        using var router = new FakeRouter();
        using var hub = new FakeHub { Answer = "{\"ok\":true,\"verifiedReachable\":false}" };
        await using UdpTestServer server = Server(router, hub);
        await UntilAsync(() => server.Host.Ports.Report.State == RouterState.Open);

        // A hub from before says nothing of the ports.
        await server.Host.SendHeartbeatOnceAsync(CancellationToken.None);
        Assert.Null(server.Host.PortVerdict.Outside);
        using (JsonDocument notice = JsonDocument.Parse(hub.Asked.Last(a => a.Path == "/api/heartbeat").Body))
            Assert.Equal(Convert.ToHexString(server.Relay.ProbeKey).ToLowerInvariant(), notice.RootElement.GetProperty("udpProbeKeyHex").GetString());

        hub.Answer = "{\"ok\":true,\"verifiedReachable\":false,\"httpReachable\":true,\"udpReachable\":false,\"seenAs\":\"203.0.113.7\",\"note\":\"\",\"portsCheckedSecondsAgo\":0}";
        await server.Host.SendHeartbeatOnceAsync(CancellationToken.None);
        Assert.Equal((PortVerdictKind.Firewall, $"UDP {server.Config.RelayPort}"), (server.Host.PortVerdict.Kind, server.Host.PortVerdict.Ports));
        Assert.True(Said(server, "str.ports.firewall"));

        // What it saw before the router opened them is old.
        hub.Answer = hub.Answer.Replace("\"portsCheckedSecondsAgo\":0", "\"portsCheckedSecondsAgo\":600").Replace("false", "true");
        await server.Host.SendHeartbeatOnceAsync(CancellationToken.None);
        Assert.Equal(PortVerdictKind.Firewall, server.Host.PortVerdict.Kind);

        hub.Answer = hub.Answer.Replace(":600", ":0");
        await server.Host.SendHeartbeatOnceAsync(CancellationToken.None);
        Assert.Equal(PortVerdictKind.Good, server.Host.PortVerdict.Kind);
    }

    /// <summary>All the servers of a hosting come from one address: the hub knows each one by what its node signed.</summary>
    [Fact]
    public async Task AServerOfAHosting_SendsItsPass_AndTheOthersNone()
    {
        using var hub = new FakeHub { Answer = "{\"ok\":true,\"verifiedReachable\":true}" };
        var mode = new Services.Hosting.HostedMode { Hub = hub.Url, Pass = "play.test|28001|c2lnbmVk" };
        await using (UdpTestServer hosted = new(c => (c.Visibility, c.UseGlobalBanlist, c.MasterServerUrl) = ("public", false, hub.Url), host => host.Hosted = mode))
        {
            await hosted.Host.SendHeartbeatOnceAsync(CancellationToken.None);
            Assert.Equal(mode.Pass, hub.LastPass);
            Assert.True(hosted.Host.MasterHeartbeatVerified);
        }
        await using UdpTestServer own = new(c => (c.Visibility, c.UseGlobalBanlist, c.MasterServerUrl) = ("public", false, hub.Url));
        await own.Host.SendHeartbeatOnceAsync(CancellationToken.None);
        Assert.Null(hub.LastPass);
    }

    [Fact]
    public async Task PortsCheck_IsSigned_AndTellsTheVerdict()
    {
        using var router = new FakeRouter();
        using var hub = new FakeHub { Answer = "{\"ok\":false,\"httpReachable\":true,\"latencyMs\":4,\"testedHost\":\"203.0.113.7\",\"infoPort\":1,\"relayPort\":2,\"serverName\":\"F1\",\"message\":\"\",\"udpReachable\":false,\"seenAs\":\"203.0.113.7\",\"note\":\"\"}" };
        await using UdpTestServer server = Server(router, hub);
        await UntilAsync(() => server.Host.Ports.Report.State == RouterState.Open);

        Assert.True(ConsoleCommandProcessor.TryExecute("/ports check", server.Host, server.Config));
        await UntilAsync(() => Said(server, "str.ports.firewall"));

        PortCheckAsk ask = JsonSerializer.Deserialize<PortCheckAsk>(hub.Asked.Last(a => a.Path == "/api/v1/tools/check-ports").Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(server.Config.ServerId, ask.Id);
        byte[] signed = Encoding.UTF8.GetBytes($"ports-v1|{ask.Id}||{server.Config.InfoPort}|{server.Config.RelayPort}|{ask.UdpProbeKeyHex}|{ask.TimestampUtc}");
        Assert.True(Snet2Ed25519.Verify(Convert.FromHexString(ask.PublicKeyHex), signed, Convert.FromHexString(ask.SignatureHex)));
    }

    [Fact]
    public async Task WithoutHub_TheOrderSaysIt()
    {
        using var router = new FakeRouter();
        using var hub = new FakeHub { Answer = "not json" };
        await using UdpTestServer server = Server(router, hub);
        Assert.True(ConsoleCommandProcessor.TryExecute("/ports check", server.Host, server.Config));
        await UntilAsync(() => Said(server, "str.ports.nohub"));
    }
}
