using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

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
    public required Snet2SessionKeys Keys { get; init; }
    public required Snet2Caps NegotiatedCaps { get; init; }
    public AntiReplayWindow256 Replay { get; } = new();
    public Snet2ReliableChannel Lane0 { get; } = new(0);
    public Snet2ReliableChannel Lane1 { get; } = new(1);
    public int BucketId { get; set; }
    public ulong NextSendSeq;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// SNET2 authenticated encrypted UDP server transport:
/// 4-step handshake (Cookie anti-amp + Ed25519 + X25519 + ServerIdentity), ChaCha20-Poly1305 AEAD,
/// 256-packet anti-replay, reliable lanes, QPC clock echo, Routing Buckets, and join-burst pacing.
/// </summary>
public sealed class Snet2ServerTransport
{
    private readonly byte[] _serverEdSeed;
    private readonly byte[] _serverEdPub;
    private readonly Snet2CookieAuthority _cookies = new();
    private readonly Snet2NodeStore _nodes = new();
    private readonly ConcurrentDictionary<uint, Snet2ServerSession> _byId = new();
    private readonly ConcurrentDictionary<string, uint> _byEndpoint = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, uint> _byPlayerId = new(StringComparer.OrdinalIgnoreCase);
    private uint _nextSessionId = 0x520001u;

    public long HandshakesCompleted;
    public long CookiesRejected;
    public long AeadDecryptFailures;
    public long ReplayRejected;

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
    public Snet2NodeStore Nodes => _nodes;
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
                HandleEncryptedData(remote, raw, sink, nowMs, nowUtc, out dispatch);
                return true;
            default:
                return true;
        }
    }

    public void SendToSession(Snet2ServerSession session, ISnet2PacketSink sink, IReadOnlyList<Snet2Tlv> tlvs, long nowMs, bool critical = false)
    {
        if (tlvs.Count == 0) return;
        byte[] pkt = Snet2Wire.SealEncryptedPacket(
            session.SessionId,
            Interlocked.Increment(ref session.NextSendSeq),
            session.Keys.S2CIv,
            session.Keys.S2CKey,
            tlvs);
        if (_nodes.TryConsumeEgressBudget(session.PlayerId, pkt.Length, nowMs, critical))
            sink.SendRaw(session.EndPoint, pkt);
    }

    public void SendReliableToSession(Snet2ServerSession session, ISnet2PacketSink sink, byte tag, byte[] payload, long nowMs)
    {
        session.Lane0.EnqueueSend(tag, payload);
        List<Snet2Tlv> frames = session.Lane0.PollOutgoingFrames(nowMs, 16);
        if (frames.Count > 0)
            SendToSession(session, sink, frames, nowMs, critical: true);
    }

    public void PumpMaintenance(ISnet2PacketSink sink, long nowMs)
    {
        foreach (Snet2ServerSession sess in _byId.Values)
        {
            List<Snet2Tlv> frames = sess.Lane0.PollOutgoingFrames(nowMs, 12);
            List<(byte Tag, byte[] Payload)> drained = _nodes.DrainJoinBurstTick(sess.PlayerId);
            foreach (var item in drained)
                frames.Add(new Snet2Tlv(item.Tag, item.Payload));
            if (frames.Count > 0)
                SendToSession(sess, sink, frames, nowMs, critical: true);
        }
    }

    public bool TryGetSessionByPlayerId(string playerId, out Snet2ServerSession? sess)
    {
        sess = null;
        return _byPlayerId.TryGetValue(playerId, out uint sid) && _byId.TryGetValue(sid, out sess);
    }

    public IEnumerable<Snet2ServerSession> GetAllSessions() => _byId.Values;

    public void RemoveStaleSessions(TimeSpan maxIdle, DateTimeOffset nowUtc)
    {
        DateTimeOffset cutoff = nowUtc - maxIdle;
        foreach (var kv in _byId)
        {
            if (kv.Value.LastSeenUtc < cutoff && _byId.TryRemove(kv.Key, out Snet2ServerSession? removed))
            {
                _byEndpoint.TryRemove(removed.EndPoint.ToString(), out _);
                _byPlayerId.TryRemove(removed.PlayerId, out _);
                _nodes.RemovePlayer(removed.PlayerId);
            }
        }
    }

    private void HandleClientHello(IPEndPoint remote, ReadOnlySpan<byte> raw, ISnet2PacketSink sink, DateTimeOffset nowUtc)
    {
        if (!Snet2Wire.TryParseClientHello(raw, out ushort minP, out ushort maxP, out byte[] nonce16, out _))
            return;
        if (maxP < Snet2Wire.MinSupportedProtocol || minP > Snet2Wire.CurrentProtocol)
            return;

        ushort chosen = Math.Min(maxP, Snet2Wire.CurrentProtocol);
        byte[] cookie = _cookies.IssueCookie(remote, nonce16, nowUtc);
        sink.SendRaw(remote, Snet2Wire.BuildServerChallenge(chosen, nonce16, cookie));
    }

    private void HandleClientAuth(
        IPEndPoint remote,
        ReadOnlySpan<byte> raw,
        ISnet2PacketSink sink,
        long nowMs,
        DateTimeOffset nowUtc,
        out Snet2InboundDispatch? dispatch)
    {
        dispatch = null;
        if (!Snet2Wire.TryParseClientAuth(
                raw, out ushort chosen, out byte[] nonce16, out byte[] cookie32,
                out byte[] clientXPub, out byte[] clientEdPub, out Snet2Caps reqCaps,
                out string playerId, out string sessionToken, out _))
        {
            return;
        }

        if (!_cookies.ValidateCookie(remote, nonce16, cookie32, nowUtc))
        {
            Interlocked.Increment(ref CookiesRejected);
            return;
        }

        if (chosen < Snet2Wire.MinSupportedProtocol || chosen > Snet2Wire.CurrentProtocol || string.IsNullOrWhiteSpace(playerId))
            return;

        byte[] clientAuthHash = System.Security.Cryptography.SHA256.HashData(raw);
        (byte[] srvXPriv, byte[] srvXPub) = Snet2Field25519.GenerateX25519KeyPair();
        byte[] shared = Snet2Field25519.X25519ScalarMult(srvXPriv, clientXPub);
        CryptographicOperations.ZeroMemory(srvXPriv);

        uint sid = Interlocked.Increment(ref _nextSessionId);
        Snet2Caps caps = reqCaps & Snet2Caps.AllImplemented;
        byte[] helloPkt = Snet2Wire.BuildServerHello(
            chosen, sid, caps, nonce16, srvXPub, _serverEdPub, clientAuthHash, _serverEdSeed, out byte[] fullHash);
        Snet2SessionKeys keys = Snet2Aead.DeriveSessionKeys(shared, fullHash);
        CryptographicOperations.ZeroMemory(shared);

        int existingBucket = _nodes.GetPlayerBucket(playerId);
        var sess = new Snet2ServerSession
        {
            SessionId = sid,
            PlayerId = playerId,
            SessionToken = sessionToken,
            EndPoint = remote,
            ClientEdPublicKey = clientEdPub,
            Keys = keys,
            NegotiatedCaps = caps,
            BucketId = existingBucket,
            LastSeenUtc = nowUtc,
        };

        if (_byPlayerId.TryRemove(playerId, out uint oldSid))
            _byId.TryRemove(oldSid, out _);
        _byId[sid] = sess;
        _byPlayerId[playerId] = sid;
        _byEndpoint[remote.ToString()] = sid;
        Interlocked.Increment(ref HandshakesCompleted);

        sink.SendRaw(remote, helloPkt);

        List<(byte Tag, byte[] Payload)> burst = _nodes.QueueJoinSnapshots(playerId, existingBucket);
        var initTlvs = new List<Snet2Tlv>(burst.Count + 1)
        {
            new((byte)Snet2Tag.BucketAssign, Snet2NodeCodecs.EncodeBucketAssign(new Snet2BucketAssign(existingBucket, "", -1, -1)))
        };
        foreach (var item in burst)
            initTlvs.Add(new Snet2Tlv(item.Tag, item.Payload));
        if (initTlvs.Count > 0)
            SendToSession(sess, sink, initTlvs, nowMs, critical: true);

        dispatch = new Snet2InboundDispatch(remote.ToString(), playerId, remote, existingBucket, sid, new List<Snet2Tlv>());
    }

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

        Span<byte> nonce = stackalloc byte[12];
        Snet2Aead.BuildNonce12(sess.Keys.C2SIv, seq, nonce);
        if (!Snet2Aead.TryOpen(sess.Keys.C2SKey, nonce, raw[..Snet2Wire.EncryptedHeaderSize], raw[Snet2Wire.EncryptedHeaderSize..], out byte[] plain))
        {
            Interlocked.Increment(ref AeadDecryptFailures);
            return;
        }

        sess.Replay.RecordAccepted(seq);
        sess.EndPoint = remote;
        sess.LastSeenUtc = nowUtc;
        _byEndpoint[remote.ToString()] = sid;

        List<Snet2Tlv> incoming = Snet2Wire.ParseTlvs(plain);
        var delivered = new List<Snet2Tlv>(incoming.Count);
        var replyTlvs = new List<Snet2Tlv>();

        foreach (Snet2Tlv tlv in incoming)
        {
            if (tlv.Tag == (byte)Snet2Tag.Ping && tlv.Payload.Length >= 8)
            {
                long clientQpc = BinaryPrimitives.ReadInt64LittleEndian(tlv.Payload);
                byte[] pong = new byte[16];
                BinaryPrimitives.WriteInt64LittleEndian(pong.AsSpan(0, 8), clientQpc);
                BinaryPrimitives.WriteInt64LittleEndian(pong.AsSpan(8, 8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                replyTlvs.Add(new Snet2Tlv((byte)Snet2Tag.Pong, pong));
            }
            else if (tlv.Tag == (byte)Snet2Tag.ReliableAck)
            {
                sess.Lane0.OnIncomingAck(tlv.Payload, nowMs);
            }
            else if (tlv.Tag == (byte)Snet2Tag.ReliableFrame)
            {
                var ordered = sess.Lane0.OnIncomingFrame(tlv.Payload, out Snet2Tlv ack);
                replyTlvs.Add(ack);
                foreach (var (innerTag, innerPayload) in ordered)
                    delivered.Add(new Snet2Tlv(innerTag, innerPayload));
            }
            else
            {
                delivered.Add(tlv);
            }
        }

        if (replyTlvs.Count > 0)
            SendToSession(sess, sink, replyTlvs, nowMs, critical: true);

        dispatch = new Snet2InboundDispatch(remote.ToString(), sess.PlayerId, remote, sess.BucketId, sess.SessionId, delivered);
    }
}
