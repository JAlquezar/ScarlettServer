using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Clean-room constant-time GF(2^255 - 19) field arithmetic (16 limbs of 16 bits)
/// and RFC 7748 X25519 Elliptic Curve Diffie-Hellman key exchange. Zero third-party code.
/// </summary>
public static class Snet2Field25519
{
    internal static readonly long[] FeZero = new long[16];
    internal static readonly long[] FeOne = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    // -121665 / 121666 mod (2^255 - 19)
    internal static readonly long[] CurveD =
    [
        0x78a3, 0x1359, 0x4dca, 0x75eb, 0xd8ab, 0x4141, 0x0a4d, 0x0070,
        0xe898, 0x7779, 0x4079, 0x8cc7, 0xfe73, 0x2b6f, 0x6cee, 0x5203
    ];

    // 2 * d mod (2^255 - 19)
    internal static readonly long[] CurveD2 =
    [
        0xf159, 0x26b2, 0x9b94, 0xebd6, 0xb156, 0x8283, 0x149a, 0x00e0,
        0xd130, 0xeef3, 0x80f2, 0x198e, 0xfce7, 0x56df, 0xd9dc, 0x2406
    ];

    // 121665 = 0x1db41
    private static readonly long[] X25519A24 =
    [
        0xdb41, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
    ];

    // sqrt(-1) = 2^((p - 1) / 4) mod p
    internal static readonly long[] SqrtM1 =
    [
        0xa0b0, 0x4a0e, 0x1b27, 0xc4ee, 0xe478, 0xad2f, 0x1806, 0x2f43,
        0xd7a7, 0x3dfb, 0x0099, 0x2b4d, 0xdf0b, 0x4fc1, 0x2480, 0x2b83
    ];

    public static void Unpack(long[] o, ReadOnlySpan<byte> n)
    {
        for (int i = 0; i < 16; i++)
            o[i] = n[2 * i] + ((long)n[2 * i + 1] << 8);
        o[15] &= 0x7fff;
    }

    public static void Carry(long[] o)
    {
        for (int i = 0; i < 16; i++)
        {
            o[i] += 1L << 16;
            long c = o[i] >> 16;
            o[(i + 1) * ((i < 15) ? 1 : 0)] += c - 1 + 37 * (c - 1) * (i == 15 ? 1 : 0);
            o[i] -= c << 16;
        }
    }

    public static void Pack(Span<byte> o, long[] n)
    {
        long[] t = new long[16];
        long[] m = new long[16];
        Array.Copy(n, t, 16);
        Carry(t);
        Carry(t);
        Carry(t);
        for (int j = 0; j < 2; j++)
        {
            m[0] = t[0] - 0xffed;
            for (int i = 1; i < 15; i++)
            {
                m[i] = t[i] - 0xffff - ((m[i - 1] >> 16) & 1);
                m[i - 1] &= 0xffff;
            }
            m[15] = t[15] - 0x7fff - ((m[14] >> 16) & 1);
            long b = (m[15] >> 16) & 1;
            m[14] &= 0xffff;
            CSwap(t, m, (int)(1 - b));
        }
        for (int i = 0; i < 16; i++)
        {
            o[2 * i] = (byte)(t[i] & 0xff);
            o[2 * i + 1] = (byte)(t[i] >> 8);
        }
    }

    public static void CSwap(long[] p, long[] q, int bit)
    {
        long c = ~(long)(bit - 1);
        for (int i = 0; i < 16; i++)
        {
            long t = c & (p[i] ^ q[i]);
            p[i] ^= t;
            q[i] ^= t;
        }
    }

    public static void Add(long[] o, long[] a, long[] b)
    {
        for (int i = 0; i < 16; i++) o[i] = a[i] + b[i];
    }

    public static void Sub(long[] o, long[] a, long[] b)
    {
        for (int i = 0; i < 16; i++) o[i] = a[i] - b[i];
    }

    public static void Mul(long[] o, long[] a, long[] b)
    {
        long[] t = new long[31];
        for (int i = 0; i < 16; i++)
            for (int j = 0; j < 16; j++)
                t[i + j] += a[i] * b[j];
        for (int i = 0; i < 15; i++)
            t[i] += 38 * t[i + 16];
        for (int i = 0; i < 16; i++)
            o[i] = t[i];
        Carry(o);
        Carry(o);
    }

    public static void Sqr(long[] o, long[] a) => Mul(o, a, a);

    public static void Inv(long[] o, long[] i)
    {
        long[] c = new long[16];
        Array.Copy(i, c, 16);
        for (int a = 253; a >= 0; a--)
        {
            Sqr(c, c);
            if (a != 2 && a != 4)
                Mul(c, c, i);
        }
        Array.Copy(c, o, 16);
    }

    public static void Pow22523(long[] o, long[] i)
    {
        long[] c = new long[16];
        Array.Copy(i, c, 16);
        for (int a = 250; a >= 0; a--)
        {
            Sqr(c, c);
            if (a != 1)
                Mul(c, c, i);
        }
        Array.Copy(c, o, 16);
    }

    public static void Copy(long[] dst, long[] src) => Array.Copy(src, dst, 16);

    public static int Neq(long[] a, long[] b)
    {
        Span<byte> pa = stackalloc byte[32];
        Span<byte> pb = stackalloc byte[32];
        Pack(pa, a);
        Pack(pb, b);
        int diff = 0;
        for (int i = 0; i < 32; i++) diff |= pa[i] ^ pb[i];
        return (1 & ((diff - 1) >> 8)) ^ 1;
    }

    public static int Parity(long[] a)
    {
        Span<byte> d = stackalloc byte[32];
        Pack(d, a);
        return d[0] & 1;
    }

    /// <summary>
    /// RFC 7748 X25519 scalar multiplication: out32 = scalar32 * uCoord32.
    /// </summary>
    public static byte[] X25519ScalarMult(ReadOnlySpan<byte> scalar32, ReadOnlySpan<byte> uCoord32)
    {
        if (scalar32.Length != 32) throw new ArgumentException("X25519 scalar must be 32 bytes.", nameof(scalar32));
        if (uCoord32.Length != 32) throw new ArgumentException("X25519 u-coordinate must be 32 bytes.", nameof(uCoord32));

        Span<byte> z = stackalloc byte[32];
        scalar32.CopyTo(z);
        z[0] &= 248;
        z[31] &= 127;
        z[31] |= 64;

        long[] x = new long[16];
        Unpack(x, uCoord32);
        long[] a = new long[16];
        long[] b = new long[16];
        long[] c = new long[16];
        long[] d = new long[16];
        long[] e = new long[16];
        long[] f = new long[16];
        Array.Copy(x, b, 16);
        a[0] = 1;
        c[0] = 0;
        d[0] = 1;

        for (int i = 254; i >= 0; i--)
        {
            int r = (z[i >> 3] >> (i & 7)) & 1;
            CSwap(a, b, r);
            CSwap(c, d, r);
            Add(e, a, c);
            Sub(a, a, c);
            Add(c, b, d);
            Sub(b, b, d);
            Sqr(d, e);
            Sqr(f, a);
            Mul(a, c, a);
            Mul(c, b, e);
            Add(e, a, c);
            Sub(a, a, c);
            Sqr(b, a);
            Sub(c, d, f);
            Mul(a, c, X25519A24);
            Add(a, a, d);
            Mul(c, c, a);
            Mul(a, d, f);
            Mul(d, b, x);
            Sqr(b, e);
            CSwap(a, b, r);
            CSwap(c, d, r);
        }

        Inv(c, c);
        Mul(a, a, c);
        byte[] result = new byte[32];
        Pack(result, a);
        return result;
    }

    public static byte[] X25519GetPublicKey(ReadOnlySpan<byte> privateKey32)
    {
        Span<byte> basePoint = stackalloc byte[32];
        basePoint[0] = 9;
        return X25519ScalarMult(privateKey32, basePoint);
    }

    public static (byte[] PrivateKey, byte[] PublicKey) GenerateX25519KeyPair()
    {
        byte[] priv = RandomNumberGenerator.GetBytes(32);
        return (priv, X25519GetPublicKey(priv));
    }
}
