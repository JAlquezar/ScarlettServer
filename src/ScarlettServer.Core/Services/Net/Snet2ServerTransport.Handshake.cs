using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>Handshake and session lifetime of the SNET2 server transport.</summary>
public sealed partial class Snet2ServerTransport
{
    /// <summary>Above the busiest legitimate client (an area host sending traffic, voice and movement).</summary>
    public const int MaxPacketsPerSessionPerSecond = 1200;

    private static readonly TimeSpan ConsumedAuthLifetime = TimeSpan.FromSeconds(120);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _consumedAuths = new(StringComparer.Ordinal);

    /// <summary>Closes idle sessions and returns the ones removed.</summary>
    public IReadOnlyList<Snet2ServerSession> RemoveStaleSessions(TimeSpan maxIdle, DateTimeOffset nowUtc)
    {
        foreach (var kv in _consumedAuths)
            if (nowUtc - kv.Value > ConsumedAuthLifetime) _consumedAuths.TryRemove(kv.Key, out _);

        DateTimeOffset cutoff = nowUtc - maxIdle;
        var removed = new List<Snet2ServerSession>();
        foreach (Snet2ServerSession sess in _byId.Values)
            if (sess.LastSeenUtc < cutoff && CloseSession(sess)) removed.Add(sess);
        return removed;
    }

    public bool CloseSession(Snet2ServerSession session)
    {
        if (!_byId.TryRemove(session.SessionId, out _)) return false;
        // A newer session of the same player keeps its own index entry and state.
        if (_byPlayerId.TryRemove(new KeyValuePair<string, uint>(session.PlayerId, session.SessionId)))
            _nodes.RemovePlayer(session.PlayerId);
        return true;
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
        IPEndPoint remote, ReadOnlySpan<byte> raw, ISnet2PacketSink sink, long nowMs, DateTimeOffset nowUtc,
        out Snet2InboundDispatch? dispatch)
    {
        dispatch = null;
        if (!Snet2Wire.TryParseClientAuth(raw, out Snet2ClientAuth? auth))
            return;
        if (!_cookies.ValidateCookie(remote, auth.Nonce16, auth.Cookie32, nowUtc))
        {
            Interlocked.Increment(ref CookiesRejected);
            return;
        }
        if (auth.Protocol < Snet2Wire.MinSupportedProtocol || auth.Protocol > Snet2Wire.CurrentProtocol)
            return;

        ISnet2SessionAuthority? authority = Authority;
        if (authority is null
            || !authority.TryFindByReference(auth.SessionReference, out Snet2SessionGrant? grant)
            || !grant.HasKey
            || !string.Equals(grant.PlayerId, auth.PlayerId, StringComparison.Ordinal)
            || !CryptographicOperations.FixedTimeEquals(grant.SessionPublicKey, auth.ClientEdPub)
            || !Snet2Wire.VerifyClientAuthSignature(raw, auth))
        {
            Interlocked.Increment(ref SessionsRejected);
            return;
        }

        byte[] authHash = SHA256.HashData(raw);
        TryGetSessionByPlayerId(grant.PlayerId, out Snet2ServerSession? current);
        if (current is not null && current.ClientAuthHash.AsSpan().SequenceEqual(authHash))
        {
            // Duplicate or retransmission: repeat the answer, never open a second session.
            sink.SendRaw(remote, current.ServerHelloPacket);
            return;
        }
        if (!_consumedAuths.TryAdd(Convert.ToHexString(authHash), nowUtc))
            return;

        (byte[] srvXPriv, byte[] srvXPub) = Snet2Field25519.GenerateX25519KeyPair();
        byte[] shared = Snet2Field25519.X25519ScalarMult(srvXPriv, auth.ClientXPub);
        CryptographicOperations.ZeroMemory(srvXPriv);
        if (shared.AsSpan().IndexOfAnyExcept((byte)0) < 0)
            return;

        uint sid = NewSessionId();
        Snet2Caps caps = auth.RequestedCaps & (Snet2Caps.AllImplemented | Snet2Caps.EntityAuthority
            | (Snet2PacketCipher.IsAesAvailable ? Snet2Caps.AesGcm : Snet2Caps.None));
        byte[] helloPkt = Snet2Wire.BuildServerHello(
            auth.Protocol, sid, caps, auth.Nonce16, srvXPub, _serverEdPub, authHash, _serverEdSeed, out byte[] fullHash);
        var cipher = new Snet2PacketCipher(Snet2Aead.DeriveSessionKeys(shared, fullHash), caps, isServer: true);
        CryptographicOperations.ZeroMemory(shared);

        int bucket = InitialBucket?.Invoke(grant.PlayerId) ?? _nodes.GetPlayerBucket(grant.PlayerId);
        var sess = new Snet2ServerSession
        {
            SessionId = sid,
            PlayerId = grant.PlayerId,
            SessionToken = grant.Token,
            EndPoint = remote,
            ClientEdPublicKey = auth.ClientEdPub,
            ClientAuthHash = authHash,
            ServerHelloPacket = helloPkt,
            Cipher = cipher,
            NegotiatedCaps = caps,
            BucketId = bucket,
            LastSeenUtc = nowUtc,
        };

        // The grant proves this is the same identity, so it may replace its own previous session.
        if (current is not null) _byId.TryRemove(current.SessionId, out _);
        _byId[sid] = sess;
        _byPlayerId[grant.PlayerId] = sid;
        if (!authority.IsActive(grant.Token, touch: false))
        {
            CloseSession(sess); // revoked while the handshake was running
            return;
        }
        Interlocked.Increment(ref HandshakesCompleted);
        sink.SendRaw(remote, helloPkt);

        var assign = new Snet2BucketAssign(bucket, "", -1, -1);
        _nodes.SetPlayerBucket(grant.PlayerId, assign);
        var initTlvs = new List<Snet2Tlv> { new((byte)Snet2Tag.BucketAssign, Snet2NodeCodecs.EncodeBucketAssign(assign)) };
        foreach (var item in _nodes.QueueJoinSnapshots(grant.PlayerId, bucket))
            initTlvs.Add(new Snet2Tlv(item.Tag, item.Payload));
        SendToSession(sess, sink, initTlvs, nowMs, critical: true);

        dispatch = new Snet2InboundDispatch(sess.PeerKey, grant.PlayerId, remote, bucket, sid, []);
    }

    private uint NewSessionId()
    {
        while (true)
        {
            uint sid = BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4));
            if (sid != 0 && !_byId.ContainsKey(sid)) return sid;
        }
    }
}
