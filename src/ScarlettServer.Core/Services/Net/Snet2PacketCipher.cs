using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>What protects the data packets of a session once it is open.</summary>
public enum Snet2Cipher
{
    /// <summary>The one that every client has.</summary>
    ChaCha20 = 0,
    /// <summary>The one of the system, that uses the instructions of the processor. Only between two sides that announced it.</summary>
    AesGcm = 1,
}

/// <summary>
/// Closes the packets of one side of a session and opens the ones of the other side. Each cipher has its own packet
/// kind and its own keys, so the server can go from one to the other without a new handshake.
/// </summary>
public sealed class Snet2PacketCipher
{
    public const int TagSize = 16;

    private readonly byte[] _sealKey, _openKey, _sealIv, _openIv;
    // Freed by their own handles when the session is forgotten: another thread may still be sending with them.
    private readonly AesGcm? _sealAes, _openAes;

    public Snet2PacketCipher(Snet2SessionKeys keys, Snet2Caps caps, bool isServer)
    {
        (_sealKey, _openKey) = isServer ? (keys.S2CKey, keys.C2SKey) : (keys.C2SKey, keys.S2CKey);
        (_sealIv, _openIv) = isServer ? (keys.S2CIv, keys.C2SIv) : (keys.C2SIv, keys.S2CIv);
        if (!caps.HasFlag(Snet2Caps.AesGcm) || !IsAesAvailable) return;
        _sealAes = new AesGcm(isServer ? keys.S2CAesKey : keys.C2SAesKey, TagSize);
        _openAes = new AesGcm(isServer ? keys.C2SAesKey : keys.S2CAesKey, TagSize);
    }

    public static bool IsAesAvailable => AesGcm.IsSupported;

    /// <summary>Both sides announced AES-GCM.</summary>
    public bool HasAes => _sealAes is not null;

    /// <summary>One data packet with these messages. Without an agreement on AES-GCM it is always ChaCha20.</summary>
    public byte[] Seal(uint sessionId, ulong sequence, IReadOnlyList<Snet2Tlv> tlvs, Snet2Cipher cipher)
    {
        AesGcm? aes = cipher == Snet2Cipher.AesGcm ? _sealAes : null;
        byte[] packet = Snet2Wire.LayOutDataPacket(
            aes is null ? Snet2PacketKind.EncryptedData : Snet2PacketKind.EncryptedDataAes, sessionId, sequence, tlvs, TagSize);
        ReadOnlySpan<byte> header = packet.AsSpan(0, Snet2Wire.EncryptedHeaderSize);
        Span<byte> body = packet.AsSpan(Snet2Wire.EncryptedHeaderSize, packet.Length - Snet2Wire.EncryptedHeaderSize - TagSize);
        Span<byte> tag = packet.AsSpan(packet.Length - TagSize);
        Span<byte> nonce = stackalloc byte[12];
        Snet2Aead.BuildNonce12(_sealIv, sequence, nonce);
        if (aes is null) Snet2Aead.SealInPlace(_sealKey, nonce, header, body, tag);
        else lock (aes) aes.Encrypt(nonce, body, body, tag, header);
        return packet;
    }

    /// <summary>Opens a data packet of either kind. False when it was altered or when its cipher was not agreed.</summary>
    public bool TryOpen(ReadOnlySpan<byte> packet, out byte[] plain)
    {
        plain = [];
        if (packet.Length < Snet2Wire.EncryptedHeaderSize + TagSize) return false;
        ReadOnlySpan<byte> header = packet[..Snet2Wire.EncryptedHeaderSize];
        ReadOnlySpan<byte> sealedBody = packet[Snet2Wire.EncryptedHeaderSize..];
        Span<byte> nonce = stackalloc byte[12];
        Snet2Aead.BuildNonce12(_openIv, BinaryPrimitives.ReadUInt64LittleEndian(packet[8..]), nonce);
        switch ((Snet2PacketKind)packet[2])
        {
            case Snet2PacketKind.EncryptedData:
                return Snet2Aead.TryOpen(_openKey, nonce, header, sealedBody, out plain);
            case Snet2PacketKind.EncryptedDataAes when _openAes is { } aes:
                byte[] opened = new byte[sealedBody.Length - TagSize];
                try
                {
                    lock (aes) aes.Decrypt(nonce, sealedBody[..^TagSize], sealedBody[^TagSize..], opened, header);
                }
                catch (AuthenticationTagMismatchException)
                {
                    return false;
                }
                plain = opened;
                return true;
            default:
                return false;
        }
    }
}
