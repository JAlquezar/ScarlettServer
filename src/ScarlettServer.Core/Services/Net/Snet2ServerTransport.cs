using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;

namespace ScarlettServer.Services.Net;

public interface ISnet2PacketSink
{
    void SendRaw(IPEndPoint remote, ReadOnlyMemory<byte> datagram);
}

public sealed record Snet2InboundDispatch(
    string SenderKey,
    string PlayerId,
    IPEndPoint RemoteEndPoint,
    int BucketId,
    uint SessionId,
    List<Snet2Tlv> Payloads);

public sealed class Snet2ServerSession
{
    public required uint SessionId { get; init; }
    public required string PlayerId { get; set; }
    public required string SessionToken { get; set; }
    public required IPEndPoint EndPoint { get; set; }
    public required byte[] ClientEdPublicKey { get; init; }
    public required Snet2PacketCipher Cipher { get; init; }
    public required Snet2Caps NegotiatedCaps { get; init; }
    public required byte[] ClientAuthHash { get; init; }
    public required byte[] ServerHelloPacket { get; init; }
    public string PeerKey => PeerKeyOf(PlayerId);
    public static string PeerKeyOf(string playerId) => "snet2:" + playerId;
    public ulong HighestRecvSeq;
    public long RateWindowStartMs;
    public int RatePackets;
    public AntiReplayWindow256 Replay { get; } = new();
    public Snet2ReliableChannel Lane0 { get; } = new(0);
    public Snet2ReliableChannel Lane1 { get; } = new(1);
    public int BucketId { get; set; }
    public ulong NextSendSeq;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// SNET2 authenticated encrypted UDP server transport:
/// 4-step handshake (Cookie anti-amp + Ed25519 + X25519 + ServerIdentity), ChaCha20-Poly1305 or AES-GCM,
/// 256-packet anti-replay, reliable lanes, QPC clock echo, Routing Buckets, and join-burst pacing.
/// </summary>
public sealed partial class Snet2ServerTransport
{
    private readonly byte[] _serverEdSeed;
    private readonly byte[] _serverEdPub;
    private readonly Snet2CookieAuthority _cookies = new();
    private readonly Snet2NodeStore _nodes = new();
    private readonly ConcurrentDictionary<uint, Snet2ServerSession> _byId = new();
    private readonly ConcurrentDictionary<string, uint> _byPlayerId = new(StringComparer.OrdinalIgnoreCase);

    public long HandshakesCompleted;
    public long CookiesRejected;
    public long AeadDecryptFailures;
    public long ReplayRejected;
    public long SessionsRejected;
    public long RateLimited;

    public Snet2ServerTransport(string identityKeyPath)
    {
        (_serverEdSeed, _serverEdPub) = Snet2Ed25519.LoadOrCreateIdentity(identityKeyPath);
    }

    public Snet2ServerTransport(byte[] fixedEdSeed32)
    {
        _serverEdSeed = fixedEdSeed32.ToArray();
        _serverEdPub = Snet2Ed25519.GetPublicKey(_serverEdSeed);
    }

    public ReadOnlySpan<byte> ServerPublicKey => _serverEdPub;
    public byte[] SignAsServer(byte[] message) => Snet2Ed25519.Sign(_serverEdSeed, message);
    public Snet2NodeStore Nodes => _nodes;

    /// <summary>Decides which sessions exist. While null, every handshake is refused.</summary>
    public ISnet2SessionAuthority? Authority { get; set; }

    /// <summary>Routing bucket for a player that connects. Defaults to the last one stored.</summary>
    public Func<string, int>? InitialBucket { get; set; }
    public int ActiveSessionCount => _byId.Count;

    public bool TryHandlePacket(
        IPEndPoint remote,
        ReadOnlySpan<byte> raw,
        ISnet2PacketSink sink,
        long nowMs,
        DateTimeOffset nowUtc,
        out Snet2InboundDispatch? dispatch)
    {
        dispatch = null;
        if (!Snet2Wire.IsSnet2Packet(raw) || raw.Length < 4)
            return false;

        var kind = (Snet2PacketKind)raw[2];
        switch (kind)
        {
            case Snet2PacketKind.ClientHello:
                HandleClientHello(remote, raw, sink, nowUtc);
                return true;
            case Snet2PacketKind.ClientAuth:
                HandleClientAuth(remote, raw, sink, nowMs, nowUtc, out dispatch);
                return true;
            case Snet2PacketKind.EncryptedData:
            case Snet2PacketKind.EncryptedDataAes:
                HandleEncryptedData(remote, raw, sink, nowMs, nowUtc, out dispatch);
                return true;
            default:
                return true;
        }
    }

    /// <summary>
    /// What the server closes its packets with, for the sessions that agreed on it; the others stay on ChaCha20.
    /// Each packet says which one it uses, so a change takes effect with the next one and the client follows it.
    /// </summary>
    public Snet2Cipher PreferredCipher { get; set; }

    public void SendToSession(Snet2ServerSession session, ISnet2PacketSink sink, IReadOnlyList<Snet2Tlv> tlvs, long nowMs, bool critical = false)
    {
        if (tlvs.Count == 0) return;
        byte[] pkt = session.Cipher.Seal(session.SessionId, Interlocked.Increment(ref session.NextSendSeq), tlvs, PreferredCipher);
        if (_nodes.TryConsumeEgressBudget(session.PlayerId, pkt.Length, nowMs, critical))
            sink.SendRaw(session.EndPoint, pkt);
    }

    public void SendReliableToSession(Snet2ServerSession session, ISnet2PacketSink sink, byte tag, byte[] payload, long nowMs)
    {
        session.Lane0.EnqueueSend(tag, payload);
        FlushReliable(session, sink, nowMs);
    }

    /// <summary>
    /// The entity registry is on. It sends many more reliable messages, so lanes stay bounded and big packets
    /// are split. While it is off, both work exactly as they did before the registry existed.
    /// </summary>
    public bool EntityTraffic { get; set; }

    private Snet2ReliableChannel Lane(Snet2ServerSession session)
    {
        session.Lane0.Bounded = EntityTraffic;
        return session.Lane0;
    }

    public void FlushReliable(Snet2ServerSession session, ISnet2PacketSink sink, long nowMs) =>
        SendPacked(session, sink, Lane(session).PollOutgoingFrames(nowMs, 16), nowMs, critical: true);

    /// <summary>Lane 1 is only for scripts: a long message there never delays the ones of the world.</summary>
    public void FlushScripts(Snet2ServerSession session, ISnet2PacketSink sink, long nowMs)
    {
        foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(session.Lane1.PollOutgoingFrames(nowMs, 16)))
            SendToSession(session, sink, packet, nowMs, critical: true);
    }

    /// <summary>Splits the messages so that no datagram has to be fragmented on the way.</summary>
    public void SendPacked(Snet2ServerSession session, ISnet2PacketSink sink, IReadOnlyList<Snet2Tlv> tlvs, long nowMs, bool critical)
    {
        if (!EntityTraffic) { SendToSession(session, sink, tlvs, nowMs, critical); return; }
        foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(tlvs)) SendToSession(session, sink, packet, nowMs, critical);
    }

    public void PumpMaintenance(ISnet2PacketSink sink, long nowMs)
    {
        foreach (Snet2ServerSession sess in _byId.Values)
        {
            List<Snet2Tlv> frames = Lane(sess).PollOutgoingFrames(nowMs, 12);
            List<(byte Tag, byte[] Payload)> drained = _nodes.DrainJoinBurstTick(sess.PlayerId);
            foreach (var item in drained)
                frames.Add(new Snet2Tlv(item.Tag, item.Payload));
            SendPacked(sess, sink, frames, nowMs, critical: true);
            FlushScripts(sess, sink, nowMs);
        }
    }

    public bool TryGetSessionByPlayerId(string playerId, out Snet2ServerSession? sess)
    {
        sess = null;
        return _byPlayerId.TryGetValue(playerId, out uint sid) && _byId.TryGetValue(sid, out sess);
    }

    public IEnumerable<Snet2ServerSession> GetAllSessions() => _byId.Values;

    private void HandleEncryptedData(
        IPEndPoint remote,
        ReadOnlySpan<byte> raw,
        ISnet2PacketSink sink,
        long nowMs,
        DateTimeOffset nowUtc,
        out Snet2InboundDispatch? dispatch)
    {
        dispatch = null;
        if (raw.Length < Snet2Wire.EncryptedHeaderSize + 16) return;

        uint sid = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(4, 4));
        ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(raw.Slice(8, 8));
        if (!_byId.TryGetValue(sid, out Snet2ServerSession? sess))
            return;

        if (!sess.Replay.CanAccept(seq))
        {
            Interlocked.Increment(ref ReplayRejected);
            return;
        }

        if (!sess.Cipher.TryOpen(raw, out byte[] plain))
        {
            Interlocked.Increment(ref AeadDecryptFailures);
            return;
        }

        sess.Replay.RecordAccepted(seq);
        if (nowMs - sess.RateWindowStartMs >= 1000)
        {
            sess.RateWindowStartMs = nowMs;
            sess.RatePackets = 0;
        }
        if (++sess.RatePackets > MaxPacketsPerSessionPerSecond)
        {
            Interlocked.Increment(ref RateLimited);
            return;
        }

        // Only the newest packet may move the session to another address: a delayed copy must not.
        if (seq > sess.HighestRecvSeq)
        {
            sess.HighestRecvSeq = seq;
            sess.EndPoint = remote;
        }
        sess.LastSeenUtc = nowUtc;

        List<Snet2Tlv> incoming = Snet2Wire.ParseTlvs(plain);
        var delivered = new List<Snet2Tlv>(incoming.Count);
        var replyTlvs = new List<Snet2Tlv>();
        Snet2Tlv? ackTlv = null, scriptAck = null;
        bool ponged = false;

        foreach (Snet2Tlv tlv in incoming)
        {
            if (tlv.Tag == (byte)Snet2Tag.Ping)
            {
                if (ponged || tlv.Payload.Length < 8) continue;
                ponged = true;
                long clientQpc = BinaryPrimitives.ReadInt64LittleEndian(tlv.Payload);
                byte[] pong = new byte[16];
                BinaryPrimitives.WriteInt64LittleEndian(pong.AsSpan(0, 8), clientQpc);
                BinaryPrimitives.WriteInt64LittleEndian(pong.AsSpan(8, 8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                replyTlvs.Add(new Snet2Tlv((byte)Snet2Tag.Pong, pong));
            }
            else if (tlv.Tag == (byte)Snet2Tag.ReliableAck)
            {
                sess.Lane0.OnIncomingAck(tlv.Payload, nowMs);  // each lane only looks at its own
                sess.Lane1.OnIncomingAck(tlv.Payload, nowMs);
            }
            else if (tlv.Tag == (byte)Snet2Tag.ReliableFrame)
            {
                bool script = tlv.Payload.Length > 0 && tlv.Payload[0] == Snet2ScriptWire.Lane;
                var ordered = (script ? sess.Lane1 : Lane(sess)).OnIncomingFrame(tlv.Payload, out Snet2Tlv ack);
                if (script) scriptAck = ack; else ackTlv = ack; // cumulative: the last one covers the whole datagram
                foreach (var (innerTag, innerPayload) in ordered)
                    delivered.Add(new Snet2Tlv(innerTag, innerPayload));
            }
            else
            {
                delivered.Add(tlv);
            }
        }

        if (ackTlv is { } lastAck) replyTlvs.Add(lastAck);
        if (scriptAck is { } lastScriptAck) replyTlvs.Add(lastScriptAck);
        if (replyTlvs.Count > 0)
            SendToSession(sess, sink, replyTlvs, nowMs, critical: true);

        dispatch = new Snet2InboundDispatch(sess.PeerKey, sess.PlayerId, remote, sess.BucketId, sess.SessionId, delivered);
    }
}
