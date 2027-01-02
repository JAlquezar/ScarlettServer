using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Passage;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The whole server, asked only by the port of the game.</summary>
public sealed class PassageHostTests
{
    private static PassagePort NewPort() => new((k, m, s) => Snet2Ed25519.Verify(k, m, s));

    private static IPEndPoint GameOf(UdpTestServer server) => new(IPAddress.Loopback, server.Config.RelayPort);

    internal static async Task<PassagePort> CallAsync(UdpTestServer server)
    {
        PassagePort port = NewPort();
        Assert.True(await port.OpenAsync(() => [GameOf(server)], k => k == server.Host.HubIntegration.ServerPublicKeyHex, TimeSpan.FromSeconds(5)));
        return port;
    }

    /// <summary>As the launcher does it, but each connection begins in the passage and not in the network.</summary>
    internal static HttpClient Web(PassagePort port)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, ct) =>
            {
                using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                listener.Listen(1);
                var here = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await here.ConnectAsync(listener.LocalEndPoint!, ct);
                Task carried = PassageBridge.RunAsync(await listener.AcceptAsync(ct), port.Link!.Begin());
                Assert.False(carried.IsFaulted);
                return new NetworkStream(here, ownsSocket: true);
            },
        };
        return new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5/"), Timeout = TimeSpan.FromSeconds(30) };
    }

    [Fact]
    public async Task TheWebOfTheServer_IsReachedByThePortOfTheGame()
    {
        await using var server = new UdpTestServer();
        byte[] data = RandomNumberGenerator.GetBytes(6_000_000);
        File.WriteAllBytes(Path.Combine(server.Host.ModsDirectory, "big.bin"), data);
        using PassagePort port = await CallAsync(server);
        using HttpClient web = Web(port);

        using JsonDocument info = JsonDocument.Parse(await web.GetStringAsync("/api/info"));
        Assert.Equal(server.Config.ServerName, info.RootElement.GetProperty("name").GetString());
        byte[][] got = await Task.WhenAll(web.GetByteArrayAsync("/api/mods/download/big.bin"), web.GetByteArrayAsync("/api/mods/download/big.bin"));
        Assert.All(got, g => Assert.Equal(data, g));
        Assert.Equal(1, server.Host.UdpRelay!.Passage!.Links);
        Assert.Contains("opened=1", server.Host.OnePortStatus);
    }

    /// <summary>The same port by IPv6: the web by the passage, and the game beside it.</summary>
    [Fact]
    public async Task ByIpv6_ItIsTheSameServer()
    {
        if (!Socket.OSSupportsIPv6) return;
        await using var server = new UdpTestServer();
        Assert.True(server.Host.UdpRelay!.HasSix);
        var at = new IPEndPoint(IPAddress.IPv6Loopback, server.Config.RelayPort);
        using PassagePort port = NewPort();
        Assert.True(await port.OpenAsync(() => [at], k => k == server.Host.HubIntegration.ServerPublicKeyHex, TimeSpan.FromSeconds(5)));
        Assert.Equal(at, port.Remote);
        using HttpClient web = Web(port);
        using JsonDocument info = JsonDocument.Parse(await web.GetStringAsync("/api/info"));
        Assert.Equal(server.Config.ServerName, info.RootElement.GetProperty("name").GetString());

        // What the game says first, by the same port as the passage.
        var answered = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        port.Other += (from, d) => { if (from.Equals(at)) answered.TrySetResult(d.ToArray()); };
        byte[] hello = [0x53, 0x32, 1, 3, 3, 0, 3, 0, .. RandomNumberGenerator.GetBytes(16), 4, .. "ping"u8];
        port.Send(at, hello);
        byte[] answer = await answered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, answer[2]);
        Assert.Equal(hello[8..24], answer[6..22]);
    }

    /// <summary>Somebody who tries passwords is stopped by their address, and not together with everybody who comes by the passage.</summary>
    [Fact]
    public async Task TheServer_KnowsWhoItIs()
    {
        await using var server = new UdpTestServer();
        using PassagePort port = await CallAsync(server);
        PassageStream s = port.Link!.Begin();
        await s.WriteAsync(Encoding.ASCII.GetBytes("GET /api/info HTTP/1.1\r\nHost: localhost\r\n\r\n"));
        Assert.True(await s.ReadAsync(new byte[10]) > 0);
        // The connection of the server with itself is known while it lasts, with the port of the player.
        IPEndPoint?[] known = [.. Enumerable.Range(1024, 64511).Select(p => server.Host.UdpRelay!.Passage!.WhoIs(new IPEndPoint(IPAddress.Loopback, p))).Where(w => w is not null)];
        Assert.Equal(port.LocalPort, Assert.Single(known)!.Port);
        Assert.Null(server.Host.UdpRelay!.Passage!.WhoIs(new IPEndPoint(IPAddress.Parse("198.51.100.4"), known[0]!.Port)));
        s.Break();
    }

    [Fact]
    public async Task AnotherServerInItsPlace_IsNotOpened()
    {
        await using var server = new UdpTestServer();
        using PassagePort port = NewPort();
        Assert.False(await port.OpenAsync(() => [GameOf(server)], k => k == new string('a', 64), TimeSpan.FromMilliseconds(700)));
        Assert.Null(port.Link);
        Assert.Equal(server.Host.HubIntegration.ServerPublicKeyHex, port.OtherKeyHex);
    }

    [Fact]
    public async Task TheOrder_ClosesIt_AndOpensItAgain()
    {
        await using var server = new UdpTestServer();
        using PassagePort port = await CallAsync(server);
        Assert.True(ConsoleCommandProcessor.TryExecute("/oneport off", server.Host, server.Config));
        for (int i = 0; i < 100 && port.Link is not null; i++) await Task.Delay(20);
        Assert.Null(port.Link);
        Assert.False(await port.OpenAsync(() => [GameOf(server)], _ => true, TimeSpan.FromMilliseconds(600)));
        Assert.True(ConsoleCommandProcessor.TryExecute("/oneport on", server.Host, server.Config));
        Assert.True(await port.OpenAsync(() => [GameOf(server)], _ => true, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task OneAddress_CannotTakeThemAll_AndTheGameGoesOnByTheSamePort()
    {
        await using var server = new UdpTestServer();
        var ports = new List<PassagePort>();
        try
        {
            int opened = 0;
            for (int i = 0; i < PassageHost.MostOfOneAddress + 2; i++)
            {
                ports.Add(NewPort());
                if (await ports[^1].OpenAsync(() => [GameOf(server)], _ => true, TimeSpan.FromMilliseconds(900))) opened++;
            }
            Assert.Equal(PassageHost.MostOfOneAddress, opened);
            // What is not of the passage arrives as it came, and the answer comes back to the same port.
            byte[]? answer = null;
            ports[0].Other += (_, d) => answer = d.ToArray();
            ports[0].Send(GameOf(server), Snet2Wire.BuildClientHello(Snet2Wire.MinSupportedProtocol, Snet2Wire.CurrentProtocol, new byte[16], "test"));
            for (int i = 0; i < 100 && answer is null; i++) await Task.Delay(20);
            Assert.True(answer is not null && Snet2Wire.IsSnet2Packet(answer));
        }
        finally { ports.ForEach(p => p.Dispose()); }
    }
}
