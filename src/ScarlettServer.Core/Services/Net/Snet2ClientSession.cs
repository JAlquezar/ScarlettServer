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
    private Snet2PacketCipher? _cipher;
    private ulong _newestReceived;
    private AntiReplayWindow256 _replay = new();
    private ulong _nextSendSeq;

    public string PlayerId => playerId;
    public byte[] PublicKey => _edPub;
    public uint SessionId { get; private set; }
    public Snet2Caps NegotiatedCaps { get; private set; }
    public Snet2ReliableChannel Lane0 { get; private set; } = new(0);
    /// <summary>The one of the scripts. The server uses it only with clients that answered its offer.</summary>
    public Snet2ReliableChannel Lane1 { get; private set; } = new(1);
    public bool IsConnected => _cipher is not null;
    /// <summary>What it asks for. A client older than AES-GCM does not announce it.</summary>
    public Snet2Caps RequestedCaps { get; init; } = DefaultCaps;
    public static Snet2Caps DefaultCaps => Snet2Caps.AllImplemented | (Snet2PacketCipher.IsAesAvailable ? Snet2Caps.AesGcm : Snet2Caps.None);
    /// <summary>The cipher of the newest packet of the server: this side answers with the same one.</summary>
    public Snet2Cipher Cipher { get; private set; }
    /// <summary>Data packets of the server that arrived, and the highest number among them. The rest were lost on the way.</summary>
    public long PacketsReceived { get; private set; }
    public ulong NewestReceived => _newestReceived;

    public byte[] BuildHello() =>
        Snet2Wire.BuildClientHello(Snet2Wire.MinSupportedProtocol, Snet2Wire.CurrentProtocol, _nonce16, "managed");

    public void Restart()
    {
        _nonce16 = RandomNumberGenerator.GetBytes(16);
        _x = Snet2Field25519.GenerateX25519KeyPair();
        _authHash = [];
        _cipher = null;
        Cipher = Snet2Cipher.ChaCha20;
        _newestReceived = 0;
        PacketsReceived = 0;
        _replay = new AntiReplayWindow256();
        _nextSendSeq = 0;
        Lane0 = new Snet2ReliableChannel(0);
        Lane1 = new Snet2ReliableChannel(1);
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
            case Snet2PacketKind.EncryptedData or Snet2PacketKind.EncryptedDataAes
                when _cipher is not null && raw.Length >= Snet2Wire.EncryptedHeaderSize + Snet2PacketCipher.TagSize:
                OnEncrypted(raw, _cipher, nowMs, replies, delivered);
                break;
        }
        return delivered;
    }

    public byte[] Seal(IReadOnlyList<Snet2Tlv> tlvs)
    {
        if (_cipher is null) throw new InvalidOperationException("SNET2 session is not established.");
        return _cipher.Seal(SessionId, ++_nextSendSeq, tlvs, Cipher);
    }

    /// <summary>Packets with the reliable messages that are due: new ones and the ones not acknowledged in time.</summary>
    public List<byte[]> SealReliableDue(long nowMs)
    {
        var packets = new List<byte[]>();
        if (_cipher is null) return packets;
        foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram([.. Lane0.PollOutgoingFrames(nowMs), .. Lane1.PollOutgoingFrames(nowMs)])) packets.Add(Seal(packet));
        return packets;
    }

    private void OnChallenge(ReadOnlySpan<byte> raw, List<byte[]> replies)
    {
        if (!raw.Slice(6, 16).SequenceEqual(_nonce16)) return;
        ushort chosen = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2));
        byte[] auth = Snet2Wire.BuildClientAuth(
            chosen, _nonce16, raw.Slice(22, 32), _x.Pub, _edPub, RequestedCaps, sessionSeed32, playerId, sessionToken);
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
        _cipher = new Snet2PacketCipher(Snet2Aead.DeriveSessionKeys(shared, SHA256.HashData(body)), NegotiatedCaps, isServer: false);
        CryptographicOperations.ZeroMemory(shared);
    }

    private void OnEncrypted(
        ReadOnlySpan<byte> raw, Snet2PacketCipher cipher, long nowMs, List<byte[]> replies, List<Snet2Tlv> delivered)
    {
        ulong seq = BinaryPrimitives.ReadUInt64LittleEndian(raw.Slice(8, 8));
        if (!_replay.CanAccept(seq) || !cipher.TryOpen(raw, out byte[] plain)) return;
        _replay.RecordAccepted(seq);
        PacketsReceived++;
        if (seq > _newestReceived)
        {
            _newestReceived = seq;
            Cipher = (Snet2PacketKind)raw[2] == Snet2PacketKind.EncryptedDataAes ? Snet2Cipher.AesGcm : Snet2Cipher.ChaCha20;
        }

        Snet2Tlv? ack = null, scriptAck = null;
        foreach (Snet2Tlv tlv in Snet2Wire.ParseTlvs(plain))
        {
            if (tlv.Tag == (byte)Snet2Tag.ReliableAck)
            {
                Lane0.OnIncomingAck(tlv.Payload, nowMs);
                Lane1.OnIncomingAck(tlv.Payload, nowMs);
            }
            else if (tlv.Tag == (byte)Snet2Tag.ReliableFrame)
            {
                bool script = tlv.Payload.Length > 0 && tlv.Payload[0] == Snet2ScriptWire.Lane;
                List<(byte Tag, byte[] Payload)> ordered = (script ? Lane1 : Lane0).OnIncomingFrame(tlv.Payload, out Snet2Tlv frameAck);
                foreach (var (tag, payload) in ordered) delivered.Add(new Snet2Tlv(tag, payload));
                if (script) scriptAck = frameAck; else ack = frameAck;
            }
            else
                delivered.Add(tlv);
        }
        if (ack is { } last) replies.Add(Seal([last]));
        if (scriptAck is { } lastScript) replies.Add(Seal([lastScript]));
    }
}
