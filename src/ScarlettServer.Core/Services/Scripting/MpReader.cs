using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Reads MessagePack step by step and without trusting it: whatever does not fit is a <see cref="FormatException"/>.
/// Values that the server only passes on are taken as they are, without building objects.
/// </summary>
public ref struct MpReader
{
    private const int MaxDepth = 32;
    private readonly ReadOnlySpan<byte> _d;
    private int _at;

    public MpReader(ReadOnlySpan<byte> data) { _d = data; _at = 0; }

    public readonly bool End => _at >= _d.Length;
    public readonly bool NextIsNil => !End && _d[_at] == 0xC0;

    /// <summary>The whole value, as it came. Nil when there is nothing left.</summary>
    public ReadOnlySpan<byte> ReadRaw()
    {
        if (End) return MpWriter.Nil;
        int start = _at;
        Skip(0);
        return _d[start.._at];
    }

    public int ReadArrayHeader()
    {
        byte b = Byte();
        int n = (b & 0xF0) == 0x90 ? b & 0x0F : b switch { 0xDC => (int)Big(2), 0xDD => Length(Big(4)), _ => throw Wrong("a list") };
        return n <= _d.Length - _at ? n : throw Wrong("a list");
    }

    public readonly bool NextIsText => !End && ((_d[_at] & 0xE0) == 0xA0 || _d[_at] is 0xD9 or 0xDA or 0xDB);
    public readonly bool NextIsArray => !End && ((_d[_at] & 0xF0) == 0x90 || _d[_at] is 0xDC or 0xDD);

    /// <summary>False, and nothing read, when it is not a map: an empty table of Lua arrives as a list.</summary>
    public bool TryReadMapHeader(out int count)
    {
        count = 0;
        if (End || ((_d[_at] & 0xF0) != 0x80 && _d[_at] is not (0xDE or 0xDF))) return false;
        byte b = Byte();
        count = (b & 0xF0) == 0x80 ? b & 0x0F : b == 0xDE ? (int)Big(2) : Length(Big(4));
        return count <= _d.Length - _at ? true : throw Wrong("a map");
    }

    /// <summary>A text, or a number or a truth written as one.</summary>
    public string ReadAsText()
    {
        byte b = End ? (byte)0xC0 : _d[_at];
        if (b is 0xC0 or 0xC2 or 0xC3) { _at = Math.Min(_at + 1, _d.Length); return b == 0xC0 ? "" : b == 0xC3 ? "true" : "false"; }
        if (b is 0xCA or 0xCB) return ReadNumber().ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        if (b <= 0x7F || b >= 0xE0 || b is >= 0xCC and <= 0xD3) return ReadInt().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ReadString();
    }

    public string ReadString() => Encoding.UTF8.GetString(ReadBytes());

    /// <summary>Text or binary, without decoding it.</summary>
    public ReadOnlySpan<byte> ReadBytes()
    {
        byte b = Byte();
        int n = (b & 0xE0) == 0xA0 ? b & 0x1F : b switch
        {
            0xD9 or 0xC4 => (int)Big(1),
            0xDA or 0xC5 => (int)Big(2),
            0xDB or 0xC6 => Length(Big(4)),
            _ => throw Wrong("a text"),
        };
        return Take(n);
    }

    public double ReadNumber()
    {
        byte b = End ? (byte)0xC0 : _d[_at];
        if (b == 0xCA) { _at++; return BitConverter.Int32BitsToSingle((int)Big(4)); }
        if (b == 0xCB) { _at++; return BitConverter.Int64BitsToDouble((long)Big(8)); }
        return ReadInt();
    }

    public long ReadInt()
    {
        byte b = Byte();
        if (b <= 0x7F) return b;
        if (b >= 0xE0) return (sbyte)b;
        switch (b)
        {
            case 0xCC: return (long)Big(1);
            case 0xCD: return (long)Big(2);
            case 0xCE: return (long)Big(4);
            case 0xCF or 0xD3: return (long)Big(8);
            case 0xD0: return (sbyte)Big(1);
            case 0xD1: return (short)Big(2);
            case 0xD2: return (int)Big(4);
            case 0xCA or 0xCB:
                _at--;
                double d = ReadNumber();
                return d is >= long.MinValue and < long.MaxValue && Math.Floor(d) == d ? (long)d : throw Wrong("a whole number");
            default:
                // As Lua does by itself: "12" is good where a number goes. There are resources that make their numbers by joining texts.
                _at--;
                return (b is >= 0xA0 and <= 0xBF or 0xD9 or 0xDA or 0xDB) && long.TryParse(ReadAsText(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long written) ? written : throw Wrong("a whole number");
        }
    }

    /// <summary>As in Lua: only nil and false are false.</summary>
    public bool ReadTruth()
    {
        if (End) return false;
        byte b = _d[_at];
        Skip(0);
        return b is not (0xC0 or 0xC2);
    }

    public (double X, double Y, double Z) ReadVector()
    {
        ReadOnlySpan<byte> raw = ReadRaw();
        // vector3 is ext8 of 12 bytes and vector4 is fixext16.
        int at = raw.Length == 15 && raw[0] == 0xC7 && raw[2] == 11 ? 3 : raw.Length == 18 && raw[0] == 0xD8 && raw[1] == 12 ? 2 : throw Wrong("a vector3");
        return (BinaryPrimitives.ReadSingleLittleEndian(raw[at..]), BinaryPrimitives.ReadSingleLittleEndian(raw[(at + 4)..]), BinaryPrimitives.ReadSingleLittleEndian(raw[(at + 8)..]));
    }

    private void Skip(int depth)
    {
        if (depth > MaxDepth) throw Wrong("a simpler value");
        byte b = Byte();
        if (b <= 0x7F || b >= 0xE0) return;
        if ((b & 0xE0) == 0xA0) { Take(b & 0x1F); return; }
        if ((b & 0xF0) == 0x90) { Many(b & 0x0F, depth); return; }
        if ((b & 0xF0) == 0x80) { Many((b & 0x0F) * 2, depth); return; }
        switch (b)
        {
            case 0xC0 or 0xC2 or 0xC3: return;
            case 0xC4 or 0xD9: Take((int)Big(1)); return;
            case 0xC5 or 0xDA: Take((int)Big(2)); return;
            case 0xC6 or 0xDB: Take(Length(Big(4))); return;
            case 0xC7: Take((int)Big(1) + 1); return;
            case 0xC8: Take((int)Big(2) + 1); return;
            case 0xC9: Take(Length(Big(4)) + 1); return;
            case 0xCC or 0xD0: Take(1); return;
            case 0xCD or 0xD1: Take(2); return;
            case 0xCA or 0xCE or 0xD2: Take(4); return;
            case 0xCB or 0xCF or 0xD3: Take(8); return;
            case >= 0xD4 and <= 0xD8: Take((1 << (b - 0xD4)) + 1); return;
            case 0xDC: Many((int)Big(2), depth); return;
            case 0xDD: Many(Length(Big(4)), depth); return;
            case 0xDE: Many((int)Big(2) * 2, depth); return;
            case 0xDF: Many(Length(Big(4)) * 2L, depth); return;
            default: throw Wrong("a known value");
        }
    }

    private void Many(long n, int depth)
    {
        if (n > _d.Length - _at) throw Wrong("all its values");
        for (long i = 0; i < n; i++) Skip(depth + 1);
    }

    private byte Byte() => _at < _d.Length ? _d[_at++] : throw Wrong("one more value");

    private ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || n > _d.Length - _at) throw Wrong("all its bytes");
        ReadOnlySpan<byte> part = _d.Slice(_at, n);
        _at += n;
        return part;
    }

    private ulong Big(int bytes)
    {
        ulong v = 0;
        foreach (byte b in Take(bytes)) v = v << 8 | b;
        return v;
    }

    private static int Length(ulong n) => n < int.MaxValue / 2 ? (int)n : throw Wrong("a sensible length");
    private static FormatException Wrong(string wanted) => new($"expected {wanted}");
}

/// <summary>Writes MessagePack. Texts and numbers are encoded as the native side does it.</summary>
public sealed class MpWriter
{
    private byte[] _b = new byte[128];
    private int _n;

    public static ReadOnlySpan<byte> Nil => [0xC0];
    public static readonly byte[] Nothing = [0x90];

    public byte[] ToArray() => _b.AsSpan(0, _n).ToArray();

    /// <summary>A list with one value, which is what most functions give back.</summary>
    public static byte[] One(bool v) => [0x91, v ? (byte)0xC3 : (byte)0xC2];
    public static byte[] One(long v) => new MpWriter().Array(1).Int(v).ToArray();
    public static byte[] One(double v) => new MpWriter().Array(1).Number(v).ToArray();
    public static byte[] One(string? v) => new MpWriter().Array(1).Text(v).ToArray();
    public static byte[] OneRaw(ReadOnlySpan<byte> v) => new MpWriter().Array(1).Raw(v).ToArray();

    public MpWriter Array(int n)
    {
        if (n <= 15) return Put((byte)(0x90 | n));
        return n <= 0xFFFF ? Put(0xDC).Big((ulong)n, 2) : Put(0xDD).Big((ulong)n, 4);
    }
    public MpWriter Map(int n) => n <= 15 ? Put((byte)(0x80 | n)) : Put(0xDE).Big((ulong)n, 2);
    public MpWriter Bool(bool v) => Put(v ? (byte)0xC3 : (byte)0xC2);
    public MpWriter Number(double v) => Put(0xCB).Big((ulong)BitConverter.DoubleToInt64Bits(v), 8);

    public MpWriter Int(long v)
    {
        if (v is >= -32 and <= 127) return Put((byte)v);
        if (v is >= sbyte.MinValue and <= sbyte.MaxValue) return Put(0xD0).Big((byte)v, 1);
        if (v is >= short.MinValue and <= short.MaxValue) return Put(0xD1).Big((ushort)v, 2);
        return v is >= int.MinValue and <= int.MaxValue ? Put(0xD2).Big((uint)v, 4) : Put(0xD3).Big((ulong)v, 8);
    }

    public MpWriter Text(string? v) => v is null ? Raw(Nil) : TextBytes(Encoding.UTF8.GetBytes(v));

    public MpWriter TextBytes(ReadOnlySpan<byte> v)
    {
        if (v.Length <= 31) Put((byte)(0xA0 | v.Length));
        else if (v.Length <= 0xFF) Put(0xD9).Big((ulong)v.Length, 1);
        else if (v.Length <= 0xFFFF) Put(0xDA).Big((ulong)v.Length, 2);
        else Put(0xDB).Big((ulong)v.Length, 4);
        return Raw(v);
    }

    public MpWriter Vector(double x, double y, double z)
    {
        Raw([0xC7, 12, 11]);
        Span<byte> part = stackalloc byte[4];
        foreach (double v in (ReadOnlySpan<double>)[x, y, z]) { BinaryPrimitives.WriteSingleLittleEndian(part, (float)v); Raw(part); }
        return this;
    }

    public MpWriter Raw(ReadOnlySpan<byte> v)
    {
        if (_n + v.Length > _b.Length) System.Array.Resize(ref _b, Math.Max(_b.Length * 2, _n + v.Length));
        v.CopyTo(_b.AsSpan(_n));
        _n += v.Length;
        return this;
    }

    private MpWriter Put(byte v) => Raw([v]);
    private MpWriter Big(ulong v, int bytes) { for (int i = bytes - 1; i >= 0; i--) Put((byte)(v >> (8 * i))); return this; }
}
