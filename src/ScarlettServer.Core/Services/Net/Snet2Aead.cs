using System.Buffers.Binary;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Clean-room RFC 8439 ChaCha20-Poly1305 AEAD and HKDF-SHA256 session key schedule.
/// </summary>
public static class Snet2Aead
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Rotl32(uint v, int n) => (v << n) | (v >> (32 - n));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void QuarterRound(Span<uint> x, int a, int b, int c, int d)
    {
        x[a] += x[b]; x[d] = Rotl32(x[d] ^ x[a], 16);
        x[c] += x[d]; x[b] = Rotl32(x[b] ^ x[c], 12);
        x[a] += x[b]; x[d] = Rotl32(x[d] ^ x[a], 8);
        x[c] += x[d]; x[b] = Rotl32(x[b] ^ x[c], 7);
    }

    public static void ChaCha20Block(ReadOnlySpan<byte> key32, uint counter, ReadOnlySpan<byte> nonce12, Span<byte> out64)
    {
        Span<uint> st = stackalloc uint[16];
        Span<uint> wk = stackalloc uint[16];
        st[0] = 0x61707865u;
        st[1] = 0x3320646eu;
        st[2] = 0x79622d32u;
        st[3] = 0x6b206574u;
        for (int i = 0; i < 8; i++)
            st[4 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key32.Slice(i * 4, 4));
        st[12] = counter;
        st[13] = BinaryPrimitives.ReadUInt32LittleEndian(nonce12.Slice(0, 4));
        st[14] = BinaryPrimitives.ReadUInt32LittleEndian(nonce12.Slice(4, 4));
        st[15] = BinaryPrimitives.ReadUInt32LittleEndian(nonce12.Slice(8, 4));

        st.CopyTo(wk);
        for (int r = 0; r < 10; r++)
        {
            QuarterRound(wk, 0, 4, 8, 12);
            QuarterRound(wk, 1, 5, 9, 13);
            QuarterRound(wk, 2, 6, 10, 14);
            QuarterRound(wk, 3, 7, 11, 15);
            QuarterRound(wk, 0, 5, 10, 15);
            QuarterRound(wk, 1, 6, 11, 12);
            QuarterRound(wk, 2, 7, 8, 13);
            QuarterRound(wk, 3, 4, 9, 14);
        }
        for (int i = 0; i < 16; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(out64.Slice(i * 4, 4), wk[i] + st[i]);
    }

    public static void ChaCha20Xor(
        ReadOnlySpan<byte> key32,
        uint initialCounter,
        ReadOnlySpan<byte> nonce12,
        ReadOnlySpan<byte> input,
        Span<byte> output)
    {
        Span<byte> block = stackalloc byte[64];
        int offset = 0;
        uint counter = initialCounter;
        while (offset < input.Length)
        {
            ChaCha20Block(key32, counter++, nonce12, block);
            int take = Math.Min(64, input.Length - offset);
            for (int i = 0; i < take; i++)
                output[offset + i] = (byte)(input[offset + i] ^ block[i]);
            offset += take;
        }
        CryptographicOperations.ZeroMemory(block);
    }

    public static byte[] Seal(
        ReadOnlySpan<byte> key32,
        ReadOnlySpan<byte> nonce12,
        ReadOnlySpan<byte> aad,
        ReadOnlySpan<byte> plaintext)
    {
        byte[] sealedBody = new byte[plaintext.Length + 16];
        plaintext.CopyTo(sealedBody);
        SealInPlace(key32, nonce12, aad, sealedBody.AsSpan(0, plaintext.Length), sealedBody.AsSpan(plaintext.Length, 16));
        return sealedBody;
    }

    public static void SealInPlace(
        ReadOnlySpan<byte> key32,
        ReadOnlySpan<byte> nonce12,
        ReadOnlySpan<byte> aad,
        Span<byte> body,
        Span<byte> tag16)
    {
        Span<byte> otKey = stackalloc byte[64];
        ChaCha20Block(key32, 0, nonce12, otKey);
        ChaCha20Xor(key32, 1, nonce12, body, body);
        Snet2Poly1305.Tag(otKey[..32], aad, body, tag16);
        CryptographicOperations.ZeroMemory(otKey);
    }

    public static bool TryOpen(
        ReadOnlySpan<byte> key32,
        ReadOnlySpan<byte> nonce12,
        ReadOnlySpan<byte> aad,
        ReadOnlySpan<byte> cipherAndTag,
        out byte[] plaintext)
    {
        plaintext = Array.Empty<byte>();
        if (cipherAndTag.Length < 16)
            return false;

        int cipherLen = cipherAndTag.Length - 16;
        ReadOnlySpan<byte> cipher = cipherAndTag[..cipherLen];
        ReadOnlySpan<byte> tag = cipherAndTag.Slice(cipherLen, 16);

        Span<byte> otKey = stackalloc byte[64];
        Span<byte> expectedTag = stackalloc byte[16];
        ChaCha20Block(key32, 0, nonce12, otKey);
        Snet2Poly1305.Tag(otKey[..32], aad, cipher, expectedTag);
        bool ok = CryptographicOperations.FixedTimeEquals(expectedTag, tag);
        CryptographicOperations.ZeroMemory(otKey);
        if (!ok)
            return false;

        plaintext = new byte[cipherLen];
        ChaCha20Xor(key32, 1, nonce12, cipher, plaintext);
        return true;
    }

    public static void BuildNonce12(ReadOnlySpan<byte> dirIv4, ulong seq, Span<byte> nonce12)
    {
        dirIv4[..4].CopyTo(nonce12[..4]);
        BinaryPrimitives.WriteUInt64LittleEndian(nonce12.Slice(4, 8), seq);
    }

    public static Snet2SessionKeys DeriveSessionKeys(ReadOnlySpan<byte> sharedSecret32, ReadOnlySpan<byte> transcriptHash32)
    {
        byte[] prk = HMACSHA256.HashData(transcriptHash32, sharedSecret32);
        return new Snet2SessionKeys(
            ExpandHkdfSha256(prk, "snet2-c2s-key", transcriptHash32, 32),
            ExpandHkdfSha256(prk, "snet2-s2c-key", transcriptHash32, 32),
            ExpandHkdfSha256(prk, "snet2-c2s-iv", transcriptHash32, 4),
            ExpandHkdfSha256(prk, "snet2-s2c-iv", transcriptHash32, 4),
            ExpandHkdfSha256(prk, "snet2-c2s-aes", transcriptHash32, 32),
            ExpandHkdfSha256(prk, "snet2-s2c-aes", transcriptHash32, 32));
    }

    private static byte[] ExpandHkdfSha256(ReadOnlySpan<byte> prk, string label, ReadOnlySpan<byte> context, int len)
    {
        byte[] prefix = System.Text.Encoding.ASCII.GetBytes(label);
        byte[] msg = new byte[prefix.Length + context.Length + 1];
        prefix.CopyTo(msg, 0);
        context.CopyTo(msg.AsSpan(prefix.Length));
        msg[^1] = 1;
        byte[] okm = HMACSHA256.HashData(prk, msg);
        return len == 32 ? okm : okm[..len];
    }
}

/// <summary>AES-GCM never shares a key with ChaCha20, so both can count packets with the same sequence.</summary>
public sealed record Snet2SessionKeys(byte[] C2SKey, byte[] S2CKey, byte[] C2SIv, byte[] S2CIv, byte[] C2SAesKey, byte[] S2CAesKey);

public sealed class Snet2CookieAuthority
{
    private const long BucketSeconds = 30;
    private readonly object _gate = new();
    private byte[] _currentSecret = RandomNumberGenerator.GetBytes(32);
    private byte[] _previousSecret = RandomNumberGenerator.GetBytes(32);
    private long _bucketIndex = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / BucketSeconds;

    public byte[] IssueCookie(IPEndPoint remote, ReadOnlySpan<byte> clientNonce16, DateTimeOffset nowUtc)
    {
        long bucket = RotateIfNeeded(nowUtc);
        return ComputeCookie(_currentSecret, remote, clientNonce16, bucket);
    }

    public bool ValidateCookie(
        IPEndPoint remote,
        ReadOnlySpan<byte> clientNonce16,
        ReadOnlySpan<byte> cookie32,
        DateTimeOffset nowUtc)
    {
        if (clientNonce16.Length != 16 || cookie32.Length != 32)
            return false;

        long bucket = RotateIfNeeded(nowUtc);
        byte[] cur = ComputeCookie(_currentSecret, remote, clientNonce16, bucket);
        if (CryptographicOperations.FixedTimeEquals(cur, cookie32))
            return true;

        byte[] prevCurrent = ComputeCookie(_currentSecret, remote, clientNonce16, bucket - 1);
        if (CryptographicOperations.FixedTimeEquals(prevCurrent, cookie32))
            return true;

        byte[] prevSecret = ComputeCookie(_previousSecret, remote, clientNonce16, bucket - 1);
        return CryptographicOperations.FixedTimeEquals(prevSecret, cookie32);
    }

    private long RotateIfNeeded(DateTimeOffset nowUtc)
    {
        long bucket = nowUtc.ToUnixTimeSeconds() / BucketSeconds;
        lock (_gate)
        {
            if (bucket > _bucketIndex)
            {
                _previousSecret = _currentSecret;
                _currentSecret = RandomNumberGenerator.GetBytes(32);
                _bucketIndex = bucket;
            }
            return bucket;
        }
    }

    private static byte[] ComputeCookie(byte[] secret, IPEndPoint ep, ReadOnlySpan<byte> clientNonce16, long bucket)
    {
        byte[] ipBytes = ep.Address.GetAddressBytes();
        byte[] msg = new byte[ipBytes.Length + 2 + 16 + 8];
        ipBytes.CopyTo(msg, 0);
        BinaryPrimitives.WriteUInt16BigEndian(msg.AsSpan(ipBytes.Length, 2), (ushort)ep.Port);
        clientNonce16.CopyTo(msg.AsSpan(ipBytes.Length + 2, 16));
        BinaryPrimitives.WriteInt64LittleEndian(msg.AsSpan(ipBytes.Length + 18, 8), bucket);
        return HMACSHA256.HashData(secret, msg);
    }
}

/// <summary>
/// 256-packet sliding anti-replay window. Must call RecordAccepted ONLY after AEAD passes.
/// </summary>
public sealed class AntiReplayWindow256
{
    private ulong _highestSeq;
    private readonly ulong[] _words = new ulong[4];
    private bool _hasAny;

    public bool CanAccept(ulong seq)
    {
        if (!_hasAny)
            return true;
        if (seq > _highestSeq)
            return true;

        ulong diff = _highestSeq - seq;
        if (diff >= 256UL)
            return false;

        int word = (int)(diff >> 6);
        int bit = (int)(diff & 63UL);
        return (_words[word] & (1UL << bit)) == 0;
    }

    public void RecordAccepted(ulong seq)
    {
        if (!_hasAny)
        {
            _hasAny = true;
            _highestSeq = seq;
            _words[0] = 1UL;
            return;
        }

        if (seq > _highestSeq)
        {
            ulong shift = seq - _highestSeq;
            if (shift >= 256UL)
            {
                Array.Clear(_words);
            }
            else
            {
                ShiftLeftWords((int)shift);
            }
            _highestSeq = seq;
            _words[0] |= 1UL;
            return;
        }

        ulong diff = _highestSeq - seq;
        if (diff < 256UL)
            _words[(int)(diff >> 6)] |= 1UL << (int)(diff & 63UL);
    }

    private void ShiftLeftWords(int shift)
    {
        int wordShift = shift >> 6;
        int bitShift = shift & 63;
        for (int i = 3; i >= 0; i--)
        {
            int src = i - wordShift;
            ulong val = (src >= 0) ? _words[src] << bitShift : 0UL;
            if (bitShift != 0 && src - 1 >= 0)
                val |= _words[src - 1] >> (64 - bitShift);
            _words[i] = val;
        }
    }
}
