using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The resources ask the internet and this same server. The rest of the network of the owner, only what is in the list.</summary>
public sealed class WebGateTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.8.9.1")]
    [InlineData("0.0.0.0")]
    [InlineData("10.1.2.3")]
    [InlineData("100.64.0.1")]
    [InlineData("100.100.100.200")]
    [InlineData("169.254.169.254")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("192.0.0.192")]
    [InlineData("168.63.129.16")]
    [InlineData("198.18.0.1")]
    [InlineData("224.0.0.251")]
    [InlineData("239.1.1.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fec0::1")]
    [InlineData("fc00::1")]
    [InlineData("fd00:ec2::254")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:0:10.0.0.1")]
    [InlineData("::127.0.0.1")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("64:ff9b:1::1")]
    [InlineData("2002:7f00:1::1")]
    [InlineData("2002:c0a8:101::1")]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2")]
    [InlineData("2001:db8::1")]
    public void Inside(string address) => Assert.True(WebGate.IsInside(IPAddress.Parse(address)));

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("9.255.255.255")]
    [InlineData("11.0.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("172.15.0.1")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("223.255.255.254")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9b::808:808")]
    [InlineData("2002:808:808::1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2a00:1450:4003:80f::200e")]
    public void Outside(string address) => Assert.False(WebGate.IsInside(IPAddress.Parse(address)));

    [Theory]
    [InlineData("nas.lan", "nas.lan", "10.0.0.9", 80, true)]
    [InlineData("nas.lan", "NAS.lan", "10.0.0.9", 9000, true)]
    [InlineData("nas.lan:8080", "nas.lan", "10.0.0.9", 80, false)]
    [InlineData("nas.lan", "other.lan", "10.0.0.9", 80, false)]
    [InlineData("10.0.0.9", "nas.lan", "10.0.0.9", 80, true)]
    [InlineData("10.0.0.9:81", "10.0.0.9", "10.0.0.9", 80, false)]
    [InlineData("10.0.0.0/8", "x", "10.200.0.1", 80, true)]
    [InlineData("10.0.0.0/8:443", "x", "10.200.0.1", 80, false)]
    [InlineData("192.168.1.77/25", "x", "192.168.1.100", 80, true)]
    [InlineData("192.168.1.77/25", "x", "192.168.1.200", 80, false)]
    [InlineData("10.0.0.0/8", "x", "::ffff:10.0.0.1", 80, true)]
    [InlineData("[fd00::1]:80", "x", "fd00::1", 80, true)]
    [InlineData("[fd00::1]:80", "x", "fd00::1", 81, false)]
    [InlineData("fd00::/8", "x", "fd12::1", 80, true)]
    [InlineData("10.0.0.0/8", "x", "fd12::1", 80, false)]
    [InlineData("*", "x", "127.0.0.1", 80, true)]
    public void APlace_CoversWhatItSays(string place, string host, string address, int port, bool covers) =>
        Assert.Equal(covers, WebPlace.Read(place)!.Covers(host, IPAddress.Parse(address), port));

    [Theory]
    [InlineData("http://nas.lan")]
    [InlineData("nas.lan:0")]
    [InlineData("nas.lan:port")]
    [InlineData("10.0.0.0/33")]
    [InlineData("10.0.0.0/x")]
    [InlineData("[::1]80")]
    [InlineData("a b")]
    [InlineData("")]
    public void ThisIsNotAPlace(string text) => Assert.Null(WebPlace.Read(text));

    /// <summary>A site of the owner that the players do not see. It counts who comes.</summary>
    private sealed class Site : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private int _came;
        public int Port { get; }
        public int Came => Volatile.Read(ref _came);

        public Site(string answer)
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    TcpClient one;
                    try { one = await _listener.AcceptTcpClientAsync(); }
                    catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { return; }
                    Interlocked.Increment(ref _came);
                    using (one)
                    {
                        NetworkStream stream = one.GetStream();
                        _ = await stream.ReadAsync(new byte[4096]);
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(answer));
                    }
                }
            });
        }

        public void Dispose() => _listener.Stop();
    }

    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private void Forget() { lock (_log) _log.Clear(); }
    private async Task Say(string text)
    {
        for (int i = 0; i < 400 && !Said(text); i++) await Task.Delay(15);
        lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join("\n", _log)}");
    }

    [Fact]
    public async Task AResource_OnlyReachesTheInsideThatTheOwnerAllows()
    {
        using var site = new Site("HTTP/1.1 200 OK\r\nContent-Length: 6\r\nConnection: close\r\n\r\ninside");
        await using UdpTestServer srv = new(null, host =>
        {
            host.Log += line => { lock (_log) _log.Add(line); };
            string dir = Directory.CreateDirectory(Path.Combine(host.Resources.DirectoryPath, "site")).FullName;
            File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(dir, "s.lua"), $$"""
                SetHttpHandler(function(req, res) res.writeHead(302, { Location = 'http://localhost:{{site.Port}}/' }) res.send('') end)
                RegisterCommand('call', function(_, a) local status, body, _, problem = PerformHttpRequestAwait(a[1]) print('web', status, body, problem) end)
                """);
        });
        string path = Path.Combine(srv.Host.BaseDirectory, "server-config.json"), toIt = $"localhost:{site.Port}", own = $"http://localhost:{srv.Config.InfoPort}/site/";
        void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path), line);
        await Say("[script:site] started");

        int told = 0;
        foreach (string url in new[] { $"http://{toIt}/", $"http://127.0.0.1:{site.Port}/", $"http://[::ffff:127.0.0.1]:{site.Port}/", own })
        {
            Forget();
            Do($"/call \"{url}\"");
            await Say("is inside the network of the server, and its owner did not allow it: /web allow ");
            await Say("web\t0\tnil\t");
            if (Said($"If you trust it: /web allow {toIt}")) told++;
        }
        Assert.Equal(0, site.Came);
        Assert.Equal(1, told);  // in the console, once for each place

        Do($"/web allow {toIt}");
        await Say($"the resources may ask: {toIt}");
        Assert.Equal(toIt, ServerConfigStore.Load(path).WebAllow);
        Do($"/call \"http://{toIt}/\"");
        await Say("web\t200\tinside");
        Forget();
        Do($"/call \"{own}\"");  // also when this server sends it there
        await Say("web\t200\tinside");

        Forget();
        Do($"/web forget {toIt}");
        int before = site.Came;
        Do($"/call \"http://{toIt}/\"");
        await Say("web\t0\tnil\t");
        Assert.Equal(before, site.Came);
        Do("/web allow http://x");
        await Say("Usage: /web allow");
        Assert.Equal("", srv.Config.WebAllow);
    }
}
