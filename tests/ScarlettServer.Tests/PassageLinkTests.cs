using System.IO;
using System.Net;
using System.Security.Cryptography;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Passage;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Two ends of a passage with a line in between that takes its time, has a size and loses packets. The time is of the test.</summary>
public sealed class PassageLinkTests
{
    private sealed class Line(int seed, double loss, int delayMs, double bytesEachMs, int queueBytes)
    {
        private readonly Random _random = new(seed);
        private readonly PriorityQueue<(bool Up, byte[] Data), (long, long)> _way = new();
        private double _freeUp, _freeDown;
        private long _order;
        public long Now;
        public int Lost, Full;
        public double LongestQueueMs;
        public PassageLink Here = null!, There = null!;
        /// <summary>Who reads and writes, so that the time does not go on while they have something to do.</summary>
        public readonly List<(PassageStream Stream, Task Work)> Users = [];

        public void Put(bool up, ReadOnlyMemory<byte> data)
        {
            if (_random.NextDouble() < loss) { Lost++; return; }
            ref double free = ref up ? ref _freeUp : ref _freeDown;
            double wait = Math.Max(0, free - Now);
            if (wait * bytesEachMs > queueBytes) { Full++; return; }
            LongestQueueMs = Math.Max(LongestQueueMs, wait);
            free = Math.Max(free, Now) + data.Length / bytesEachMs;
            _way.Enqueue((up, data.ToArray()), ((long)free + delayMs + _random.Next(0, 3), _order++));
        }

        public void Step()
        {
            Now++;
            while (_way.TryPeek(out _, out var at) && at.Item1 <= Now)
            {
                (bool up, byte[] data) = _way.Dequeue();
                (up ? There : Here).Receive(data);
            }
            if (Now % 15 == 0) { Here.Tick(); There.Tick(); }
            Users.RemoveAll(u => u.Work.IsCompleted);
            foreach ((PassageStream s, Task work) in Users) SpinWait.SpinUntil(() => work.IsCompleted || s.Waits, 2000);
        }
    }

    private static (PassageKeys Mine, PassageKeys Theirs) Keys()
    {
        byte[] a = RandomNumberGenerator.GetBytes(32), b = RandomNumberGenerator.GetBytes(32), c = RandomNumberGenerator.GetBytes(12), d = RandomNumberGenerator.GetBytes(12);
        return (new(a, c, b, d), new(b, d, a, c));
    }

    private static Line Join(int seed, double loss, int delayMs, double bytesEachMs, int queueBytes = 200_000, int streams = 16)
    {
        var line = new Line(seed, loss, delayMs, bytesEachMs, queueBytes);
        (PassageKeys mine, PassageKeys theirs) = Keys();
        line.Here = new PassageLink(7, mine, isServer: false, d => line.Put(true, d), new(64, 2 << 20), () => line.Now);
        line.There = new PassageLink(7, theirs, isServer: true, d => line.Put(false, d), new(streams, 128 * 1024), () => line.Now);
        return line;
    }

    /// <summary>The server gives a file to each connection that asks with one byte, which says how many pieces of 1000 bytes.</summary>
    private static void Serve(Line line, Func<int, byte[]> file) =>
        line.There.Began += s => line.Users.Add((s, Task.Run(async () =>
        {
            var ask = new byte[4];
            int n = 0;
            while (n < 4) n += await s.ReadAsync(ask.AsMemory(n));
            await s.WriteAsync(file(BitConverter.ToInt32(ask)));
            s.End();
        })));

    private static Task<byte[]> Get(Line line, int what)
    {
        PassageStream s = line.Here.Begin();
        Task<byte[]> work = Get(s, what);
        line.Users.Add((s, work));
        return work;
    }

    private static async Task<byte[]> Get(PassageStream s, int what)
    {
        await s.WriteAsync(BitConverter.GetBytes(what));
        s.End();
        using var all = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (await s.ReadAsync(buffer) is > 0 and int n) all.Write(buffer, 0, n);
        return all.ToArray();
    }

    private static long Run(Line line, Task until, long mostMs)
    {
        for (long start = line.Now; line.Now - start < mostMs; )
        {
            if (until.IsCompleted) return line.Now - start;
            line.Step();
        }
        Assert.Fail($"not finished after {mostMs} ms: lost {line.Lost}, full {line.Full}, speed {line.There.Speed}, streams {line.Here.Streams}/{line.There.Streams}");
        return -1;
    }

    /// <summary>10 MB by lines of 96, 40 and 8 Mbit/s. What the other packets wait behind the download counts as much as what it takes: the game goes there.</summary>
    [Theory]
    [InlineData(0.0, 5, 12_000, 1.6)]
    [InlineData(0.0, 30, 5000, 2.2)]
    [InlineData(0.0, 90, 1000, 1.5)]
    [InlineData(0.01, 30, 5000, 2.5)]
    [InlineData(0.05, 50, 2500, 4.0)]
    public async Task TheSpeed_InSeveralLines(double loss, int delay, double bytesEachMs, double times)
    {
        Line line = Join(5, loss, delay, bytesEachMs, queueBytes: 2_000_000);
        Serve(line, n => FileOf(n, n * 1000));
        Task<byte[]> get = Get(line, 10_000);
        long took = Run(line, get, 200_000);
        Assert.Equal(10_000_000, (await get).Length);
        double alone = 10_400_000 / bytesEachMs;
        string what = $"{loss} {delay} {bytesEachMs}: {took} ms and {alone:0} alone, {took / alone:0.0} times; queue {line.LongestQueueMs:0} ms; again {line.There.PacketsAgain} of {line.There.PacketsSent}; rtt {line.There.RoundTripMs:0}";
        Assert.True(took < alone * times, what);
        Assert.True(line.LongestQueueMs < 110, what);
    }

    private static byte[] FileOf(int seed, int length) { var b = new byte[length]; new Random(seed).NextBytes(b); return b; }

    [Theory]
    [InlineData(1, 0.0, 20)]
    [InlineData(2, 0.02, 40)]
    [InlineData(3, 0.10, 100)]
    [InlineData(4, 0.25, 60)]
    public async Task WhatOneSideWrites_ArrivesWholeAndInOrder(int seed, double loss, int delay)
    {
        Line line = Join(seed, loss, delay, 4000);
        Serve(line, what => FileOf(what, what * 1000));
        Task<byte[]>[] gets = [Get(line, 900), Get(line, 1), Get(line, 300), Get(line, 0)];
        Run(line, Task.WhenAll(gets), 400_000);
        int[] sizes = [900, 1, 300, 0];
        for (int i = 0; i < gets.Length; i++) Assert.Equal(FileOf(sizes[i], sizes[i] * 1000), await gets[i]);
        for (int i = 0; i < 3000; i++) line.Step();
        Assert.Equal((0, 0), (line.Here.Streams, line.There.Streams));
        Assert.False(line.Here.Closed || line.There.Closed);
    }

    [Fact]
    public async Task ABigDownload_DoesNotMakeASmallAnswerWait()
    {
        Line line = Join(6, 0.01, 30, 1500);
        Serve(line, what => FileOf(what, what * 1000));
        Task<byte[]> big = Get(line, 8000);
        for (int i = 0; i < 1500; i++) line.Step();
        long took = Run(line, Get(line, 2), 20_000);
        Assert.False(big.IsCompleted);
        Assert.True(took < 800, $"{took} ms");
        Run(line, big, 120_000);
        Assert.Equal(8_000_000, (await big).Length);
    }

    [Fact]
    public void WhenNobodyReads_TheOtherSideStops()
    {
        Line line = Join(7, 0, 10, 10_000);
        PassageStream? begun = null;
        line.There.Began += s => begun = s;
        PassageStream mine = line.Here.Begin();
        Task write = mine.WriteAsync(new byte[3_000_000]).AsTask();
        for (int i = 0; i < 3000; i++) line.Step();
        Assert.False(write.IsCompleted);
        Assert.NotNull(begun);
        Assert.True(line.Here.PacketsSent < 400, $"{line.Here.PacketsSent} packets for 128 KiB");
        mine.Break();
        Assert.ThrowsAny<IOException>(() => write.GetAwaiter().GetResult());
    }

    [Fact]
    public async Task ThereIsALimitOfConnections_AndTheOnesThatAreLeftOutKnowIt()
    {
        Line line = Join(8, 0, 10, 10_000, streams: 2);
        line.There.Began += _ => { };
        PassageStream[] mine = [line.Here.Begin(), line.Here.Begin(), line.Here.Begin()];
        foreach (PassageStream s in mine) await s.WriteAsync(new byte[] { 1 });
        for (int i = 0; i < 200; i++) line.Step();
        await Assert.ThrowsAnyAsync<IOException>(async () => await mine[2].ReadAsync(new byte[1]));
        Assert.Equal(2, line.There.Streams);
    }

    [Fact]
    public void WhoIsSilent_IsLeft_AndWhoIsQuietIsNot()
    {
        Line line = Join(9, 0, 10, 10_000);
        for (int i = 0; i < 200_000; i++) line.Step();
        Assert.False(line.Here.Closed || line.There.Closed);
        line.There.Close();
        for (int i = 0; i < 60_000 && !line.Here.Closed; i++) line.Step();
        Assert.True(line.Here.Closed);
    }

    [Fact]
    public async Task APacketThatIsChanged_OrRepeated_DoesNothing()
    {
        (PassageKeys mine, PassageKeys theirs) = Keys();
        var sent = new List<byte[]>();
        using var here = new PassageLink(1, mine, false, d => sent.Add(d.ToArray()), new(4, 1 << 17), () => 0);
        using var there = new PassageLink(1, theirs, true, _ => { }, new(4, 1 << 17), () => 0);
        PassageStream? begun = null;
        there.Began += s => begun = s;
        await here.Begin().WriteAsync(new byte[] { 1, 2, 3 });
        for (int i = 0; i < sent[0].Length; i++)
        {
            byte[] bad = [.. sent[0]];
            bad[i] ^= 1;
            there.Receive(i is >= 4 and < 8 or < 4 ? bad.AsSpan(0, bad.Length - 1) : bad);
        }
        Assert.Null(begun);
        there.Receive(sent[0]);
        there.Receive(sent[0]);
        var got = new byte[10];
        Assert.Equal(3, await begun!.ReadAsync(got));
        Assert.Equal(new byte[] { 1, 2, 3 }, got[..3]);
    }

    [Fact]
    public void TheGreeting_ProvesTheServer_AndWhoDoesNotBringTheCookieCostsNothing()
    {
        (byte[] seed, byte[] pub) = Snet2Ed25519.GenerateKeyPair();
        using var mine = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        using var theirs = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] nonce = RandomNumberGenerator.GetBytes(16), secret = RandomNumberGenerator.GetBytes(32);
        var from = new IPEndPoint(IPAddress.Parse("203.0.113.9"), 5000);

        byte[] hello = PassageWire.BuildHello(nonce, mine, new byte[32]);
        Assert.True(PassageWire.IsRightHello(hello));
        byte[] asked = PassageWire.CookieFor(hello, from, secret, 1000)!;
        Assert.True(asked.Length < hello.Length / 10);
        Assert.True(PassageWire.TryReadCookie(asked, nonce, out byte[] cookie));
        hello = PassageWire.BuildHello(nonce, mine, cookie);
        Assert.Null(PassageWire.CookieFor(hello, from, secret, 31_000));
        Assert.NotNull(PassageWire.CookieFor(hello, from, secret, 91_000));
        Assert.NotNull(PassageWire.CookieFor(hello, new IPEndPoint(from.Address, 5001), secret, 1000));

        var opened = PassageWire.Accept(hello, 99, theirs, pub, m => Snet2Ed25519.Sign(seed, m))!.Value;
        bool Verify(byte[] k, byte[] m, byte[] s) => Snet2Ed25519.Verify(k, m, s);
        Assert.True(PassageWire.TryReadWelcome(opened.Welcome, hello, mine, Verify, out uint id, out string key, out PassageKeys? keys));
        Assert.Equal((99u, Convert.ToHexString(pub).ToLowerInvariant()), (id, key));
        Assert.Equal(opened.Keys.SendKey, keys.ReceiveKey);
        Assert.Equal(opened.Keys.ReceiveIv, keys.SendIv);
        foreach (int i in new[] { 21, 30, 95, 130 })
        {
            byte[] bad = [.. opened.Welcome];
            bad[i] ^= 1;
            Assert.False(PassageWire.TryReadWelcome(bad, hello, mine, Verify, out _, out _, out _));
        }
    }

    /// <summary>The same bytes are in PassageTests.cs of the launcher.</summary>
    [Fact]
    public void AnExample_TheSameInTheLauncher()
    {
        var keys = new PassageKeys(FileOf(1, 32), FileOf(2, 12), FileOf(3, 32), FileOf(4, 12));
        byte[] key = [.. Enumerable.Range(0, 32).Select(i => (byte)i)], iv = [.. Enumerable.Range(50, 12).Select(i => (byte)i)];
        keys = keys with { SendKey = key, SendIv = iv };
        byte[]? sent = null;
        using var link = new PassageLink(0x01020304, keys, false, d => sent = d.ToArray(), new(4, PassageStream.FirstWindow), () => 0);
        PassageStream s = link.Begin();
        _ = s.WriteAsync("hola"u8.ToArray()).AsTask();
        Assert.Equal("f5535404040302010000000000000000c45aefc0c53c81e36d07ea865be9ff9009df7abc4b1c61348eba384bfbad8ed9675697", Convert.ToHexString(sent!).ToLowerInvariant());
    }
}
