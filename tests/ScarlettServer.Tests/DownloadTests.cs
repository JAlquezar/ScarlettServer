using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Downloads;

namespace ScarlettServer.Tests;

/// <summary>A cut download goes on from where it was, and the downloads leave room for the game.</summary>
public sealed class DownloadTests
{
    private const string Tag = "\"abc\"";

    [Theory]
    [InlineData(null, null, 0, 100, false)]
    [InlineData("bytes=40-", null, 40, 60, true)]
    [InlineData("bytes=40-", Tag, 40, 60, true)]
    [InlineData("bytes=40-", "\"old\"", 0, 100, false)]  // it is another file now: what the client has is no use
    [InlineData("bytes=40-", "W/\"abc\"", 0, 100, false)]
    [InlineData("bytes=10-19", null, 10, 10, true)]
    [InlineData("bytes=90-500", null, 90, 10, true)]
    [InlineData("bytes=-30", null, 70, 30, true)]
    [InlineData("bytes=-500", null, 0, 100, true)]
    [InlineData("bytes=0-0", null, 0, 1, true)]
    [InlineData("bytes=0-1,5-6", null, 0, 100, false)]
    [InlineData("bytes=9-3", null, 0, 100, false)]
    [InlineData("bytes=-", null, 0, 100, false)]
    [InlineData("bytes=+4-", null, 0, 100, false)]
    [InlineData("lines=4-", null, 0, 100, false)]
    [InlineData("bytes=99999999999999999999-", null, 0, 100, false)]
    public void ThePieceThatIsAskedFor(string? range, string? ifRange, long from, long length, bool part) =>
        Assert.Equal(new ByteRange(from, length, part), ByteRange.Of(range, ifRange, Tag, 100));

    [Theory]
    [InlineData("bytes=100-", 100)]
    [InlineData("bytes=-0", 100)]
    [InlineData("bytes=0-", 0)]
    public void APieceThatTheFileDoesNotHave_IsToldApart(string range, long size) => Assert.False(ByteRange.Of(range, null, Tag, size).IsValid);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(50);
        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.UtcTicks;
    }

    /// <summary>How long it takes some clients to get that many bytes each, when each one waits its turn.</summary>
    private static double SecondsFor(DownloadPacer pacer, Clock clock, int clients, int bytes)
    {
        DateTimeOffset started = clock.Now;
        IPAddress[] who = [.. Enumerable.Range(1, clients).Select(i => new IPAddress([10, 0, 0, (byte)i]))];
        int[] left = [.. who.Select(_ => bytes)];
        DateTimeOffset[] free = [.. who.Select(_ => clock.Now)];
        while (left.Any(l => l > 0))
        {
            int next = Enumerable.Range(0, clients).Where(i => left[i] > 0).MinBy(i => free[i]);
            if (free[next] > clock.Now) clock.Now = free[next];
            free[next] = clock.Now + pacer.Take(who[next], 32768);
            left[next] -= 32768;
        }
        return (free.Max() - started).TotalSeconds;
    }

    [Fact]
    public void EachOneHasItsLimit_AndAllTogetherAnother()
    {
        var clock = new Clock();
        var pacer = new DownloadPacer(() => new DownloadLimits(Total: 4_000_000, Each: 1_000_000), clock);
        Assert.InRange(SecondsFor(pacer, clock, clients: 1, 10_000_000), 9.5, 10.5);
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.InRange(SecondsFor(pacer, clock, clients: 4, 10_000_000), 9.5, 10.6);
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.InRange(SecondsFor(pacer, clock, clients: 8, 10_000_000), 19, 21);
    }

    [Fact]
    public void WithoutLimit_NobodyWaits_AndItIsReadAgainForEachPiece()
    {
        var clock = new Clock();
        var limits = new DownloadLimits(0, 0);
        var pacer = new DownloadPacer(() => limits, clock);
        for (int i = 0; i < 1000; i++) Assert.Equal(TimeSpan.Zero, pacer.Take(IPAddress.Loopback, 1 << 20));
        limits = new DownloadLimits(0, 1_000_000);
        pacer.Take(IPAddress.Loopback, 1 << 20);
        Assert.InRange(pacer.Take(IPAddress.Loopback, 1 << 20).TotalSeconds, 1.5, 2.2);
    }

    [Fact]
    public void WhilePeoplePlay_ThereIsLess()
    {
        var config = new ServerConfig();
        DownloadLimits loading = DownloadLimits.Of(config, somebodyPlays: false), playing = DownloadLimits.Of(config, somebodyPlays: true);
        Assert.Equal(new DownloadLimits(25_000_000, 10_000_000), loading);
        Assert.Equal(new DownloadLimits(6_250_000, 2_500_000), playing);
        config.DownloadTotalMbps = 0;
        Assert.Equal(0, DownloadLimits.Of(config, somebodyPlays: true).Total);
    }

    private static async Task<(UdpTestServer Server, byte[] Data, string File)> WithFileAsync(int size, Action<ServerConfig>? configure = null)
    {
        var server = new UdpTestServer(configure);
        await Task.Yield();
        byte[] data = RandomNumberGenerator.GetBytes(size);
        string file = Path.Combine(server.Host.ModsDirectory, "big.bin");
        File.WriteAllBytes(file, data);
        return (server, data, file);
    }

    private static async Task<HttpResponseMessage> AskAsync(UdpTestServer server, long? from = null, string? tag = null)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, "/api/mods/download/big.bin");
        if (from is not null) ask.Headers.Range = new RangeHeaderValue(from, null);
        if (tag is not null) ask.Headers.IfRange = new RangeConditionHeaderValue(new EntityTagHeaderValue(tag));
        return await server.Http.SendAsync(ask);
    }

    [Fact]
    public async Task ACutDownload_GoesOn_AndAChangedFileStartsAgain()
    {
        (UdpTestServer server, byte[] data, string file) = await WithFileAsync(200_000);
        await using UdpTestServer _ = server;

        using HttpResponseMessage whole = await AskAsync(server);
        string sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), tag = whole.Headers.ETag!.Tag;
        Assert.Equal((HttpStatusCode.OK, $"\"{sha}\"", "bytes"), (whole.StatusCode, tag, whole.Headers.AcceptRanges.Single()));
        Assert.Equal(data, await whole.Content.ReadAsByteArrayAsync());

        using HttpResponseMessage rest = await AskAsync(server, 150_000, tag);
        Assert.Equal(HttpStatusCode.PartialContent, rest.StatusCode);
        Assert.Equal(new ContentRangeHeaderValue(150_000, 199_999, 200_000), rest.Content.Headers.ContentRange);
        Assert.Equal(data[150_000..], await rest.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, (await AskAsync(server, 200_000)).StatusCode);

        byte[] other = RandomNumberGenerator.GetBytes(180_000);
        File.WriteAllBytes(file, other);
        using HttpResponseMessage again = await AskAsync(server, 150_000, tag);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(other, await again.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task TheLimit_IsKept_AndThisSamePcHasNone()
    {
        (UdpTestServer server, byte[] data, string _) = await WithFileAsync(200_000, c => (c.DownloadClientMbps, c.DownloadTotalMbps) = (1, 0));
        await using UdpTestServer __ = server;
        long started = Environment.TickCount64;
        Assert.Equal(data, await (await AskAsync(server)).Content.ReadAsByteArrayAsync());
        Assert.InRange(Environment.TickCount64 - started, 0, 900);

        server.Host.LimitThisComputer = true;
        started = Environment.TickCount64;
        Assert.Equal(data, await (await AskAsync(server)).Content.ReadAsByteArrayAsync());
        Assert.InRange(Environment.TickCount64 - started, 1000, 6000);  // 1.6 s at 1 Mbps, and a quarter of a second goes at once
    }

    [Fact]
    public async Task WhoLeavesInTheMiddle_IsNotAnError()
    {
        (UdpTestServer server, byte[] _, string _) = await WithFileAsync(8_000_000, c => (c.DownloadClientMbps, c.DownloadTotalMbps) = (8, 0));
        await using UdpTestServer __ = server;
        server.Host.LimitThisComputer = true;
        using (var http = new HttpClient { BaseAddress = server.Http.BaseAddress })
        {
            using HttpResponseMessage r = await http.GetAsync("/api/mods/download/big.bin", HttpCompletionOption.ResponseHeadersRead);
            await using Stream s = await r.Content.ReadAsStreamAsync();
            await s.ReadExactlyAsync(new byte[100_000]);
        }
        for (int i = 0; i < 200 && server.Host.DownloadStatus.Contains("now=1"); i++) await Task.Delay(25);
        Assert.Contains("now=0", server.Host.DownloadStatus);
        Assert.DoesNotContain(server.Host.Logs.GetRecentEntries(100), l => l.Level == "ERROR");
    }

    [Fact]
    public async Task TheOrder_ChangesTheLimits()
    {
        await using var server = new UdpTestServer();
        void Order(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, server.Host, server.Config));
        (int, int) Now() => (server.Config.DownloadTotalMbps, server.Config.DownloadClientMbps);
        Order("/downloads 50");
        Assert.Equal((50, 50), Now());
        Order("/downloads 90 12");
        Assert.Equal((90, 12), Now());
        Order("/downloads off");
        Assert.Equal((0, 0), Now());
        Assert.Contains("no limit", server.Host.DownloadStatus);
        Order("/downloads 30");
        Assert.Equal((30, 30), Now());
        Order("/downloads fast");
        Assert.Equal((30, 30), Now());
        Order("/downloads on");
        Assert.Equal((200, 80), Now());
    }
}
