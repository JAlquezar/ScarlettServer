using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Tests;

/// <summary>What the owner is told about the ports, and the question with which the hub tries the one of the game.</summary>
public sealed class PortVerdictTests
{
    private static RouterReport Router(RouterState state, string? outside = null) =>
        new(state, "detail", IPAddress.Parse("192.168.1.5"), IPAddress.Parse("192.168.1.1"), outside is null ? null : IPAddress.Parse(outside));

    private static OutsideView? Seen(string tcpUdp, string seenAs = "203.0.113.7", string why = "")
    {
        static bool? Of(char c) => c switch { '1' => true, '0' => false, _ => null };
        return tcpUdp.Length == 0 ? null : new(Of(tcpUdp[0]), Of(tcpUdp[1]), seenAs, why, DateTimeOffset.UtcNow);
    }

    [Theory]
    // The hub arrives: whatever the router says, it is all right.
    [InlineData(RouterState.Open, "203.0.113.7", "11", "", PortVerdictKind.Good)]
    [InlineData(RouterState.NoRouter, null, "11", "", PortVerdictKind.Good)]
    [InlineData(RouterState.Off, null, "11", "", PortVerdictKind.Good)]
    [InlineData(RouterState.Open, "192.168.0.2", "11", "", PortVerdictKind.Good)]
    // Nobody has tried it.
    [InlineData(RouterState.Looking, null, "", "", PortVerdictKind.Looking)]
    [InlineData(RouterState.Open, "203.0.113.7", "", "", PortVerdictKind.Untested)]
    [InlineData(RouterState.Off, null, "", "", PortVerdictKind.Untested)]
    [InlineData(RouterState.NoRouter, null, "", "", PortVerdictKind.NotOpened)]
    [InlineData(RouterState.Refused, "203.0.113.7", "", "", PortVerdictKind.NotOpened)]
    // What the router says is enough.
    [InlineData(RouterState.Open, "100.70.1.1", "", "", PortVerdictKind.Provider)]
    [InlineData(RouterState.Refused, "100.70.1.1", "00", "", PortVerdictKind.Provider)]
    [InlineData(RouterState.Open, "192.168.0.2", "00", "", PortVerdictKind.DoubleRouter)]
    [InlineData(RouterState.Taken, "203.0.113.7", "00", "", PortVerdictKind.Taken)]
    // The router let them in and they do not arrive: it is this PC.
    [InlineData(RouterState.Open, "203.0.113.7", "00", "", PortVerdictKind.Firewall)]
    [InlineData(RouterState.Open, "203.0.113.7", "10", "", PortVerdictKind.Firewall)]
    [InlineData(RouterState.NotNeeded, "203.0.113.7", "10", "", PortVerdictKind.Firewall)]
    [InlineData(RouterState.NoRouter, null, "10", "", PortVerdictKind.RouterClosed)]
    [InlineData(RouterState.Refused, "203.0.113.7", "00", "", PortVerdictKind.RouterClosed)]
    [InlineData(RouterState.Off, null, "00", "", PortVerdictKind.RouterClosed)]
    // It goes out by another way.
    [InlineData(RouterState.Open, "198.51.100.1", "00", "", PortVerdictKind.OtherWay)]
    [InlineData(RouterState.Open, "203.0.113.7", "0-", OutsideWhy.OtherAddress, PortVerdictKind.OtherWay)]
    [InlineData(RouterState.Open, "203.0.113.7", "1-", OutsideWhy.OtherAddress, PortVerdictKind.ByOtherAddress)]
    // What the hub could not see is not said to be closed.
    [InlineData(RouterState.Open, "203.0.113.7", "--", OutsideWhy.SameHouse, PortVerdictKind.SameHouse)]
    [InlineData(RouterState.Off, null, "--", OutsideWhy.SameHouse, PortVerdictKind.SameHouse)]
    [InlineData(RouterState.Open, "203.0.113.7", "11", OutsideWhy.Inside, PortVerdictKind.SameHouse)]
    [InlineData(RouterState.Open, "203.0.113.7", "--", OutsideWhy.NoIpv4, PortVerdictKind.OnlyIpv6)]
    [InlineData(RouterState.NoRouter, null, "11", OutsideWhy.Inside, PortVerdictKind.NotOpened)]
    [InlineData(RouterState.NoRouter, null, "0-", OutsideWhy.AnotherServer, PortVerdictKind.AnotherServer)]
    public void EachCase_HasItsVerdict(RouterState state, string? outside, string seen, string why, PortVerdictKind kind) =>
        Assert.Equal(kind, PortVerdict.Of(Router(state, outside), Seen(seen, why: why), onlyHere: false, 27020, 27019).Kind);

    [Fact]
    public void WhenWindowsDoesNotLetItListen_ThatIsFirst()
    {
        Assert.Equal(PortVerdictKind.OnlyHere, PortVerdict.Of(Router(RouterState.Open, "203.0.113.7"), Seen("01"), onlyHere: true, 27020, 27019).Kind);
        Assert.Equal(PortVerdictKind.OnlyHere, PortVerdict.Of(Router(RouterState.Looking), null, onlyHere: true, 27020, 27019).Kind);
    }

    /// <summary>Entering by the port of the game, the other one may be closed, in Windows or in the router, and nobody is asked to open it.</summary>
    [Theory]
    [InlineData("01", true, PortVerdictKind.Good, "UDP 27019")]
    [InlineData("01", false, PortVerdictKind.Good, "UDP 27019")]
    [InlineData("11", false, PortVerdictKind.Good, "TCP 27020, UDP 27019")]
    [InlineData("10", false, PortVerdictKind.Firewall, "UDP 27019")]
    [InlineData("00", true, PortVerdictKind.Firewall, "UDP 27019")]
    public void WithOnePort_OnlyTheOneOfTheGameCounts(string outside, bool onlyHere, PortVerdictKind kind, string ports)
    {
        PortVerdict v = PortVerdict.Of(Router(RouterState.Open, "203.0.113.7"), Seen(outside), onlyHere, 27020, 27019, onePort: true);
        Assert.Equal((kind, ports), (v.Kind, v.Ports));
        Assert.Equal(PortVerdictKind.Untested, PortVerdict.Of(Router(RouterState.Open, "203.0.113.7"), null, onlyHere, 27020, 27019, onePort: true).Kind);
    }

    [Theory]
    [InlineData("00", "TCP 27020, UDP 27019")]
    [InlineData("10", "UDP 27019")]
    [InlineData("01", "TCP 27020")]
    public void OnlyThePortThatFails_IsNamed(string seen, string ports) =>
        Assert.Equal(ports, PortVerdict.Of(Router(RouterState.Open, "203.0.113.7"), Seen(seen), onlyHere: false, 27020, 27019).Ports);

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("pt")]
    public void EachVerdict_HasItsWords_AndNeverTheAddressOfTheOwner(string language)
    {
        string file = Path.Combine(OfficialScript.Repo, "locales", language + ".json");
        using JsonDocument pack = JsonDocument.Parse(File.ReadAllText(file));
        foreach (PortVerdictKind kind in Enum.GetValues<PortVerdictKind>())
            foreach (string end in new[] { "", ".do" })
            {
                string text = pack.RootElement.GetProperty("strings").GetProperty($"str.ports.{kind.ToString().ToLowerInvariant()}{end}").GetString()!;
                Assert.DoesNotContain("{5}", text);
                _ = string.Format(text, "a", "b", "c", "d", "e");
            }
        string said = PortVerdict.Of(Router(RouterState.Open, "203.0.113.7"), Seen("00"), onlyHere: false, 27020, 27019) is var v ? v.Title + v.Advice : "";
        Assert.DoesNotContain("203.0.113.7", said);
    }

    // The hub has the same example in its tests (UdpProbeTests).
    private static readonly byte[] Key = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
    private static readonly byte[] Nonce = [.. Enumerable.Range(0xA0, 16).Select(i => (byte)i)];
    private const string Question = "f5535001a0a1a2a3a4a5a6a7a8a9aaabacadaeafeae93a216d9e8f75b96bb9e972117326";
    private const string Answer = "f5535002a0a1a2a3a4a5a6a7a8a9aaabacadaeaf4b49f71aee84fb7820ace63655357555";

    [Fact]
    public void TheQuestionAndTheAnswer_AreTheOnesOfTheHub()
    {
        Assert.Equal(Question, Convert.ToHexString(UdpProbe.Ask(Key, Nonce)).ToLowerInvariant());
        Assert.Equal(Answer, Convert.ToHexString(UdpProbe.AnswerTo(UdpProbe.Ask(Key, Nonce), Key)!).ToLowerInvariant());
        Assert.True(UdpProbe.IsAnswer(Convert.FromHexString(Answer), Key, Nonce));
    }

    [Fact]
    public void WhoDoesNotHaveTheKey_GetsNothing()
    {
        byte[] right = UdpProbe.Ask(Key, Nonce);
        Assert.Null(UdpProbe.AnswerTo(right, Nonce.Concat(Nonce).ToArray()));
        Assert.Null(UdpProbe.AnswerTo(right[..^1], Key));
        Assert.Null(UdpProbe.AnswerTo([.. right, 0], Key));
        Assert.Null(UdpProbe.AnswerTo(Convert.FromHexString(Answer), Key));
        for (int i = 0; i < right.Length; i++)
        {
            byte[] changed = [.. right];
            changed[i] ^= 1;
            Assert.Null(UdpProbe.AnswerTo(changed, Key));
        }
        Assert.False(UdpProbe.IsAnswer(Convert.FromHexString(Answer), Key, Key.AsSpan(0, 16)));
        Assert.False(UdpProbe.IsAnswer(right, Key, Nonce));
    }

    [Fact]
    public async Task ThePortOfTheGame_AnswersTheHub_AndNobodyElse()
    {
        await using var server = new UdpTestServer();
        using var hub = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        async Task<byte[]?> AskAsync(byte[] what)
        {
            await hub.SendAsync(what, server.RelayEndPoint);
            using var limit = new CancellationTokenSource(600);
            try { return (await hub.ReceiveAsync(limit.Token)).Buffer; }
            catch (OperationCanceledException) { return null; }
        }

        byte[]? answer = await AskAsync(UdpProbe.Ask(server.Relay.ProbeKey, Nonce));
        Assert.True(answer is not null && UdpProbe.IsAnswer(answer, server.Relay.ProbeKey, Nonce));
        Assert.Null(await AskAsync(UdpProbe.Ask(Key, Nonce)));

        // And a flood of right ones gets a few answers.
        for (int i = 0; i < 200; i++) await hub.SendAsync(UdpProbe.Ask(server.Relay.ProbeKey, Nonce), server.RelayEndPoint);
        await Task.Delay(300);
        Assert.InRange(server.Relay.ProbesAnswered, 2, 41);
    }
}
