using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Meet;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Passage;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Entering with a code a server that has no port open.</summary>
public sealed class InviteTests
{
    /// <summary>The same example is in the tests of the hub and of the launcher.</summary>
    [Fact]
    public void TheCode_ComesFromTheKey_AndAMistakeIsNoticed()
    {
        string Key = new('7', 64);
        string code = InviteCode.Of(Key);
        Assert.Equal("K2YB-RHVP-ECR9", code);
        Assert.Equal(code, InviteCode.Clean(" k2yb rhvp ecr9 "));
        Assert.Equal(code, InviteCode.Clean("K2YBRHVPECR9"));
        Assert.Equal("", InviteCode.Clean("K2YB-RHVP-ECR8"));
        Assert.Equal("", InviteCode.Clean("K2BY-RHVP-ECR9"));
        Assert.Equal("", InviteCode.Of("7777"));
        Assert.Equal(InviteCode.Of(new string('a', 64)), InviteCode.Clean(InviteCode.Of(new string('a', 64)).Replace('0', 'o').Replace('1', 'l')));
    }

    /// <summary>The answer of RFC 5769, 2.2: 192.0.2.1, port 32853.</summary>
    [Fact]
    public void TheAnswerOfStun_IsRead()
    {
        byte[] d = Convert.FromHexString("0101003c2112a442b7e7a701bc34d686fa87dfae" + "8022000b7465737420766563746f7220" + "002000080001a147e112a643" + "000800142b91f599fd9e90c38c7489f92af9ba53f06be7d7" + "80280004c07d4c96");
        Assert.True(Stun.TryRead(d, out IPEndPoint? seen));
        Assert.Equal("192.0.2.1:32853", seen.ToString());
        for (int i = 0; i < d.Length; i++) Stun.TryRead(d.AsSpan(0, i), out _);
        d[5] = 0;
        Assert.False(Stun.TryRead(d, out _));
    }

    /// <summary>A router: each one behind it goes out by another port, and only who was written to before may write in.</summary>
    private sealed class Router : IDisposable
    {
        private readonly Socket _outside = Open(), _inside = Open();
        private readonly HashSet<string> _written = [];
        private readonly CancellationTokenSource _stop = new();
        private readonly IPEndPoint _behind;
        public int Refused;

        private static Socket Open() { var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); if (OperatingSystem.IsWindows()) s.IOControl((IOControlCode)(-1744830452), new byte[4], null); s.Bind(new IPEndPoint(IPAddress.Loopback, 0)); return s; }

        public Router(IPEndPoint behind)
        {
            _behind = behind;
            _ = Task.Run(async () =>
            {
                var b = new byte[2048];
                while (!_stop.IsCancellationRequested)
                {
                    SocketReceiveFromResult r;
                    try { r = await _outside.ReceiveFromAsync(b.AsMemory(), SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), _stop.Token); } catch (Exception) { return; }
                    bool may; lock (_written) may = _written.Contains(r.RemoteEndPoint.ToString()!);
                    if (may) _inside.SendTo(b.AsSpan(0, r.ReceivedBytes), SocketFlags.None, _behind); else Interlocked.Increment(ref Refused);
                }
            });
        }

        public IPEndPoint Seen => (IPEndPoint)_outside.LocalEndPoint!;
        /// <summary>What is behind writes to somebody of outside.</summary>
        public void Out(IPEndPoint to, ReadOnlySpan<byte> d) { lock (_written) _written.Add(to.ToString()); _outside.SendTo(d, SocketFlags.None, to); }
        public void Dispose() { _stop.Cancel(); _outside.Dispose(); _inside.Dispose(); }
    }

    /// <summary>A hub with one notice each time, as the real one answers.</summary>
    private sealed class Hub : HttpMessageHandler
    {
        public readonly ConcurrentQueue<JsonElement> Notices = new();
        public readonly SemaphoreSlim Came = new(0);
        public string[] Who = [];
        public HttpStatusCode Status = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken ct)
        {
            Notices.Enqueue(JsonDocument.Parse(await ask.Content!.ReadAsStringAsync(ct)).RootElement);
            if (Status != HttpStatusCode.OK) return new HttpResponseMessage(Status);
            bool came = await Came.WaitAsync(300, ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { ok = true, seenAs = "", knocks = came ? new[] { Who } : [] }), Encoding.UTF8, "application/json") };
        }
    }

    private static InviteKeeper Keeper(UdpTestServer server, Hub hub, Func<string, IPEndPoint?> outside, Action<IPEndPoint> openTo, IPAddress? six = null) => new(new InviteSide
    {
        ServerKeyHex = server.Host.HubIntegration.ServerPublicKeyHex, Sign = server.Host.HubIntegration.Sign, Name = () => "Casa", Hub = _ => Task.FromResult("http://hub.test"), Http = new HttpClient(hub),
        Port = server.Config.RelayPort, Inside = () => [IPAddress.Parse("192.168.7.7")], AskOutside = (s, _) => Task.FromResult(outside(s)), OpenTo = openTo, Stun = ["one:1", "two:2"], Six = () => six,
    });

    private static async Task<JsonElement> NoticeAsync(Hub hub)
    {
        for (int i = 0; i < 200; i++) { if (hub.Notices.TryDequeue(out JsonElement n)) return n; await Task.Delay(10); }
        throw new TimeoutException();
    }

    [Fact]
    public async Task APlayer_EntersByTheRouterThatIsClosed_OnlyWhenTheServerKnowsThatTheyCome()
    {
        await using var server = new UdpTestServer();
        // All that the server writes goes by its router, so what it opens for one is not for another.
        using var router = new Router(new IPEndPoint(IPAddress.Loopback, server.Config.RelayPort));
        using var port = new PassagePort((k, m, s) => Snet2Ed25519.Verify(k, m, s));
        var hub = new Hub { Who = [$"127.0.0.1:{port.LocalPort}"] };
        using InviteKeeper keeper = Keeper(server, hub, _ => router.Seen, to => router.Out(to, PassageWire.Opener));

        JsonElement notice = await NoticeAsync(hub);
        string[] addresses = [.. notice.GetProperty("addresses").EnumerateArray().Select(a => a.GetString()!)];
        Assert.Equal([router.Seen.ToString(), $"127.0.0.1:{server.Config.RelayPort}", $"192.168.7.7:{server.Config.RelayPort}"], addresses);
        string said = $"meet-v1|{server.Host.HubIntegration.ServerPublicKeyHex}|Casa|{string.Join(',', addresses)}|{notice.GetProperty("timestampMs").GetInt64()}";
        Assert.True(Snet2Ed25519.Verify(server.Host.HubIntegration.ServerPublicKey32, Encoding.UTF8.GetBytes(said), Convert.FromHexString(notice.GetProperty("signatureHex").GetString()!)));

        Assert.False(await port.OpenAsync(() => [router.Seen], _ => true, TimeSpan.FromMilliseconds(600)));
        Assert.True(router.Refused > 0);

        hub.Came.Release();
        for (int i = 0; i < 200 && keeper.Came == 0; i++) await Task.Delay(10);
        int before = router.Refused;
        // The router of this test only brings in: the answers of the server go out by its own port, that the player also accepts.
        for (int i = 0; i < 20; i++) { port.Send(router.Seen, PassageWire.Opener); await Task.Delay(20); }
        Assert.InRange(router.Refused - before, 0, 19);
        before = router.Refused;
        port.Send(router.Seen, PassageWire.Opener);
        await Task.Delay(100);
        Assert.Equal(before, router.Refused);
        Assert.Equal(InviteState.Ready, keeper.State);
    }

    [Fact]
    public async Task WithIpv6_ItsAddressIsToldToo_AndWhoComesByItIsWrittenTo()
    {
        await using var server = new UdpTestServer();
        var opened = new ConcurrentQueue<IPEndPoint>();
        var hub = new Hub { Who = ["[2a01:db8:7::1]:5000", "[2002:cb00:7105::1]:5000", "[2a01:db8:7::1]:80"] };
        IPAddress six = IPAddress.Parse("2a01:db8:1:2::4");
        using InviteKeeper keeper = Keeper(server, hub, _ => null, opened.Enqueue, six);
        string[] addresses = [.. (await NoticeAsync(hub)).GetProperty("addresses").EnumerateArray().Select(a => a.GetString()!)];
        Assert.Equal([$"[2a01:db8:1:2::4]:{server.Config.RelayPort}", $"192.168.7.7:{server.Config.RelayPort}"], addresses);
        hub.Came.Release();
        for (int i = 0; i < 200 && opened.IsEmpty; i++) await Task.Delay(10);
        Assert.All(opened, e => Assert.Equal("[2a01:db8:7::1]:5000", e.ToString()));
        Assert.NotEmpty(opened);
    }

    [Fact]
    public async Task ARouterThatGivesAnotherPortToEachOne_IsNoticed()
    {
        await using var server = new UdpTestServer();
        var hub = new Hub();
        using InviteKeeper keeper = Keeper(server, hub, s => new IPEndPoint(IPAddress.Parse("203.0.113.5"), s == "one:1" ? 40001 : 40002), _ => { });
        await NoticeAsync(hub);
        Assert.True(keeper.OtherPortForEach);
    }

    [Fact]
    public async Task AnotherServerWithTheSameKey_AndAHubThatDoesNotAnswer_AreTold()
    {
        await using var server = new UdpTestServer();
        var states = new ConcurrentQueue<InviteState>();
        using InviteKeeper one = Keeper(server, new Hub { Status = HttpStatusCode.Conflict }, _ => null, _ => { });
        one.Changed += states.Enqueue;
        for (int i = 0; i < 200 && one.State != InviteState.NotAlone; i++) await Task.Delay(10);
        Assert.Equal(InviteState.NotAlone, one.State);
        Assert.Null(one.Outside);
    }

    /// <summary>A test that does not say so does not use the network, and the code is known all the same.</summary>
    [Fact]
    public async Task TheOrder_ShowsIt()
    {
        await using var server = new UdpTestServer();
        Assert.Equal(InviteCode.Of(server.Host.HubIntegration.ServerPublicKeyHex), server.Host.InviteText);
        Assert.Equal(InviteState.Off, server.Host.InviteState);
        Assert.True(Services.ConsoleCommandProcessor.TryExecute("/invite off", server.Host, server.Config));
        Assert.Equal("", server.Host.InviteText);
        Assert.True(Services.ConsoleCommandProcessor.TryExecute("/invite on", server.Host, server.Config));
        Assert.NotEqual("", server.Host.InviteText);
    }
}
