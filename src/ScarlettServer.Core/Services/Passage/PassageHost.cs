using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using ScarlettServer.Services.Meet;

namespace ScarlettServer.Services.Passage;

/// <summary>
/// The side of the server: who greets in the port of the game gets a passage, and each connection that begins in it goes to the web server of this
/// same program and to nowhere else. So a server is joined with one port, and what goes by it is encrypted. See /oneport.
/// </summary>
public sealed class PassageHost : IDisposable
{
    public const int MostLinks = 512, MostOfOneAddress = 12, MostStreams = 24;
    private const long Window = 128 * 1024;

    private sealed class Guest(PassageLink link, IPEndPoint remote, string greeting, byte[] welcome)
    {
        public readonly PassageLink Link = link;
        public readonly string Greeting = greeting;
        public readonly byte[] Welcome = welcome;
        public IPEndPoint Remote = remote;
    }

    private readonly byte[] _key, _secret = RandomNumberGenerator.GetBytes(32);
    private readonly Func<byte[], byte[]> _sign;
    private readonly Func<int> _webPort;
    private readonly Action<IPEndPoint, ReadOnlyMemory<byte>> _send;
    private readonly Channel<(IPEndPoint From, byte[] Data)> _inbox =
        Channel.CreateBounded<(IPEndPoint, byte[])>(new BoundedChannelOptions(8192) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
    private readonly ConcurrentDictionary<uint, Guest> _guests = new();
    private readonly Dictionary<string, Guest> _greeted = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, IPEndPoint> _whoIs = new();
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _on = true;
    private long _opened, _refused, _carried;

    /// <param name="serverKey">The public key of the server, the same with which it proves itself to the game and to the hub.</param>
    /// <param name="webPort">Where the web server of this program listens.</param>
    public PassageHost(byte[] serverKey, Func<byte[], byte[]> sign, Func<int> webPort, Action<IPEndPoint, ReadOnlyMemory<byte>> send)
    {
        (_key, _sign, _webPort, _send) = (serverKey, sign, webPort, send);
        _ = Task.Run(WorkAsync);
    }

    public int Links => _guests.Count;
    public string Status => $"passages={_guests.Count} opened={Interlocked.Read(ref _opened)} refused={Interlocked.Read(ref _refused)} connections={Interlocked.Read(ref _carried)}";

    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            if (!value) foreach (Guest g in _guests.Values) g.Link.Close(tell: true);
        }
    }

    /// <summary>It never makes the one that calls wait: the packets of the game come behind.</summary>
    public void Receive(IPEndPoint from, byte[] datagram)
    {
        if (_on) _inbox.Writer.TryWrite((from, datagram));
    }

    /// <summary>Who is at the other end of a connection of this same computer, when it came by a passage.</summary>
    public IPEndPoint? WhoIs(IPEndPoint? local) => local is not null && IPAddress.IsLoopback(local.Address) && _whoIs.TryGetValue(local.Port, out IPEndPoint? who) ? who : null;

    private async Task WorkAsync()
    {
        long ticked = 0;
        Task<bool>? more = null;
        while (!_stop.IsCancellationRequested)
        {
            while (_inbox.Reader.TryRead(out var item))
            {
                try { Handle(item.From, item.Data); }
                catch (Exception ex) when (ex is CryptographicException or ObjectDisposedException or SocketException or InvalidOperationException) { Interlocked.Increment(ref _refused); }
                if (Environment.TickCount64 - ticked >= 15) Tick(ref ticked);
            }
            Tick(ref ticked);
            more ??= _inbox.Reader.WaitToReadAsync().AsTask();
            await Task.WhenAny(more, Task.Delay(_guests.Values.Any(g => g.Link.Busy) ? 10 : 200));
            if (more.IsCompleted) { if (!await more) return; more = null; }
        }
    }

    private void Tick(ref long ticked)
    {
        long now = Environment.TickCount64;
        if (now - ticked < 10) return;
        ticked = now;
        foreach ((uint id, Guest g) in _guests)
        {
            g.Link.Tick();
            if (!g.Link.Closed) continue;
            _guests.TryRemove(id, out _);
            _greeted.Remove(g.Greeting);
            g.Link.Dispose();
        }
    }

    private void Handle(IPEndPoint from, byte[] d)
    {
        if (PassageWire.IsRightHello(d)) { Greet(from, d); return; }
        if (d[3] != (byte)PassageKind.Data || d.Length <= PassageWire.HeaderBytes || !_guests.TryGetValue(PassageWire.IdOf(d), out Guest? g)) return;
        if (!g.Link.Receive(d) || g.Remote.Equals(from)) return;
        g.Remote = from; // the router of the player gave it another port, and what it says is right
    }

    private void Greet(IPEndPoint from, byte[] hello)
    {
        if (PassageWire.CookieFor(hello, from, _secret, Environment.TickCount64) is { } ask) { _send(from, ask); return; }
        string greeting = $"{from}|{Convert.ToHexString(hello, 5, PassageWire.NonceBytes)}";
        if (_greeted.TryGetValue(greeting, out Guest? again)) { _send(from, again.Welcome); return; }
        if (_guests.Count >= MostLinks || _guests.Values.Count(x => Ipv6.House(x.Remote.Address).Equals(Ipv6.House(from.Address))) >= MostOfOneAddress)
        {
            Interlocked.Increment(ref _refused);
            return;
        }
        using var mine = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        uint id;
        do id = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)); while (id == 0 || _guests.ContainsKey(id));
        if (PassageWire.Accept(hello, id, mine, _key, _sign) is not { } opened) return;
        Guest guest = null!;
        var link = new PassageLink(id, opened.Keys, isServer: true, d => _send(guest.Remote, d), new(MostStreams, Window), () => Environment.TickCount64);
        guest = new Guest(link, from, greeting, opened.Welcome);
        link.Began += stream => _ = Task.Run(() => CarryAsync(guest, stream));
        _guests[id] = guest;
        _greeted[greeting] = guest;
        Interlocked.Increment(ref _opened);
        _send(from, opened.Welcome);
    }

    private async Task CarryAsync(Guest guest, PassageStream stream)
    {
        var web = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        int port = 0;
        try
        {
            web.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)web.LocalEndPoint!).Port;
            _whoIs[port] = guest.Remote; // before connecting: the web server asks who it is as soon as it arrives
            await web.ConnectAsync(new IPEndPoint(IPAddress.Loopback, _webPort()), _stop.Token);
            Interlocked.Increment(ref _carried);
            await PassageBridge.RunAsync(web, stream);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
        {
            stream.Break();
        }
        finally
        {
            web.Dispose();
            if (port != 0) _whoIs.TryRemove(port, out _);
        }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        On = false;
        _stop.Cancel();
        _inbox.Writer.TryComplete();
        foreach (Guest g in _guests.Values) g.Link.Dispose();
        _guests.Clear();
    }
}
