using System.Buffers.Binary;

namespace ScarlettServer.Services.Passage;

/// <summary>What is on its way, what was lost, and how much may be on its way at the same time.</summary>
public sealed partial class PassageLink
{
    private const int Least = 4 * PassageWire.DatagramBytes, AtFirst = 32 * PassageWire.DatagramBytes;
    private const int SayEvery = 3, MostAtOnce = 64, MostRemembered = 64;
    /// <summary>How much longer than in the empty line a packet may take. Beyond it the line has a queue, and the game waits in it too.</summary>
    private const double QueueMs = 25, AlmostEmptyMs = 12;

    private sealed class Flying
    {
        public required long At;
        public required int Bytes;
        public List<PassagePiece>? Pieces;
        public List<PassageStream>? Windows;
        public List<uint>? Breaks;
    }

    private readonly Dictionary<long, Flying> _flight = [];
    private long _next, _oldest, _arrivedTo = -1, _flying, _may = AtFirst, _ceiling = long.MaxValue, _slowedAt = -1, _lastSentAt, _roundEnd, _emptySince;
    private double _srtt, _var, _last, _queue, _empty = double.MaxValue, _emptyNext = double.MaxValue, _round = double.MaxValue;
    private readonly Dictionary<long, long> _thoughtLost = [];
    private int _tries, _slower;
    /// <summary>A packet is lost when this many that went after it arrived. Some lines change the order, and there it learns to wait for more.</summary>
    private int _lateBy = 3;

    private double WaitMs => (_srtt == 0 ? 300 : _srtt + Math.Max(4 * _var, 10) + 25) * (1 << Math.Min(_tries, 5));

    private bool ReadAck(ReadOnlySpan<byte> f, int ranges, long now)
    {
        long high = BinaryPrimitives.ReadInt64LittleEndian(f);
        if (high < 0 || high >= _next) return false; // one that was never sent
        long freed = 0;
        ReadOnlySpan<byte> r = f[13..];
        for (long top = high; ranges > 0 && top >= _oldest; ranges--, r = r[8..])
        {
            long low = top - BinaryPrimitives.ReadUInt32LittleEndian(r) + 1;
            LearnOrder(low, top);
            for (long i = top; i >= Math.Max(low, _oldest); i--)
            {
                if (!_flight.Remove(i, out Flying? sent)) continue;
                _flying -= sent.Bytes;
                freed += sent.Bytes;
                if (i == high) Measure(now - sent.At, BinaryPrimitives.ReadUInt32LittleEndian(f[8..]), now);
                foreach (PassagePiece piece in sent.Pieces ?? [])
                {
                    if (piece.Arrived) continue;
                    piece.Arrived = true;
                    piece.Stream.Delivered(piece);
                    ForgetIfFinished(piece.Stream);
                }
            }
            top = low - BinaryPrimitives.ReadUInt32LittleEndian(r[4..]) - 1;
        }
        if (freed == 0) return true;
        _arrivedTo = Math.Max(_arrivedTo, high);
        _tries = 0;
        // It only grows when it was the limit: a line that is not used says nothing about what it takes.
        if (_flying + freed >= _may / 2) _may += _may < _ceiling ? freed : _queue < AlmostEmptyMs ? Math.Max(1, freed / 8) : Math.Max(1, PassageWire.DatagramBytes * freed / _may);
        CheckLost(now);
        return true;
    }

    private void LearnOrder(long low, long top)
    {
        if (_thoughtLost.Count == 0) return;
        foreach ((long number, long highest) in _thoughtLost.ToList())
        {
            if (number < low || number > top) continue;
            _thoughtLost.Remove(number);
            _lateBy = (int)Math.Clamp(Math.Max(_lateBy + 2, (highest - number) * 2), _lateBy, 200);
        }
    }

    private void Measure(double tookMs, double heldMs, long now)
    {
        double rtt = Math.Max(1, tookMs - Math.Min(heldMs, tookMs));
        _last = rtt;
        if (_srtt == 0) (_srtt, _var) = (rtt, rtt / 2);
        else
        {
            _var += (Math.Abs(rtt - _srtt) - _var) / 4;
            _srtt += (rtt - _srtt) / 8;
        }
        if (now - _emptySince > 60_000) (_empty, _emptyNext, _emptySince) = (_emptyNext, double.MaxValue, now);
        _empty = Math.Min(_empty, rtt);
        _emptyNext = Math.Min(_emptyNext, rtt);
        _round = Math.Min(_round, rtt);
        // At first it doubles in each turn, so it stops as soon as the packets begin to wait and not when the turn ends.
        _slower = rtt - _empty > Math.Clamp(_empty / 4, 6, 20) ? _slower + 1 : 0;
        if (_may < _ceiling && _slower >= 4) _ceiling = _may;
        if (_arrivedTo < _roundEnd) return;
        _queue = _round - _empty;
        if (_queue > QueueMs) _ceiling = _may = Math.Max(Least, (long)(_may * 0.85));
        (_round, _roundEnd) = (double.MaxValue, _next);
    }

    private void CheckLost(long now)
    {
        if (_flight.Count == 0) { _oldest = _next; return; }
        double late = Math.Max(_srtt, _last) * 1.25 + 5;
        bool lost = false;
        for (; _oldest < _arrivedTo; _oldest++)
        {
            if (!_flight.TryGetValue(_oldest, out Flying? sent)) continue;
            if (_oldest > _arrivedTo - _lateBy && now - sent.At < late) break;
            if (sent.At > _slowedAt) lost = true;
            if (_thoughtLost.Count >= MostRemembered) _thoughtLost.Remove(_thoughtLost.Keys.Min());
            _thoughtLost[_oldest] = _arrivedTo;
            Lose(_oldest, sent);
        }
        if (lost)
        {
            // A line that loses packets without having a queue is a bad radio, not a full line: going slower does not help it much.
            _ceiling = _may = Math.Max(Least, (long)(_may * (_queue < AlmostEmptyMs ? 0.9 : 0.7)));
            _slowedAt = now;
        }
        if (_flight.Count == 0 || now - _lastSentAt < WaitMs) return;
        // Nothing comes back: the oldest goes again, and the question makes the other side say what it has.
        while (!_flight.ContainsKey(_oldest)) _oldest++;
        Lose(_oldest, _flight[_oldest]);
        _ask = true;
        if (++_tries == 3) _ceiling = _may = Least;
    }

    private void Lose(long number, Flying sent)
    {
        _flight.Remove(number);
        _flying -= sent.Bytes;
        PacketsAgain++;
        foreach (PassagePiece piece in sent.Pieces ?? []) if (!piece.Arrived && !piece.Stream.Broken) _again.Enqueue(piece);
        foreach (PassageStream s in sent.Windows ?? []) if (_streams.ContainsKey(s.Id)) _owed.Add(s);
        foreach (uint id in sent.Breaks ?? []) _breaks.Enqueue(id);
    }

    private void Flush(long now)
    {
        for (int packets = 0; packets < MostAtOnce && !Closed; packets++)
        {
            bool sayNow = _unsaid >= SayEvery, room = _flying + PassageWire.DatagramBytes <= _may;
            bool something = _ask || _breaks.Count > 0 || _owed.Count > 0 || (room && (_again.Count > 0 || NextTurn() is not null));
            if (!sayNow && !something) return;
            int at = 0;
            Flying? sent = null;
            if (_have.Count > 0 && (_unsaid > 0 || sayNow)) at = WriteAck(_out, now);
            if (something)
            {
                sent = new Flying { At = now, Bytes = 0 };
                int before = at;
                if (_ask) { _out[at++] = FrameAsk; _ask = false; }
                while (_breaks.Count > 0 && at + 5 <= _out.Length)
                {
                    _out[at] = FrameBreak;
                    BinaryPrimitives.WriteUInt32LittleEndian(_out.AsSpan(at + 1), _breaks.Peek());
                    (sent.Breaks ??= []).Add(_breaks.Dequeue());
                    at += 5;
                }
                foreach (PassageStream s in _owed.Take(8).ToList()) at = WriteWindow(s, sent, at);
                if (room) at = WritePieces(sent, at);
                if (at == before) sent = null; // the whole piece did not fit behind what there was to say, and goes in the next one
            }
            if (at > 0) SendPacket(at, sent, now);
        }
    }

    private int WriteWindow(PassageStream s, Flying sent, int at)
    {
        _owed.Remove(s);
        if (!s.WindowOwed && s.Promised >= s.Window) return at;
        s.WindowOwed = false;
        s.Promised = Math.Max(s.Promised, s.Window);
        _out[at] = FrameWindow;
        BinaryPrimitives.WriteUInt32LittleEndian(_out.AsSpan(at + 1), s.Id);
        BinaryPrimitives.WriteInt64LittleEndian(_out.AsSpan(at + 5), s.Promised);
        (sent.Windows ??= []).Add(s);
        return at + 13;
    }

    private int WritePieces(Flying sent, int at)
    {
        while (true)
        {
            PassagePiece? piece = null;
            while (_again.TryPeek(out PassagePiece? lost))
            {
                if (lost.Arrived || lost.Stream.Broken) { _again.Dequeue(); continue; }
                if (at + StreamHead + lost.Data.Length > _out.Length) return at;
                piece = _again.Dequeue();
                break;
            }
            if (piece is null)
            {
                if (NextTurn() is not { } stream || at + StreamHead + stream.Fresh.Peek().Data.Length > _out.Length) return at;
                piece = stream.Fresh.Dequeue();
                _turns.Dequeue(); // one piece each: a big download does not make a small answer wait
                if (stream.Fresh.Count > 0) _turns.Enqueue(stream); else stream.InTurn = false;
            }
            _out[at] = FrameStream;
            BinaryPrimitives.WriteUInt32LittleEndian(_out.AsSpan(at + 1), piece.Stream.Id);
            BinaryPrimitives.WriteInt64LittleEndian(_out.AsSpan(at + 5), piece.At);
            BinaryPrimitives.WriteUInt16LittleEndian(_out.AsSpan(at + 13), (ushort)(piece.Data.Length | (piece.Last ? 0x8000 : 0)));
            piece.Data.CopyTo(_out, at + StreamHead);
            at += StreamHead + piece.Data.Length;
            (sent.Pieces ??= []).Add(piece);
        }
    }

    /// <summary>The next one that has something and may send it. The ones that wait for the other side to read come back with its next window.</summary>
    private PassageStream? NextTurn()
    {
        while (_turns.TryPeek(out PassageStream? s))
        {
            if (!s.Broken && s.Fresh.TryPeek(out PassagePiece? p) && p.At + p.Data.Length <= s.MayWriteTo) return s;
            _turns.Dequeue();
            s.InTurn = false;
        }
        return null;
    }

    private void SendPacket(int frames, Flying? sent, long now)
    {
        long number = _next++;
        int length = PassageWire.HeaderBytes + frames + PassageWire.TagBytes;
        PassageWire.Seal(_seal, _keys.SendIv, Id, number, _out.AsSpan(0, frames), _packet.AsSpan(0, length));
        PacketsSent++;
        if (sent is not null)
        {
            sent.Bytes = length;
            _flight[number] = sent;
            _flying += length;
            _lastSentAt = now;
        }
        _send(_packet.AsMemory(0, length));
    }
}
