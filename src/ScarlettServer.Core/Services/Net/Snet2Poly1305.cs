using System.Buffers.Binary;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Poly1305 of RFC 8439 for one message. The accumulator is kept in two words of 64 bits and a small third one,
/// so a block costs four multiplications instead of a division of big numbers.
/// </summary>
public ref struct Snet2Poly1305
{
    private readonly ulong _r0, _r1, _r1Folded, _pad0, _pad1;
    private ulong _h0, _h1, _h2;

    public Snet2Poly1305(ReadOnlySpan<byte> oneTimeKey32)
    {
        _r0 = BinaryPrimitives.ReadUInt64LittleEndian(oneTimeKey32) & 0x0FFFFFFC0FFFFFFFUL;
        _r1 = BinaryPrimitives.ReadUInt64LittleEndian(oneTimeKey32[8..]) & 0x0FFFFFFC0FFFFFFCUL;
        // 2^130 is 5 modulo the prime. The low two bits of r1 are always zero, so the division is exact.
        _r1Folded = _r1 + (_r1 >> 2);
        _pad0 = BinaryPrimitives.ReadUInt64LittleEndian(oneTimeKey32[16..]);
        _pad1 = BinaryPrimitives.ReadUInt64LittleEndian(oneTimeKey32[24..]);
    }

    /// <summary>Adds a part of the message, filled with zeros up to a multiple of 16 bytes as the AEAD construction asks.</summary>
    public void UpdatePadded(ReadOnlySpan<byte> data)
    {
        while (data.Length >= 16)
        {
            Block(BinaryPrimitives.ReadUInt64LittleEndian(data), BinaryPrimitives.ReadUInt64LittleEndian(data[8..]));
            data = data[16..];
        }
        if (data.Length == 0) return;
        Span<byte> last = stackalloc byte[16];
        last.Clear();
        data.CopyTo(last);
        Block(BinaryPrimitives.ReadUInt64LittleEndian(last), BinaryPrimitives.ReadUInt64LittleEndian(last[8..]));
    }

    public void UpdateLengths(int aadLength, int cipherLength) => Block((ulong)aadLength, (ulong)cipherLength);

    private void Block(ulong lo, ulong hi)
    {
        UInt128 sum = (UInt128)_h0 + lo;
        ulong h0 = (ulong)sum;
        sum = (UInt128)_h1 + hi + (ulong)(sum >> 64);
        ulong h1 = (ulong)sum;
        ulong h2 = _h2 + (ulong)(sum >> 64) + 1;

        UInt128 low = Product(h0, _r0) + Product(h1, _r1Folded);
        UInt128 mid = Product(h0, _r1) + Product(h1, _r0) + h2 * _r1Folded + (ulong)(low >> 64);
        ulong top = h2 * _r0 + (ulong)(mid >> 64);

        // Everything from bit 130 up comes back multiplied by five.
        sum = (UInt128)(ulong)low + (top >> 2) + (top & ~3UL);
        _h0 = (ulong)sum;
        sum = (UInt128)(ulong)mid + (ulong)(sum >> 64);
        _h1 = (ulong)sum;
        _h2 = (top & 3) + (ulong)(sum >> 64);
    }

    private static UInt128 Product(ulong a, ulong b)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        return new UInt128(hi, lo);
    }

    public void Finish(Span<byte> tag16)
    {
        // The result is taken modulo 2^130 - 5: adding five tells whether it was already past the prime.
        UInt128 sum = (UInt128)_h0 + 5;
        ulong g0 = (ulong)sum;
        sum = (UInt128)_h1 + (ulong)(sum >> 64);
        ulong g1 = (ulong)sum;
        ulong past = 0UL - ((_h2 + (ulong)(sum >> 64)) >> 2 & 1);
        ulong h0 = (_h0 & ~past) | (g0 & past);
        ulong h1 = (_h1 & ~past) | (g1 & past);

        sum = (UInt128)h0 + _pad0;
        BinaryPrimitives.WriteUInt64LittleEndian(tag16, (ulong)sum);
        BinaryPrimitives.WriteUInt64LittleEndian(tag16[8..], h1 + _pad1 + (ulong)(sum >> 64));
    }

    public static void Tag(ReadOnlySpan<byte> oneTimeKey32, ReadOnlySpan<byte> aad, ReadOnlySpan<byte> cipher, Span<byte> tag16)
    {
        var mac = new Snet2Poly1305(oneTimeKey32);
        mac.UpdatePadded(aad);
        mac.UpdatePadded(cipher);
        mac.UpdateLengths(aad.Length, cipher.Length);
        mac.Finish(tag16);
    }
}
