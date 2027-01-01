using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace ScarlettServer.Services.Net;

/// <summary>Managed SNET2 client over a real UDP socket (simulated players and integration tests).</summary>
public sealed class Snet2UdpClient : IDisposable
{
    private readonly object _gate = new();
    private readonly UdpClient _udp;
    private readonly Snet2ClientSession _session;
    private readonly CancellationTokenSource _cts = new();
    private bool _closed;
    private readonly Channel<Snet2Tlv> _inbox = Channel.CreateBounded<Snet2Tlv>(
        new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.DropOldest });
    private long _lastReceivedMs = Environment.TickCount64;
    private long _bytesReceived;
    private long _bytesSent;

    public uint SessionId { get { lock (_gate) return _session.SessionId; } }

    public Snet2UdpClient(int relayPort, string playerId, string sessionToken, byte[] sessionSeed32, IPAddress? localAddress = null, Snet2Caps? caps = null)
    {
        _session = new Snet2ClientSession(playerId, sessionToken, sessionSeed32) { RequestedCaps = caps ?? Snet2ClientSession.DefaultCaps };
        _udp = localAddress is null ? new UdpClient(AddressFamily.InterNetwork) : new UdpClient(new IPEndPoint(localAddress, 0));
        _udp.Client.ReceiveBufferSize = 1 << 20;
        _udp.Connect(IPAddress.Loopback, relayPort);
        _ = ReceiveLoopAsync(_cts.Token);
    }

    public bool IsConnected { get { lock (_gate) return _session.IsConnected; } }
    public long BytesReceived => Interlocked.Read(ref _bytesReceived);
    public long BytesSent => Interlocked.Read(ref _bytesSent);
    /// <summary>Data packets of the server that arrived, and how many it had numbered up to the newest of them.</summary>
    public (long Arrived, long Sent) PacketCounters { get { lock (_gate) return (_session.PacketsReceived, (long)_session.NewestReceived); } }
    public Snet2Cipher Cipher { get { lock (_gate) return _session.Cipher; } }
    public Snet2Caps NegotiatedCaps { get { lock (_gate) return _session.NegotiatedCaps; } }
    public long LastReceivedMs => Interlocked.Read(ref _lastReceivedMs);
    public ChannelReader<Snet2Tlv> Inbox => _inbox.Reader;
    /// <summary>For the tests: what arrives goes first through a bad line.</summary>
    public LoadTest.BadLine? Line { get; set; }
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Snet2CardBook _cards = new();
    private long _shortMovements;
    public long ShortMovements => Interlocked.Read(ref _shortMovements);

    public async Task<bool> ConnectAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        long deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        lock (_gate) _session.Restart();
        while (!ct.IsCancellationRequested && Environment.TickCount64 < deadline)
        {
            byte[] hello;
            lock (_gate) hello = _session.BuildHello();
            await _udp.SendAsync(hello, ct);
            for (int i = 0; i < 20; i++)
            {
                if (IsConnected) return true;
                await Task.Delay(20, ct);
            }
        }
        return IsConnected;
    }

    public Task SendTextAsync(string text, CancellationToken ct = default) =>
        SendAsync(new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, Encoding.UTF8.GetBytes(text)), ct);

    /// <summary>Sends several messages. The reliable ones are repeated until the server confirms them.</summary>
    public async Task SendAsync(IReadOnlyList<(Snet2Tlv Tlv, bool Reliable)> messages, CancellationToken ct = default)
    {
        var packets = new List<byte[]>();
        lock (_gate)
        {
            if (!_session.IsConnected) return;
            foreach ((Snet2Tlv tlv, _) in messages.Where(m => m.Reliable)) _session.Lane0.EnqueueSend(tlv.Tag, tlv.Payload);
            packets.AddRange(_session.SealReliableDue(Environment.TickCount64));
            foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(messages.Where(m => !m.Reliable).Select(m => m.Tlv).ToList()))
                packets.Add(_session.Seal(packet));
        }
        foreach (byte[] packet in packets)
        {
            await _udp.SendAsync(packet, ct);
            Interlocked.Add(ref _bytesSent, packet.Length);
        }
    }

    /// <summary>Queues a message of the script channel. It leaves with the next SendAsync of a list, also an empty one.</summary>
    public void QueueScript(ScriptMessage message)
    {
        lock (_gate)
            foreach (byte[] part in Snet2ScriptWire.Split(Snet2ScriptWire.Encode(message))) _session.Lane1.EnqueueSend((byte)Snet2Tag.ScriptPart, part);
    }

    public async Task SendAsync(Snet2Tlv tlv, CancellationToken ct = default)
    {
        byte[] packet;
        lock (_gate)
        {
            if (!_session.IsConnected) return;
            packet = _session.Seal([tlv]);
        }
        await _udp.SendAsync(packet, ct);
    }

    /// <summary>A short movement leaves here as if it had come whole: whoever reads does not know how it travelled. Null while its card has not arrived.</summary>
    private Snet2Tlv? Whole(Snet2Tlv tlv)
    {
        switch ((Snet2Tag)tlv.Tag)
        {
            case Snet2Tag.PlayerCard when Snet2LiveWire.TryDecode(tlv.Payload, out LivePlayerCard card):
                _cards.Learn(card);
                return tlv;
            case Snet2Tag.NodeMovement when Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv):
                _cards.Saw(mv);
                return tlv;
            case Snet2Tag.NodeMotion:
                Interlocked.Increment(ref _shortMovements);
                return _cards.Read(tlv.Payload) is { } n ? new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(n)) : null;
            default: return tlv;
        }
    }

    private async Task TakeAsync(byte[] datagram, List<byte[]> replies, CancellationToken ct)
    {
        Interlocked.Add(ref _bytesReceived, datagram.Length);
        replies.Clear();
        lock (_gate)
        {
            foreach (Snet2Tlv tlv in _session.OnDatagram(datagram, Environment.TickCount64, replies)) if (Whole(tlv) is { } whole) _inbox.Writer.TryWrite(whole);
        }
        Interlocked.Exchange(ref _lastReceivedMs, Environment.TickCount64);
        foreach (byte[] reply in replies) await _udp.SendAsync(reply, ct);
    }

    private async Task TakeLaterAsync(byte[] datagram, double atMs, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, atMs - _clock.Elapsed.TotalMilliseconds)), ct);
            await TakeAsync(datagram, [], ct);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { /* the test ended, or the server is not there */ }
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var replies = new List<byte[]>();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult rx = await _udp.ReceiveAsync(ct);
                if (Line is not { } line) await TakeAsync(rx.Buffer, replies, ct);
                else if (line.TryPass(rx.Buffer.Length, _clock.Elapsed.TotalMilliseconds, out double atMs)) _ = TakeLaterAsync(rx.Buffer, atMs, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException)
            {
                // The relay is not listening yet (ICMP port unreachable): wait for the next attempt.
                await Task.Delay(50, CancellationToken.None);
            }
        }
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _cts.Cancel();
        _udp.Dispose();
        _cts.Dispose();
    }
}
