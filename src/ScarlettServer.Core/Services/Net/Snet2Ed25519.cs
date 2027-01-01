using System.IO;
using System.Numerics;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Clean-room RFC 8032 Ed25519 digital signatures using extended twisted Edwards coordinates
/// over Snet2Field25519 and persistent server_identity.key management. Zero third-party code.
/// </summary>
public static class Snet2Ed25519
{
    // Basepoint B (X, Y) in GF(2^255 - 19)
    private static readonly long[] BaseX =
    [
        0xd51a, 0x8f25, 0x2d60, 0xc956, 0xa7b2, 0x9525, 0xc760, 0x692c,
        0xdc5c, 0xfdd6, 0xe231, 0xc0a4, 0x53fe, 0xcd6e, 0x36d3, 0x2169
    ];

    private static readonly long[] BaseY =
    [
        0x6658, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666,
        0x6666, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666, 0x6666
    ];

    // Curve subgroup order L = 2^252 + 27742317777372353535851937790883648493
    private static readonly BigInteger OrderL =
        (BigInteger.One << 252) + BigInteger.Parse("27742317777372353535851937790883648493");

    private sealed class ExtPoint
    {
        public readonly long[] X = new long[16];
        public readonly long[] Y = new long[16];
        public readonly long[] Z = new long[16];
        public readonly long[] T = new long[16];
    }

    private static ExtPoint NeutralPoint()
    {
        var p = new ExtPoint();
        p.Y[0] = 1;
        p.Z[0] = 1;
        return p;
    }

    private static ExtPoint BasePoint()
    {
        var p = new ExtPoint();
        Snet2Field25519.Copy(p.X, BaseX);
        Snet2Field25519.Copy(p.Y, BaseY);
        p.Z[0] = 1;
        Snet2Field25519.Mul(p.T, p.X, p.Y);
        return p;
    }

    private static void AddPoints(ExtPoint p, ExtPoint q)
    {
        long[] a = new long[16];
        long[] b = new long[16];
        long[] c = new long[16];
        long[] d = new long[16];
        long[] e = new long[16];
        long[] f = new long[16];
        long[] g = new long[16];
        long[] h = new long[16];
        long[] t = new long[16];

        Snet2Field25519.Sub(a, p.Y, p.X);
        Snet2Field25519.Sub(t, q.Y, q.X);
        Snet2Field25519.Mul(a, a, t);

        Snet2Field25519.Add(b, p.X, p.Y);
        Snet2Field25519.Add(t, q.X, q.Y);
        Snet2Field25519.Mul(b, b, t);

        Snet2Field25519.Mul(c, p.T, q.T);
        Snet2Field25519.Mul(c, c, Snet2Field25519.CurveD2);

        Snet2Field25519.Mul(d, p.Z, q.Z);
        Snet2Field25519.Add(d, d, d);

        Snet2Field25519.Sub(e, b, a);
        Snet2Field25519.Sub(f, d, c);
        Snet2Field25519.Add(g, d, c);
        Snet2Field25519.Add(h, b, a);

        Snet2Field25519.Mul(p.X, e, f);
        Snet2Field25519.Mul(p.Y, g, h);
        Snet2Field25519.Mul(p.T, e, h);
        Snet2Field25519.Mul(p.Z, f, g);
    }

    private static void CSwapPoints(ExtPoint p, ExtPoint q, int bit)
    {
        Snet2Field25519.CSwap(p.X, q.X, bit);
        Snet2Field25519.CSwap(p.Y, q.Y, bit);
        Snet2Field25519.CSwap(p.Z, q.Z, bit);
        Snet2Field25519.CSwap(p.T, q.T, bit);
    }

    private static ExtPoint ScalarMult(ExtPoint q, ReadOnlySpan<byte> scalar32)
    {
        ExtPoint p = NeutralPoint();
        ExtPoint n = new ExtPoint();
        Snet2Field25519.Copy(n.X, q.X);
        Snet2Field25519.Copy(n.Y, q.Y);
        Snet2Field25519.Copy(n.Z, q.Z);
        Snet2Field25519.Copy(n.T, q.T);

        for (int i = 255; i >= 0; i--)
        {
            int b = (scalar32[i >> 3] >> (i & 7)) & 1;
            CSwapPoints(p, n, b);
            AddPoints(n, p);
            AddPoints(p, p);
            CSwapPoints(p, n, b);
        }
        return p;
    }

    private static byte[] EncodePoint(ExtPoint p)
    {
        long[] zi = new long[16];
        long[] tx = new long[16];
        long[] ty = new long[16];
        Snet2Field25519.Inv(zi, p.Z);
        Snet2Field25519.Mul(tx, p.X, zi);
        Snet2Field25519.Mul(ty, p.Y, zi);
        byte[] r = new byte[32];
        Snet2Field25519.Pack(r, ty);
        r[31] ^= (byte)(Snet2Field25519.Parity(tx) << 7);
        return r;
    }

    private static bool TryDecodePoint(ReadOnlySpan<byte> enc32, out ExtPoint point)
    {
        point = NeutralPoint();
        if (enc32.Length != 32) return false;

        long[] t = new long[16];
        long[] chk = new long[16];
        long[] num = new long[16];
        long[] den = new long[16];
        long[] den2 = new long[16];
        long[] den4 = new long[16];
        long[] den6 = new long[16];

        point.Z[0] = 1;
        Snet2Field25519.Unpack(point.Y, enc32);
        Snet2Field25519.Sqr(num, point.Y);
        Snet2Field25519.Mul(den, num, Snet2Field25519.CurveD);
        Snet2Field25519.Sub(num, num, point.Z);
        Snet2Field25519.Add(den, point.Z, den);

        Snet2Field25519.Sqr(den2, den);
        Snet2Field25519.Sqr(den4, den2);
        Snet2Field25519.Mul(den6, den4, den2);
        Snet2Field25519.Mul(t, den6, num);
        Snet2Field25519.Mul(t, t, den);

        Snet2Field25519.Pow22523(t, t);
        Snet2Field25519.Mul(t, t, num);
        Snet2Field25519.Mul(t, t, den);
        Snet2Field25519.Mul(t, t, den);
        Snet2Field25519.Mul(point.X, t, den);

        Snet2Field25519.Sqr(chk, point.X);
        Snet2Field25519.Mul(chk, chk, den);
        if (Snet2Field25519.Neq(chk, num) != 0)
            Snet2Field25519.Mul(point.X, point.X, Snet2Field25519.SqrtM1);

        Snet2Field25519.Sqr(chk, point.X);
        Snet2Field25519.Mul(chk, chk, den);
        if (Snet2Field25519.Neq(chk, num) != 0)
            return false;

        int wantSign = (enc32[31] >> 7) & 1;
        if (Snet2Field25519.Parity(point.X) == (1 - wantSign))
            Snet2Field25519.Sub(point.X, Snet2Field25519.FeZero, point.X);

        Snet2Field25519.Mul(point.T, point.X, point.Y);
        return true;
    }

    private static byte[] ReduceScalarModL(ReadOnlySpan<byte> leBytes)
    {
        BigInteger v = new(leBytes, isUnsigned: true, isBigEndian: false);
        v %= OrderL;
        byte[] raw = v.ToByteArray(isUnsigned: true, isBigEndian: false);
        byte[] out32 = new byte[32];
        Array.Copy(raw, 0, out32, 0, Math.Min(32, raw.Length));
        return out32;
    }

    private static void ExpandSeed(ReadOnlySpan<byte> seed32, out byte[] clampedScalar, out byte[] prefix32)
    {
        if (seed32.Length != 32) throw new ArgumentException("Ed25519 seed must be 32 bytes.", nameof(seed32));
        byte[] d = SHA512.HashData(seed32);
        d[0] &= 248;
        d[31] &= 127;
        d[31] |= 64;
        clampedScalar = d[..32];
        prefix32 = d[32..64];
    }

    public static byte[] GetPublicKey(ReadOnlySpan<byte> seed32)
    {
        ExpandSeed(seed32, out byte[] a, out _);
        return EncodePoint(ScalarMult(BasePoint(), a));
    }

    public static (byte[] Seed, byte[] PublicKey) GenerateKeyPair()
    {
        byte[] seed = RandomNumberGenerator.GetBytes(32);
        return (seed, GetPublicKey(seed));
    }

    public static byte[] Sign(ReadOnlySpan<byte> seed32, ReadOnlySpan<byte> message)
    {
        ExpandSeed(seed32, out byte[] aBytes, out byte[] prefix);
        byte[] pub = EncodePoint(ScalarMult(BasePoint(), aBytes));

        byte[] rBuf = new byte[32 + message.Length];
        prefix.CopyTo(rBuf, 0);
        message.CopyTo(rBuf.AsSpan(32));
        byte[] rScalar = ReduceScalarModL(SHA512.HashData(rBuf));

        byte[] rEnc = EncodePoint(ScalarMult(BasePoint(), rScalar));

        byte[] hBuf = new byte[64 + message.Length];
        rEnc.CopyTo(hBuf, 0);
        pub.CopyTo(hBuf, 32);
        message.CopyTo(hBuf.AsSpan(64));
        byte[] kScalar = ReduceScalarModL(SHA512.HashData(hBuf));

        BigInteger rInt = new(rScalar, isUnsigned: true, isBigEndian: false);
        BigInteger kInt = new(kScalar, isUnsigned: true, isBigEndian: false);
        BigInteger aInt = new(aBytes, isUnsigned: true, isBigEndian: false);
        BigInteger sInt = (rInt + kInt * aInt) % OrderL;

        byte[] sRaw = sInt.ToByteArray(isUnsigned: true, isBigEndian: false);
        byte[] sig = new byte[64];
        rEnc.CopyTo(sig, 0);
        Array.Copy(sRaw, 0, sig, 32, Math.Min(32, sRaw.Length));
        return sig;
    }

    public static bool Verify(ReadOnlySpan<byte> publicKey32, ReadOnlySpan<byte> message, ReadOnlySpan<byte> signature64)
    {
        if (publicKey32.Length != 32 || signature64.Length != 64)
            return false;

        BigInteger sInt = new(signature64[32..64], isUnsigned: true, isBigEndian: false);
        if (sInt >= OrderL)
            return false;

        if (!TryDecodePoint(publicKey32, out ExtPoint aPoint))
            return false;

        byte[] hBuf = new byte[64 + message.Length];
        signature64[..32].CopyTo(hBuf.AsSpan(0));
        publicKey32.CopyTo(hBuf.AsSpan(32));
        message.CopyTo(hBuf.AsSpan(64));
        byte[] kScalar = ReduceScalarModL(SHA512.HashData(hBuf));

        // Negate A so [S]B + [k](-A) == R
        Snet2Field25519.Sub(aPoint.X, Snet2Field25519.FeZero, aPoint.X);
        Snet2Field25519.Sub(aPoint.T, Snet2Field25519.FeZero, aPoint.T);

        ExtPoint lhs = ScalarMult(BasePoint(), signature64[32..64]);
        ExtPoint rhs = ScalarMult(aPoint, kScalar);
        AddPoints(lhs, rhs);
        byte[] checkR = EncodePoint(lhs);
        return CryptographicOperations.FixedTimeEquals(checkR, signature64[..32]);
    }

    public static (byte[] Seed, byte[] PublicKey) LoadOrCreateIdentity(string keyFilePath)
    {
        if (File.Exists(keyFilePath))
        {
            byte[] raw = File.ReadAllBytes(keyFilePath);
            if (raw.Length == 32)
                return (raw, GetPublicKey(raw));
            string txt = System.Text.Encoding.UTF8.GetString(raw).Trim();
            if (txt.Length == 64 && txt.All(char.IsAsciiHexDigit))
            {
                byte[] seed = Convert.FromHexString(txt);
                return (seed, GetPublicKey(seed));
            }
            DataFile.Damaged(keyFilePath, "it is not a key");
        }

        string? dir = Path.GetDirectoryName(keyFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        byte[] created = RandomNumberGenerator.GetBytes(32);
        string tmp = keyFilePath + ".tmp";
        File.WriteAllBytes(tmp, created);
        File.Move(tmp, keyFilePath, overwrite: true);
        return (created, GetPublicKey(created));
    }
}
