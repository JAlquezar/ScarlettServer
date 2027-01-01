using System.Buffers.Binary;
using System.Numerics;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Clean-room reliable ordered UDP lane (seq/ack/32-bit ack history, RFC 6298 SRTT/RTO
/// adaptive retransmit, bounded inflight window, and ACK+skip safety on unknown tags).
/// </summary>
public sealed class Snet2ReliableChannel
{
    /// <summary>
    /// Messages covered by one acknowledgement. The sender never goes further than this beyond its oldest
    /// unconfirmed message: past that point no acknowledgement could name it and the lane would fill up.
    /// </summary>
    public const uint AckWindow = 32;

    /// <summary>What an unbounded lane keeps unconfirmed at most.</summary>
    public const int MaxInflight = 64;

    /// <summary>Stay within <see cref="AckWindow"/>. Needed for the traffic of the entity registry; without it the lane works as it always did.</summary>
    public bool Bounded { get; set; } = true;

    /// <summary>Furthest out-of-order frame kept. Anything beyond is neither stored nor acknowledged.</summary>
    public const uint MaxReorderAhead = 256;

    /// <summary>With this many on their way, or fewer, there is no jam to make room for: the first retries keep the same pace.</summary>
    public const int FewInflight = 8;

    /// <summary>Retries at a steady pace before slowing down.</summary>
    public const int SteadyRetries = 4;

    /// <summary>Later messages confirmed that make a missing one lost, and not only out of order.</summary>
    public const int LaterToRetry = 3;

    /// <summary>
    /// In a line that loses, waiting for the answer before trying again costs a whole trip for each loss, and that is a shot that lands a second
    /// late. So a small message goes up to three times in a row, without waiting. Whoever receives it keeps the first one.
    /// </summary>
    public const int SpareCopies = 2;
    /// <summary>Bigger ones, or with more than these on their way, go once: then what is missing may be room.</summary>
    public const int SpareBytes = 256, SpareInflight = 16;
    /// <summary>For how long a line that has lost something is one that loses, and from how many of each thousand.</summary>
    public const int LossyForMs = 20_000, LossyPermille = 10;

    /// <summary>Unacknowledged backlog after which the owner should close the session.</summary>
    public const int MaxPending = 2048;

    private sealed class OutboundItem
    {
        public uint Seq;
        public byte Tag;
        public byte[] Payload = Array.Empty<byte>();
        public long SentAtMs;
        public long LastSentMs;
        public long NextRetryMs;
        public int Retries;
        public long RetriedMs;
        public int Spares;
        public long NextSpareMs;
    }

    private readonly object _gate = new();
    private readonly byte _laneId;
    private readonly Queue<OutboundItem> _pendingQueue = new();
    private readonly SortedDictionary<uint, OutboundItem> _inflight = new();
    private readonly SortedDictionary<uint, (byte Tag, byte[] Payload)> _reorderBuffer = new();

    private uint _nextSendSeq = 1;
    private uint _expectedRecvSeq = 1;
    private uint _highestRecvSeq;
    private uint _recvBitmask;
    private double _srttMs = 120.0;
    private double _rttVarMs = 60.0;
    private bool _hasRttSample;
    private long _lossyUntilMs;

    public bool IsBacklogged { get { lock (_gate) return _pendingQueue.Count > MaxPending; } }
    public int BufferedFrames { get { lock (_gate) return _reorderBuffer.Count; } }
    public long SentCount { get; private set; }
    public long RetransmitCount { get; private set; }
    public long DeliveredCount { get; private set; }
    /// <summary>The ones that went again without waiting for an answer.</summary>
    public long SpareCount { get; private set; }
    public double SrttMs { get { lock (_gate) return _srttMs; } }

    public string Describe()
    {
        lock (_gate)
            return $"next={_nextSendSeq} pending={_pendingQueue.Count} inflight={_inflight.Count}@{(_inflight.Count > 0 ? _inflight.Keys.First() : 0)} expected={_expectedRecvSeq} highest={_highestRecvSeq} held={_reorderBuffer.Count}";
    }

    public Snet2ReliableChannel(byte laneId = 0) => _laneId = laneId;

    public int CurrentRtoMs
    {
        get
        {
            lock (_gate)
                return Math.Clamp((int)Math.Round(_srttMs + Math.Max(15.0, 4.0 * _rttVarMs)), 80, 1500);
        }
    }

    public uint EnqueueSend(byte tag, byte[] payload)
    {
        lock (_gate)
        {
            uint seq = _nextSendSeq++;
            _pendingQueue.Enqueue(new OutboundItem
            {
                Seq = seq,
                Tag = tag,
                Payload = payload,
            });
            return seq;
        }
    }

    /// <summary>What the other side says that this line loses, of each thousand packets.</summary>
    public void NoteLoss(int permille, long nowMs)
    {
        if (permille < LossyPermille) return;
        lock (_gate) _lossyUntilMs = nowMs + LossyForMs;
    }

    public List<Snet2Tlv> PollOutgoingFrames(long nowMs, int maxFrames = 16)
    {
        var result = new List<Snet2Tlv>(maxFrames);
        lock (_gate)
        {
            int rto = Math.Clamp((int)Math.Round(_srttMs + Math.Max(15.0, 4.0 * _rttVarMs)), 80, 1500);
            bool spares = nowMs < _lossyUntilMs && _inflight.Count <= SpareInflight;
            int apart = Math.Clamp((int)(_srttMs / 4), 30, 80);

            foreach (OutboundItem item in _inflight.Values)
            {
                if (result.Count >= maxFrames) break;
                if (nowMs >= item.NextRetryMs)
                {
                    item.Retries++;
                    item.LastSentMs = item.RetriedMs = nowMs;
                    item.NextRetryMs = nowMs + WaitAfter(item.Retries, rto);
                    item.Spares = 0;
                    item.NextSpareMs = nowMs + apart;
                    RetransmitCount++;
                    result.Add(WrapReliableFrame(item.Seq, item.Tag, item.Payload));
                }
                else if (spares && item.Spares < SpareCopies && nowMs >= item.NextSpareMs && item.Payload.Length <= SpareBytes)
                {
                    item.Spares++;
                    item.LastSentMs = nowMs;
                    item.NextSpareMs = nowMs + apart;
                    SpareCount++;
                    result.Add(WrapReliableFrame(item.Seq, item.Tag, item.Payload));
                }
            }

            uint oldest = _inflight.Count > 0 ? _inflight.Keys.First() : 0;
            while (_pendingQueue.Count > 0 && result.Count < maxFrames
                && (Bounded ? oldest == 0 || _pendingQueue.Peek().Seq - oldest < AckWindow : _inflight.Count < MaxInflight))
            {
                OutboundItem item = _pendingQueue.Dequeue();
                if (oldest == 0) oldest = item.Seq;
                item.SentAtMs = item.LastSentMs = nowMs;
                item.NextRetryMs = nowMs + rto;
                item.NextSpareMs = nowMs + apart;
                _inflight[item.Seq] = item;
                SentCount++;
                result.Add(WrapReliableFrame(item.Seq, item.Tag, item.Payload));
            }
        }
        return result;
    }

    private int WaitAfter(int retries, int rto)
    {
        int steady = _inflight.Count <= FewInflight ? SteadyRetries : 1;
        return Math.Min(1500, rto * Math.Clamp(retries - steady + 1, 1, 4));
    }

    public Snet2Tlv BuildAckTlv()
    {
        lock (_gate) return BuildAck(_highestRecvSeq, _recvBitmask);
    }

    private Snet2Tlv BuildAck(uint seq, uint bits)
    {
        byte[] b = new byte[9];
        b[0] = _laneId;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(1, 4), seq);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(5, 4), bits);
        return new Snet2Tlv((byte)Snet2Tag.ReliableAck, b);
    }

    public List<(byte Tag, byte[] Payload)> OnIncomingFrame(ReadOnlySpan<byte> frameBytes, out Snet2Tlv ackTlv)
    {
        var delivered = new List<(byte, byte[])>();
        if (frameBytes.Length < 8)
        {
            ackTlv = BuildAckTlv();
            return delivered;
        }

        byte lane = frameBytes[0];
        if (lane != _laneId)
        {
            ackTlv = BuildAckTlv();
            return delivered;
        }

        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(frameBytes.Slice(1, 4));
        byte innerTag = frameBytes[5];
        ushort innerLen = BinaryPrimitives.ReadUInt16LittleEndian(frameBytes.Slice(6, 2));
        if (8 + innerLen > frameBytes.Length)
        {
            ackTlv = BuildAckTlv();
            return delivered;
        }
        byte[] innerPayload = frameBytes.Slice(8, innerLen).ToArray();

        lock (_gate)
        {
            if (seq == 0 || (seq > _expectedRecvSeq && seq - _expectedRecvSeq > MaxReorderAhead))
            {
                ackTlv = BuildAckTlv();
                return delivered;
            }
            if (seq >= _expectedRecvSeq && !_reorderBuffer.ContainsKey(seq))
                _reorderBuffer[seq] = (innerTag, innerPayload);

            RecordRecvSeq(seq);
            if (Bounded && _highestRecvSeq - seq >= AckWindow)
            {
                // An old duplicate: the normal acknowledgement no longer reaches it, so it gets its own.
                ackTlv = BuildAck(seq, 1u);
                return delivered;
            }

            while (_reorderBuffer.TryGetValue(_expectedRecvSeq, out var entry))
            {
                _reorderBuffer.Remove(_expectedRecvSeq);
                _expectedRecvSeq++;
                DeliveredCount++;
                delivered.Add(entry);
            }
        }

        ackTlv = BuildAckTlv();
        return delivered;
    }

    public void OnIncomingAck(ReadOnlySpan<byte> ackBytes, long nowMs)
    {
        if (ackBytes.Length < 9 || ackBytes[0] != _laneId) return;
        uint ackSeq = BinaryPrimitives.ReadUInt32LittleEndian(ackBytes.Slice(1, 4));
        uint ackBits = BinaryPrimitives.ReadUInt32LittleEndian(ackBytes.Slice(5, 4));
        if (ackSeq == 0) return;

        lock (_gate)
        {
            var toRemove = new List<uint>();
            foreach (uint s in _inflight.Keys)
            {
                if (s > ackSeq) continue;
                uint diff = ackSeq - s;
                if (diff == 0 || (diff < 32 && (ackBits & (1u << (int)diff)) != 0))
                    toRemove.Add(s);
            }
            foreach (uint s in toRemove)
            {
                if (!_inflight.Remove(s, out OutboundItem? item)) continue;
                if (item.Retries == 0) UpdateRttSample(Math.Max(1.0, nowMs - item.SentAtMs));
                // Sooner than that, the answer is to the first one: it was only late.
                else if (nowMs - item.RetriedMs >= _srttMs * 0.75) _lossyUntilMs = nowMs + LossyForMs;
            }

            // The other side already has later ones: what is missing goes again with the next packet, once per trip.
            foreach (OutboundItem item in _inflight.Values)
            {
                if (item.Seq >= ackSeq) break;
                uint behind = ackSeq - item.Seq;
                uint later = behind < 32 ? ackBits & ((1u << (int)behind) - 1) : ackBits;
                if (BitOperations.PopCount(later) >= LaterToRetry && nowMs - item.LastSentMs >= _srttMs)
                    item.NextRetryMs = Math.Min(item.NextRetryMs, nowMs);
            }
        }
    }

    private Snet2Tlv WrapReliableFrame(uint seq, byte innerTag, byte[] innerPayload)
    {
        byte[] b = new byte[8 + innerPayload.Length];
        b[0] = _laneId;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(1, 4), seq);
        b[5] = innerTag;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6, 2), (ushort)innerPayload.Length);
        innerPayload.CopyTo(b.AsSpan(8));
        return new Snet2Tlv((byte)Snet2Tag.ReliableFrame, b);
    }

    private void RecordRecvSeq(uint seq)
    {
        if (_highestRecvSeq == 0)
        {
            _highestRecvSeq = seq;
            _recvBitmask = 1u;
            return;
        }
        if (seq > _highestRecvSeq)
        {
            uint shift = seq - _highestRecvSeq;
            _recvBitmask = (shift >= 32) ? 1u : ((_recvBitmask << (int)shift) | 1u);
            _highestRecvSeq = seq;
        }
        else
        {
            uint diff = _highestRecvSeq - seq;
            if (diff < 32)
                _recvBitmask |= 1u << (int)diff;
        }
    }

    private void UpdateRttSample(double rttMs)
    {
        if (!_hasRttSample)
        {
            _hasRttSample = true;
            _srttMs = rttMs;
            _rttVarMs = rttMs * 0.5;
        }
        else
        {
            _rttVarMs = 0.75 * _rttVarMs + 0.25 * Math.Abs(_srttMs - rttMs);
            _srttMs = 0.875 * _srttMs + 0.125 * rttMs;
        }
    }
}
