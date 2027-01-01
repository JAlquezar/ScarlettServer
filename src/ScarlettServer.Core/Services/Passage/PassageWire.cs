using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services.Passage;

public enum PassageKind : byte { Hello = 1, Cookie = 2, Welcome = 3, Data = 4, Opener = 5 }

/// <summary>Both directions of one passage, as the side that has them uses them.</summary>
public sealed record PassageKeys(byte[] SendKey, byte[] SendIv, byte[] ReceiveKey, byte[] ReceiveIv);

/// <summary>
/// The datagrams of the passage: the connections of the launcher go inside the port of the game, encrypted and with the server proven, so that a
/// server needs no other port open. They are apart from SNET2, with another first byte. The same class is in the launcher and in the server, with
/// the same example in the tests of both.
/// <code>
/// hello    F5 53 54 01, version, 16 at random, the key of this time (P-256, 64), cookie (32, zeros at first), zeros up to 1200
/// cookie   F5 53 54 02, version, the same 16, cookie (32). Shorter than the question: nobody can use the server to fill the line of another
/// welcome  F5 53 54 03, version, the same 16, number of the passage (4), its key of this time (64), the key of the server (32), signature (64)
/// data     F5 53 54 04, number of the passage (4), number of the packet (8), AES-256-GCM of the frames, tag (16)
/// opener   F5 53 54 05. Nobody reads it: it is so that the router of who sends it lets the other one in
/// </code>
/// </summary>
public static class PassageWire
{
    public const int DatagramBytes = 1200, HeaderBytes = 16, TagBytes = 16, NonceBytes = 16, CookieBytes = 32;
    public const int FrameBytes = DatagramBytes - HeaderBytes - TagBytes;
    private const byte Version = 1;
    private const int PointBytes = 64, HelloRead = 117, CookieLength = 53, WelcomeSigned = 121, WelcomeLength = 185;
    private static ReadOnlySpan<byte> SignedAs => "scarlett-passage-v1\0"u8;

    public static readonly byte[] Opener = [0xF5, 0x53, 0x54, (byte)PassageKind.Opener];

    public static bool IsPassage(ReadOnlySpan<byte> d) => d.Length >= 4 && d[0] == 0xF5 && d[1] == 0x53 && d[2] == 0x54;
    /// <summary>The ones that cost the server something before it knows who it is.</summary>
    public static bool IsHello(ReadOnlySpan<byte> d) => IsPassage(d) && d[3] == (byte)PassageKind.Hello;

    public static byte[] BuildHello(ReadOnlySpan<byte> nonce, ECDiffieHellman mine, ReadOnlySpan<byte> cookie)
    {
        byte[] d = Begin(DatagramBytes, PassageKind.Hello, nonce);
        WritePoint(mine, d.AsSpan(21, PointBytes));
        cookie.CopyTo(d.AsSpan(85, CookieBytes));
        return d;
    }

    /// <summary>What to answer to a hello that does not bring the cookie of its address, or null when it brings it.</summary>
    public static byte[]? CookieFor(ReadOnlySpan<byte> hello, IPEndPoint from, ReadOnlySpan<byte> secret, long nowMs)
    {
        long slot = nowMs / 30_000;
        ReadOnlySpan<byte> nonce = hello.Slice(5, NonceBytes), brought = hello.Slice(85, CookieBytes);
        byte[] right = Cookie(nonce, from, secret, slot);
        if (CryptographicOperations.FixedTimeEquals(brought, right) || CryptographicOperations.FixedTimeEquals(brought, Cookie(nonce, from, secret, slot - 1))) return null;
        byte[] d = Begin(CookieLength, PassageKind.Cookie, nonce);
        right.CopyTo(d, 21);
        return d;
    }

    public static bool IsRightHello(ReadOnlySpan<byte> d) => d.Length == DatagramBytes && IsHello(d) && d[4] == Version;

    public static bool TryReadCookie(ReadOnlySpan<byte> d, ReadOnlySpan<byte> nonce, out byte[] cookie)
    {
        bool right = IsAnswer(d, PassageKind.Cookie, CookieLength, nonce);
        cookie = right ? d.Slice(21, CookieBytes).ToArray() : [];
        return right;
    }

    /// <summary>The answer of the server, signed with its key, and the keys of the passage. Null when the key of the other one is not a right one.</summary>
    public static (byte[] Welcome, PassageKeys Keys)? Accept(ReadOnlySpan<byte> hello, uint id, ECDiffieHellman mine, ReadOnlySpan<byte> serverKey, Func<byte[], byte[]> sign)
    {
        byte[] d = Begin(WelcomeLength, PassageKind.Welcome, hello.Slice(5, NonceBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(21), id);
        WritePoint(mine, d.AsSpan(25, PointBytes));
        serverKey.CopyTo(d.AsSpan(89, 32));
        if (Agree(mine, hello.Slice(21, PointBytes)) is not { } shared) return null;
        sign(ToSign(hello, d)).CopyTo(d, WelcomeSigned);
        return (d, Derive(shared, hello, d, isServer: true));
    }

    /// <summary>The passage that a right welcome opens. The key of the server comes with it: who asked decides whether it is the one that it waited for.</summary>
    public static bool TryReadWelcome(
        ReadOnlySpan<byte> d, ReadOnlySpan<byte> hello, ECDiffieHellman mine, Func<byte[], byte[], byte[], bool> verify,
        out uint id, out string serverKeyHex, [NotNullWhen(true)] out PassageKeys? keys)
    {
        (id, serverKeyHex, keys) = (0, "", null);
        if (!IsAnswer(d, PassageKind.Welcome, WelcomeLength, hello.Slice(5, NonceBytes))) return false;
        byte[] serverKey = d.Slice(89, 32).ToArray();
        if (!verify(serverKey, ToSign(hello, d), d[WelcomeSigned..].ToArray()) || Agree(mine, d.Slice(25, PointBytes)) is not { } shared) return false;
        id = BinaryPrimitives.ReadUInt32LittleEndian(d[21..]);
        serverKeyHex = Convert.ToHexString(serverKey).ToLowerInvariant();
        keys = Derive(shared, hello, d, isServer: false);
        return true;
    }

    public static uint IdOf(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
    public static long NumberOf(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt64LittleEndian(data[8..]);

    /// <param name="packet">As long as the header, the frames and the tag.</param>
    public static void Seal(AesGcm cipher, ReadOnlySpan<byte> iv, uint id, long number, ReadOnlySpan<byte> frames, Span<byte> packet)
    {
        (packet[0], packet[1], packet[2], packet[3]) = (0xF5, 0x53, 0x54, (byte)PassageKind.Data);
        BinaryPrimitives.WriteUInt32LittleEndian(packet[4..], id);
        BinaryPrimitives.WriteInt64LittleEndian(packet[8..], number);
        Span<byte> nonce = stackalloc byte[12];
        NonceOf(iv, number, nonce);
        cipher.Encrypt(nonce, frames, packet.Slice(HeaderBytes, frames.Length), packet.Slice(HeaderBytes + frames.Length, TagBytes), packet[..HeaderBytes]);
    }

    /// <returns>How many bytes of frames there are, or -1 when it is not from the other side.</returns>
    public static int Open(AesGcm cipher, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> packet, Span<byte> frames)
    {
        int length = packet.Length - HeaderBytes - TagBytes;
        if (length < 1 || length > frames.Length) return -1;
        Span<byte> nonce = stackalloc byte[12];
        NonceOf(iv, NumberOf(packet), nonce);
        try { cipher.Decrypt(nonce, packet.Slice(HeaderBytes, length), packet[^TagBytes..], frames[..length], packet[..HeaderBytes]); }
        catch (CryptographicException) { return -1; }
        return length;
    }

    private static byte[] Begin(int length, PassageKind kind, ReadOnlySpan<byte> nonce)
    {
        var d = new byte[length];
        (d[0], d[1], d[2], d[3], d[4]) = (0xF5, 0x53, 0x54, (byte)kind, Version);
        nonce.CopyTo(d.AsSpan(5, NonceBytes));
        return d;
    }

    private static bool IsAnswer(ReadOnlySpan<byte> d, PassageKind kind, int length, ReadOnlySpan<byte> nonce) =>
        d.Length == length && IsPassage(d) && d[3] == (byte)kind && d[4] == Version && d.Slice(5, NonceBytes).SequenceEqual(nonce);

    private static byte[] Cookie(ReadOnlySpan<byte> nonce, IPEndPoint from, ReadOnlySpan<byte> secret, long slot) =>
        HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes($"{from}|{slot}|{Convert.ToHexString(nonce)}"));

    private static byte[] ToSign(ReadOnlySpan<byte> hello, ReadOnlySpan<byte> welcome) => [.. SignedAs, .. Transcript(hello, welcome)];

    private static byte[] Transcript(ReadOnlySpan<byte> hello, ReadOnlySpan<byte> welcome)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(hello[..HelloRead]);
        hash.AppendData(welcome[..WelcomeSigned]);
        return hash.GetHashAndReset();
    }

    private static PassageKeys Derive(byte[] shared, ReadOnlySpan<byte> hello, ReadOnlySpan<byte> welcome, bool isServer)
    {
        byte[] all = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 88, Transcript(hello, welcome), "scarlett-passage-v1 keys"u8.ToArray());
        CryptographicOperations.ZeroMemory(shared);
        (byte[] up, byte[] down, byte[] upIv, byte[] downIv) = (all[..32], all[32..64], all[64..76], all[76..88]);
        return isServer ? new(down, downIv, up, upIv) : new(up, upIv, down, downIv);
    }

    private static void WritePoint(ECDiffieHellman key, Span<byte> to)
    {
        ECPoint q = key.ExportParameters(false).Q;
        q.X.CopyTo(to);
        q.Y.CopyTo(to[32..]);
    }

    private static byte[]? Agree(ECDiffieHellman mine, ReadOnlySpan<byte> point)
    {
        try
        {
            using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = point[..32].ToArray(), Y = point[32..].ToArray() } });
            return mine.DeriveRawSecretAgreement(other.PublicKey);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return null; // not a point of the curve
        }
    }

    private static void NonceOf(ReadOnlySpan<byte> iv, long number, Span<byte> nonce)
    {
        iv.CopyTo(nonce);
        for (int i = 0; i < 8; i++) nonce[4 + i] ^= (byte)(number >> (8 * i));
    }
}
