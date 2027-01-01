using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Passage;

/// <summary>
/// The side of the player: one port of this PC from which it calls a server, and by which everything goes afterwards. It may call several addresses
/// at the same time, the one of the Internet and the ones of the house, and the first one that proves that it is the server stays.
/// What arrives and is not of the passage, which is the game itself, is given to <see cref="Other"/>.
/// </summary>
public sealed class PassagePort : IDisposable
{
    private const int SocketBytes = 4 << 20, AgainMs = 250;
    private static readonly PassageLimits Limits = new(1, 2 << 20);

    private sealed class Call(ECDiffieHellman key, byte[] nonce, Func<string, bool> isRight)
    {
        public readonly ECDiffieHellman Key = key;
        public readonly byte[] Nonce = nonce;
        public readonly Func<string, bool> IsRight = isRight;
        public readonly Dictionary<IPEndPoint, byte[]> Hellos = [];
        public readonly TaskCompletionSource<bool> Answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly Socket _socket;
    private readonly Socket? _six;  // the same by IPv6, where the PC has it
    private readonly Func<byte[], byte[], byte[], bool> _verify;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Call? _call;
    private volatile PassageLink? _link;
    private volatile IPEndPoint? _remote;

    /// <param name="verify">Ed25519: key, message and signature.</param>
    public PassagePort(Func<byte[], byte[], byte[], bool> verify)
    {
        _verify = verify;
        _socket = Open(IPAddress.Any);
        try { _six = Socket.OSSupportsIPv6 ? Open(IPAddress.IPv6Any) : null; }
        catch (SocketException) { /* switched off in this PC */ }
        _ = Task.Run(() => ListenAsync(_socket));
        if (_six is { } six) _ = Task.Run(() => ListenAsync(six));
        _ = Task.Run(TickAsync);
    }

    private static Socket Open(IPAddress any)
    {
        var s = new Socket(any.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = SocketBytes, SendBufferSize = SocketBytes };
        // Without this, a server that is closed makes the next read fail in Windows.
        if (OperatingSystem.IsWindows()) s.IOControl((IOControlCode)(-1744830452), new byte[4], null);
        s.Bind(new IPEndPoint(any, 0));
        return s;
    }

    public int LocalPort => ((IPEndPoint)_socket.LocalEndPoint!).Port;
    /// <summary>The one of IPv6. Zero without it.</summary>
    public int SixPort => (_six?.LocalEndPoint as IPEndPoint)?.Port ?? 0;
    public PassageLink? Link => _link is { Closed: false } open ? open : null;
    public IPEndPoint? Remote => _remote;
    public string ServerKeyHex { get; private set; } = "";
    /// <summary>The key of somebody who answered and is not the server that was expected. Empty when nobody did.</summary>
    public string OtherKeyHex { get; private set; } = "";

    /// <summary>Where it came from, and the datagram, which is only good until the call ends.</summary>
    public event Action<IPEndPoint, ReadOnlyMemory<byte>>? Other;

    public void Send(IPEndPoint to, ReadOnlyMemory<byte> datagram)
    {
        try { (to.AddressFamily == AddressFamily.InterNetworkV6 ? _six : _socket)?.SendTo(datagram.Span, SocketFlags.None, to); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* one more that was lost */ }
    }

    /// <param name="addresses">Looked at in each round, so that one that is known later also counts.</param>
    /// <param name="isRight">Whether that key is the one of the server that is wanted.</param>
    public async Task<bool> OpenAsync(Func<IReadOnlyList<IPEndPoint>> addresses, Func<string, bool> isRight, TimeSpan patience, CancellationToken ct = default)
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var call = new Call(key, RandomNumberGenerator.GetBytes(PassageWire.NonceBytes), isRight);
        byte[] first = PassageWire.BuildHello(call.Nonce, key, new byte[PassageWire.CookieBytes]);
        lock (_gate) { _call?.Answered.TrySetResult(false); _call = call; OtherKeyHex = ""; }
        try
        {
            long until = Environment.TickCount64 + (long)patience.TotalMilliseconds;
            while (Environment.TickCount64 < until && !ct.IsCancellationRequested)
            {
                foreach (IPEndPoint to in addresses())
                {
                    byte[]? hello;
                    lock (_gate) if (!call.Hellos.TryGetValue(to, out hello)) call.Hellos[to] = hello = first;
                    Send(to, hello);
                }
                if (await Task.WhenAny(call.Answered.Task, Task.Delay(AgainMs, CancellationToken.None)) == call.Answered.Task) return await call.Answered.Task;
            }
            ct.ThrowIfCancellationRequested();
            return false;
        }
        finally
        {
            lock (_gate) if (_call == call) _call = null;
        }
    }

    private async Task ListenAsync(Socket socket)
    {
        var buffer = new byte[65536];
        var any = new IPEndPoint(socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                SocketReceiveFromResult got = await socket.ReceiveFromAsync(buffer.AsMemory(), SocketFlags.None, any, _stop.Token);
                Take((IPEndPoint)got.RemoteEndPoint, buffer.AsMemory(0, got.ReceivedBytes));
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { return; }
            catch (Exception ex) when (ex is SocketException or CryptographicException) { /* that one is lost */ }
        }
    }

    private void Take(IPEndPoint from, ReadOnlyMemory<byte> datagram)
    {
        ReadOnlySpan<byte> d = datagram.Span;
        if (!PassageWire.IsPassage(d)) { Other?.Invoke(from, datagram); return; }
        if (d[3] == (byte)PassageKind.Data)
        {
            if (_link is { } link && d.Length > PassageWire.HeaderBytes && PassageWire.IdOf(d) == link.Id) link.Receive(d);
            return;
        }
        lock (_gate)
        {
            if (_call is not { } call || !call.Hellos.TryGetValue(from, out byte[]? hello)) return;
            if (PassageWire.TryReadCookie(d, call.Nonce, out byte[] cookie))
            {
                call.Hellos[from] = hello = PassageWire.BuildHello(call.Nonce, call.Key, cookie);
                Send(from, hello);
                return;
            }
            if (call.Answered.Task.IsCompleted || !PassageWire.TryReadWelcome(d, hello, call.Key, _verify, out uint id, out string server, out PassageKeys? keys)) return;
            if (!call.IsRight(server)) { OtherKeyHex = server; return; }
            PassageLink? before = _link;
            ServerKeyHex = server;
            _remote = from;
            _link = new PassageLink(id, keys, isServer: false, packet => Send(from, packet), Limits, () => Environment.TickCount64);
            before?.Dispose();
            call.Answered.TrySetResult(true);
        }
    }

    private async Task TickAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            PassageLink? link = _link;
            try
            {
                link?.Tick();
                await Task.Delay(link is { Busy: true } ? 10 : 100, _stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { if (_stop.IsCancellationRequested) return; }
        }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        _link?.Close(tell: true);
        _stop.Cancel();
        _socket.Dispose();
        _six?.Dispose();
        _link?.Dispose();
    }
}
