using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Passage;

/// <param name="Streams">The connections that the other side may have open at the same time.</param>
/// <param name="Window">What may wait here to be read, in each one.</param>
public sealed record PassageLimits(int Streams, long Window);

/// <summary>
/// One passage with the other side: it numbers the packets, says which ones arrived, sends again what was in the ones that were lost, and goes
/// only as fast as the line takes without making it wait, so that a download does not slow down the game that goes by the same line.
/// It has no thread of its own: whoever has it gives it the packets and the time.
/// </summary>
public sealed partial class PassageLink : IDisposable
{
    private const byte FrameAck = 1, FrameStream = 2, FrameWindow = 3, FrameBreak = 4, FrameAsk = 5, FrameBye = 6;
    private const int StreamHead = 15, MostRanges = 24;
    public const long AskEveryMs = 12_000, SilentMs = 15_000, LongSilentMs = 45_000;

    internal readonly object Gate = new();
    private readonly AesGcm _seal, _open;
    private readonly PassageKeys _keys;
    private readonly bool _isServer;
    private readonly Action<ReadOnlyMemory<byte>> _send;
    private readonly PassageLimits _limits;
    private readonly Func<long> _clock;
    private readonly Dictionary<uint, PassageStream> _streams = [];
    private readonly Queue<PassageStream> _turns = new();
    private readonly Queue<PassagePiece> _again = new();
    private readonly Queue<uint> _breaks = new();
    private readonly HashSet<PassageStream> _owed = [];
    private readonly HashSet<uint> _skipped = [];
    private readonly List<(long Low, long High)> _have = [];
    private readonly byte[] _in = new byte[PassageWire.DatagramBytes], _out = new byte[PassageWire.FrameBytes], _packet = new byte[PassageWire.DatagramBytes];
    private uint _lastStream;
    private long _heardAt, _highAt, _askedAt, _owesAckSince = -1;
    private int _unsaid;
    private bool _ask;

    public PassageLink(uint id, PassageKeys keys, bool isServer, Action<ReadOnlyMemory<byte>> send, PassageLimits limits, Func<long> clock)
    {
        (Id, _keys, _isServer, _send, _limits, _clock) = (id, keys, isServer, send, limits, clock);
        _seal = new AesGcm(keys.SendKey, PassageWire.TagBytes);
        _open = new AesGcm(keys.ReceiveKey, PassageWire.TagBytes);
        _heardAt = _askedAt = clock();
    }

    public uint Id { get; }
    public bool Closed { get; private set; }
    public long HeardAt => Volatile.Read(ref _heardAt);
    public long PacketsSent { get; private set; }
    public long PacketsAgain { get; private set; }
    public double RoundTripMs => _srtt;
    public long Speed => _may;
    public int Streams { get { lock (Gate) return _streams.Count; } }
    /// <summary>Whether it needs the time often: something is on its way or waiting.</summary>
    public bool Busy { get { lock (Gate) return !Closed && (_flying > 0 || _unsaid > 0 || _again.Count > 0 || _turns.Count > 0); } }

    /// <summary>The other side began a connection. Inside the lock: it must not wait.</summary>
    public event Action<PassageStream>? Began;

    /// <summary>A new connection with the other side.</summary>
    public PassageStream Begin()
    {
        lock (Gate)
        {
            if (Closed) throw new IOException("the passage was cut");
            var stream = new PassageStream(this, ++_lastStream, _limits.Window);
            _streams[stream.Id] = stream;
            if (stream.WindowOwed) _owed.Add(stream);
            return stream;
        }
    }

    /// <returns>Whether it is a new one from the other side.</returns>
    public bool Receive(ReadOnlySpan<byte> packet)
    {
        lock (Gate)
        {
            if (Closed || packet.Length <= PassageWire.HeaderBytes + PassageWire.TagBytes || packet.Length > PassageWire.DatagramBytes) return false;
            long number = PassageWire.NumberOf(packet), now = _clock();
            if (number < 0 || Had(number)) return false;
            int length = PassageWire.Open(_open, _keys.ReceiveIv, packet, _in);
            if (length < 0) return false;
            bool inOrder = _have.Count == 0 || number == _have[0].High + 1;
            Note(number);
            _heardAt = now;
            if (number == _have[0].High) _highAt = now;
            if (!Read(_in.AsSpan(0, length), now, out bool mustSay)) { Close(); return true; }
            if (mustSay)
            {
                if (_owesAckSince < 0) _owesAckSince = now;
                _unsaid = inOrder ? _unsaid + 1 : 100;
            }
            Flush(now);
            return true;
        }
    }

    /// <summary>To call often while it is busy, and some times each second when it is not.</summary>
    public void Tick()
    {
        lock (Gate)
        {
            if (Closed) return;
            long now = _clock();
            long silent = now - _heardAt;
            if (silent > LongSilentMs || (silent > SilentMs && _flying > 0)) { Close(); return; }
            if (!_isServer && silent > AskEveryMs && now - _askedAt > AskEveryMs / 3) (_ask, _askedAt) = (true, now);
            CheckLost(now);
            if (_owesAckSince >= 0 && now - _owesAckSince >= 15) _unsaid = 100;
            Flush(now);
        }
    }

    /// <summary>Says goodbye and cuts everything that is open.</summary>
    public void Close(bool tell = false)
    {
        lock (Gate)
        {
            if (Closed) return;
            if (tell) { _out[0] = FrameBye; SendPacket(1, null, _clock()); }
            Closed = true;
            foreach (PassageStream s in _streams.Values) s.Cut();
            _streams.Clear();
            _turns.Clear();
            _again.Clear();
            _flight.Clear();
            _flying = 0;
        }
    }

    public void Dispose()
    {
        Close();
        _seal.Dispose();
        _open.Dispose();
    }

    internal void Write(PassageStream stream)
    {
        if (!stream.InTurn) { stream.InTurn = true; _turns.Enqueue(stream); }
        Flush(_clock());
    }

    internal void Owe(PassageStream stream)
    {
        _owed.Add(stream);
        Flush(_clock());
    }

    internal void Break(PassageStream stream, bool tell)
    {
        lock (Gate)
        {
            if (stream.Broken || !_streams.Remove(stream.Id)) return;
            stream.Cut();
            _owed.Remove(stream);
            if (!tell || Closed) return;
            _breaks.Enqueue(stream.Id);
            Flush(_clock());
        }
    }

    internal void ForgetIfFinished(PassageStream stream)
    {
        if (stream.Finished && _streams.Remove(stream.Id)) _owed.Remove(stream);
    }

    private bool Read(ReadOnlySpan<byte> f, long now, out bool mustSay)
    {
        mustSay = false;
        while (f.Length > 0)
        {
            byte kind = f[0];
            f = f[1..];
            if (kind != FrameAck) mustSay = true;
            switch (kind)
            {
                case FrameAsk: break;
                case FrameBye: return false;
                case FrameAck:
                    if (f.Length < 13) return false;
                    int ranges = f[12];
                    if (f.Length < 13 + 8 * ranges || !ReadAck(f, ranges, now)) return false;
                    f = f[(13 + 8 * ranges)..];
                    break;
                case FrameWindow:
                    if (f.Length < 12) return false;
                    if (Find(BinaryPrimitives.ReadUInt32LittleEndian(f)) is { } wider)
                    {
                        wider.MayWriteTo = Math.Max(wider.MayWriteTo, BinaryPrimitives.ReadInt64LittleEndian(f[4..]));
                        if (wider.Fresh.Count > 0 && !wider.InTurn) { wider.InTurn = true; _turns.Enqueue(wider); }
                    }
                    f = f[12..];
                    break;
                case FrameBreak:
                    if (f.Length < 4) return false;
                    if (Find(BinaryPrimitives.ReadUInt32LittleEndian(f)) is { } broken) Break(broken, tell: false);
                    f = f[4..];
                    break;
                case FrameStream:
                    if (f.Length < StreamHead - 1) return false;
                    int head = BinaryPrimitives.ReadUInt16LittleEndian(f[12..]), length = head & 0x7FFF;
                    if (f.Length < StreamHead - 1 + length) return false;
                    if (Find(BinaryPrimitives.ReadUInt32LittleEndian(f)) is { } stream)
                    {
                        if (!stream.Take(BinaryPrimitives.ReadInt64LittleEndian(f[4..]), f.Slice(StreamHead - 1, length), (head & 0x8000) != 0)) return false;
                        ForgetIfFinished(stream);
                    }
                    f = f[(StreamHead - 1 + length)..];
                    break;
                default: return false; // a newer one would ask first whether it is understood
            }
        }
        return true;
    }

    /// <summary>The connection of that number. Only the launcher begins them, and a packet that was late may bring one from before the last.</summary>
    private PassageStream? Find(uint id)
    {
        if (_streams.TryGetValue(id, out PassageStream? known)) return known;
        if (!_isServer || id == 0 || (id <= _lastStream && !_skipped.Contains(id)) || id > _lastStream + 256) return null;
        for (uint i = _lastStream + 1; i < id; i++) _skipped.Add(i);
        _skipped.Remove(id);
        _lastStream = Math.Max(_lastStream, id);
        var stream = new PassageStream(this, id, _limits.Window);
        if (_streams.Count >= _limits.Streams || Began is null) { _breaks.Enqueue(id); return null; }
        _streams[id] = stream;
        Began(stream);
        return stream;
    }

    private bool Had(long number)
    {
        foreach ((long low, long high) in _have)
            if (number >= low) return number <= high;
        return _have.Count >= MostRanges; // so old that it is not known any more
    }

    private void Note(long number)
    {
        int i = 0;
        while (i < _have.Count && _have[i].Low > number + 1) i++;
        if (i < _have.Count && number == _have[i].Low - 1)
        {
            _have[i] = (number, _have[i].High);
            if (i + 1 < _have.Count && _have[i + 1].High == number - 1) { _have[i] = (_have[i + 1].Low, _have[i].High); _have.RemoveAt(i + 1); }
        }
        else if (i < _have.Count && number == _have[i].High + 1) _have[i] = (_have[i].Low, number);
        else _have.Insert(i, (number, number));
        if (_have.Count > MostRanges) _have.RemoveAt(_have.Count - 1);
    }

    /// <summary>The highest number that arrived (8), how long ago (4, in ms), and the runs from there down: how many arrived, and how many are missing behind.</summary>
    private int WriteAck(Span<byte> f, long now)
    {
        f[0] = FrameAck;
        BinaryPrimitives.WriteInt64LittleEndian(f[1..], _have[0].High);
        BinaryPrimitives.WriteUInt32LittleEndian(f[9..], (uint)Math.Clamp(now - _highAt, 0, 1000));
        int n = 0, at = 14;
        for (int i = 0; i < _have.Count; i++, n++)
        {
            long missing = i + 1 < _have.Count ? _have[i].Low - _have[i + 1].High - 1 : 0;
            if (missing > uint.MaxValue || _have[i].High - _have[i].Low >= uint.MaxValue) break;
            BinaryPrimitives.WriteUInt32LittleEndian(f[at..], (uint)(_have[i].High - _have[i].Low + 1));
            BinaryPrimitives.WriteUInt32LittleEndian(f[(at + 4)..], (uint)missing);
            at += 8;
        }
        f[13] = (byte)n;
        (_unsaid, _owesAckSince) = (0, -1);
        return at;
    }
}
