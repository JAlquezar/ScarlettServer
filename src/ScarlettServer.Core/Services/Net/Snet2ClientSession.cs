using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Socket-free SNET2 client state machine used by simulated players, the load harness and tests.
/// </summary>
public sealed class Snet2ClientSession(string playerId, string sessionToken, byte[] sessionSeed32)
{
    private readonly byte[] _edPub = Snet2Ed25519.GetPublicKey(sessionSeed32);
    private byte[] _nonce16 = RandomNumberGenerator.GetBytes(16);
    private (byte[] Priv, byte[] Pub) _x = Snet2Field25519.GenerateX25519KeyPair();
    private byte[] _authHash = [];
    private byte[]? _pinnedServerKey;
    private Snet2SessionKeys? _keys;
    private AntiReplayWindow256 _replay = new();
    private ulong _nextSendSeq;

    public string PlayerId => playerId;
    public byte[] PublicKey => _edPub;
    public uint SessionId { get; private set; }
    public Snet2Caps NegotiatedCaps { get; private set; }
    public Snet2ReliableChannel Lane0 { get; private set; } = new(0);
    public bool IsConnected => _keys is not null;

    public byte[] BuildHello() =>
        Snet2Wire.BuildClientHello(Snet2Wire.MinSupportedProtocol, Snet2Wire.CurrentProtocol, _nonce16, "managed");

    public void Restart()
    {
        _nonce16 = RandomNumberGenerator.GetBytes(16);
        _x = Snet2Field25519.GenerateX25519KeyPair();
        _authHash = [];
        _keys = null;
        _replay = new AntiReplayWindow256();
        _nextSendSeq = 0;
        Lane0 = new Snet2ReliableChannel(0);
    }

    /// <summary>Consumes one datagram. Returns delivered messages; packets to send back go to <paramref name="replies"/>.</summary>
    public List<Snet2Tlv> OnDatagram(ReadOnlySpan<byte> raw, long nowMs, List<byte[]> replies)
    {
        var delivered = new List<Snet2Tlv>();
        if (!Snet2Wire.IsSnet2Packet(raw)) return delivered;
        switch ((Snet2PacketKind)raw[2])
        {
            case Snet2PacketKind.ServerChallenge when raw.Length >= 54 && !IsConnected:
                OnChallenge(raw, replies);
                break;
            case Snet2PacketKind.ServerHello when raw.Length >= 190 && !IsConnected:
                OnServerHello(raw);
                break;
            case Snet2PacketKind.EncryptedData when _keys is not null && raw.Length >= Snet2Wire.EncryptedHeaderSize + 16:
                OnEncrypted(raw, _keys, nowMs, replies, delivered);
                break;
        }
        return delivered;
    }

    public byte[] Seal(IReadOnlyList<Snet2Tlv> tlvs)
    {
        if (_keys is null) throw new InvalidOperationException("SNET2 session is not established.");
        return Snet2Wire.SealEncryptedPacket(SessionId, ++_nextSendSeq, _keys.C2SIv, _keys.C2SKey, tlvs);
    }

    /// <summary>Packets with the reliable messages that are due: new ones and the ones not acknowledged in time.</summary>
    public List<byte[]> SealReliableDue(long nowMs)
    {
        var packets = new List<byte[]>();
        if (_keys is null) return packets;
        foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(Lane0.PollOutgoingFrames(nowMs))) packets.Add(Seal(packet));
        return packets;
    }

    private void OnChallenge(ReadOnlySpan<byte> raw, List<byte[]> replies)
    {
        if (!raw.Slice(6, 16).SequenceEqual(_nonce16)) return;
        ushort chosen = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2));
        byte[] auth = Snet2Wire.BuildClientAuth(
            chosen, _nonce16, raw.Slice(22, 32), _x.Pub, _edPub, Snet2Caps.AllImplemented, sessionSeed32, playerId, sessionToken);
        _authHash = SHA256.HashData(auth);
        replies.Add(auth);
    }

    private void OnServerHello(ReadOnlySpan<byte> raw)
    {
        ReadOnlySpan<byte> body = raw[..126];
        ReadOnlySpan<byte> serverKey = raw.Slice(62, 32);
        if (!raw.Slice(14, 16).SequenceEqual(_nonce16) || !raw.Slice(94, 32).SequenceEqual(_authHash)) return;
        if (!Snet2Ed25519.Verify(serverKey, body, raw.Slice(126, 64))) return;
        if (_pinnedServerKey is not null && !serverKey.SequenceEqual(_pinnedServerKey)) return;
        _pinnedServerKey = serverKey.ToArray();

        SessionId = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(6, 4));
        NegotiatedCaps = (Snet2Caps)BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(10, 4));
        byte[] shared = Snet2Field25519.X25519ScalarMult(_x.Priv, raw.Slice(30, 32));
        _keys = Snet2Aead.DeriveSessionKeys(shared, SHA256.HashData(body));
        CryptographicOperations.ZeroMemory(shared);
    }

    private void OnEncrypted(
        ReadOnlySpan<byte> raw, Snet2SessionKeys keys, long nowMs, List<byte[]> replies, List<Snet2Tlv> delivered)
    {
        ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(raw.Slice(8, 8));
        if (!_replay.CanAccept(seq)) return;
        Span<byte> nonce = stackalloc byte[12];
        Snet2Aead.BuildNonce12(keys.S2CIv, seq, nonce);
        if (!Snet2Aead.TryOpen(keys.S2CKey, nonce, raw[..Snet2Wire.EncryptedHeaderSize], raw[Snet2Wire.EncryptedHeaderSize..], out byte[] plain))
            return;
        _replay.RecordAccepted(seq);

        Snet2Tlv? ack = null;
        foreach (Snet2Tlv tlv in Snet2Wire.ParseTlvs(plain))
        {
            if (tlv.Tag == (byte)Snet2Tag.ReliableAck)
                Lane0.OnIncomingAck(tlv.Payload, nowMs);
            else if (tlv.Tag == (byte)Snet2Tag.ReliableFrame)
            {
                List<(byte Tag, byte[] Payload)> ordered = Lane0.OnIncomingFrame(tlv.Payload, out Snet2Tlv frameAck);
                foreach (var (tag, payload) in ordered) delivered.Add(new Snet2Tlv(tag, payload));
                ack = frameAck;
            }
            else
                delivered.Add(tlv);
        }
        if (ack is { } last) replies.Add(Seal([last]));
    }
}
