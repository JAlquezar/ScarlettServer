using System.Buffers.Binary;
using System.Collections;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Scripting;

public sealed record ScarlettVec2(float X, float Y);
public sealed record ScarlettVec3(float X, float Y, float Z);
public sealed record ScarlettVec4(float X, float Y, float Z, float W);
public sealed record ScarlettQuat(float X, float Y, float Z, float W);

/// <summary>
/// Clean-room RFC/MessagePack binary codec supporting Scarlett vector2/vector3/vector4/quat
/// extensions (ext 10..13) byte-for-byte compatible with native scarlett_msgpack.h.
/// </summary>
public static class MessagePackCodec
{
    public const int MaxDepth = 16;
    public const sbyte ExtVec2 = 10;
    public const sbyte ExtVec3 = 11;
    public const sbyte ExtVec4 = 12;
    public const sbyte ExtQuat = 13;

    public static byte[] Encode(object? value)
    {
        var buf = new List<byte>(64);
        WriteValue(buf, value, 0);
        return buf.ToArray();
    }

    public static object? Decode(ReadOnlySpan<byte> data)
    {
        int pos = 0;
        return ReadValue(data, ref pos, 0);
    }

    private static void WriteValue(List<byte> buf, object? v, int depth)
    {
        if (depth > MaxDepth || v is null) { buf.Add(0xC0); return; }

        switch (v)
        {
            case bool b: buf.Add(b ? (byte)0xC3 : (byte)0xC2); break;
            case sbyte sb: WriteInt(buf, sb); break;
            case byte by: WriteInt(buf, by); break;
            case short sh: WriteInt(buf, sh); break;
            case int i: WriteInt(buf, i); break;
            case long l: WriteInt(buf, l); break;
            case ulong ul:
                buf.Add(0xCF); WriteBE64(buf, ul); break;
            case float fl: WriteDouble(buf, fl); break;
            case double db: WriteDouble(buf, db); break;
            case string str: WriteString(buf, str); break;
            case byte[] bytes: WriteBin(buf, bytes); break;
            case ScarlettVec2 v2:
                buf.Add(0xD7); buf.Add((byte)ExtVec2); WriteLE32F(buf, v2.X); WriteLE32F(buf, v2.Y); break;
            case ScarlettVec3 v3:
                buf.Add(0xC7); buf.Add(12); buf.Add((byte)ExtVec3); WriteLE32F(buf, v3.X); WriteLE32F(buf, v3.Y); WriteLE32F(buf, v3.Z); break;
            case ScarlettVec4 v4:
                buf.Add(0xD8); buf.Add((byte)ExtVec4); WriteLE32F(buf, v4.X); WriteLE32F(buf, v4.Y); WriteLE32F(buf, v4.Z); WriteLE32F(buf, v4.W); break;
            case ScarlettQuat q:
                buf.Add(0xD8); buf.Add((byte)ExtQuat); WriteLE32F(buf, q.X); WriteLE32F(buf, q.Y); WriteLE32F(buf, q.Z); WriteLE32F(buf, q.W); break;
            case JsonElement je:
                WriteJsonElement(buf, je, depth);
                break;
            case IDictionary dict:
                WriteMapHeader(buf, dict.Count);
                foreach (DictionaryEntry de in dict)
                {
                    WriteValue(buf, de.Key, depth + 1);
                    WriteValue(buf, de.Value, depth + 1);
                }
                break;
            case IList list:
                WriteArrayHeader(buf, list.Count);
                foreach (object? item in list)
                    WriteValue(buf, item, depth + 1);
                break;
            default:
                WriteString(buf, v.ToString() ?? "");
                break;
        }
    }

    private static void WriteJsonElement(List<byte> buf, JsonElement je, int depth)
    {
        if (depth > MaxDepth) { buf.Add(0xC0); return; }
        switch (je.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                buf.Add(0xC0);
                break;
            case JsonValueKind.True:
                buf.Add(0xC3);
                break;
            case JsonValueKind.False:
                buf.Add(0xC2);
                break;
            case JsonValueKind.Number:
                if (je.TryGetInt64(out long lv)) WriteInt(buf, lv);
                else WriteDouble(buf, je.GetDouble());
                break;
            case JsonValueKind.String:
                WriteString(buf, je.GetString() ?? "");
                break;
            case JsonValueKind.Array:
                WriteArrayHeader(buf, je.GetArrayLength());
                foreach (JsonElement item in je.EnumerateArray())
                    WriteJsonElement(buf, item, depth + 1);
                break;
            case JsonValueKind.Object:
                int count = 0;
                foreach (JsonProperty _ in je.EnumerateObject()) count++;
                WriteMapHeader(buf, count);
                foreach (JsonProperty prop in je.EnumerateObject())
                {
                    WriteString(buf, prop.Name);
                    WriteJsonElement(buf, prop.Value, depth + 1);
                }
                break;
            default:
                buf.Add(0xC0);
                break;
        }
    }

    private static void WriteInt(List<byte> buf, long v)
    {
        if (v is >= 0 and <= 127) buf.Add((byte)v);
        else if (v is < 0 and >= -32) buf.Add((byte)(sbyte)v);
        else if (v is >= sbyte.MinValue and <= sbyte.MaxValue) { buf.Add(0xD0); buf.Add((byte)(sbyte)v); }
        else if (v is >= short.MinValue and <= short.MaxValue) { buf.Add(0xD1); WriteBE16(buf, (ushort)(short)v); }
        else if (v is >= int.MinValue and <= int.MaxValue) { buf.Add(0xD2); WriteBE32(buf, (uint)(int)v); }
        else { buf.Add(0xD3); WriteBE64(buf, (ulong)v); }
    }

    private static void WriteDouble(List<byte> buf, double d)
    {
        buf.Add(0xCB);
        WriteBE64(buf, (ulong)BitConverter.DoubleToInt64Bits(d));
    }

    private static void WriteString(List<byte> buf, string s)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(s);
        if (utf8.Length <= 31) buf.Add((byte)(0xA0 | utf8.Length));
        else if (utf8.Length <= 0xFF) { buf.Add(0xD9); buf.Add((byte)utf8.Length); }
        else if (utf8.Length <= 0xFFFF) { buf.Add(0xDA); WriteBE16(buf, (ushort)utf8.Length); }
        else { buf.Add(0xDB); WriteBE32(buf, (uint)utf8.Length); }
        buf.AddRange(utf8);
    }

    private static void WriteBin(List<byte> buf, byte[] bytes)
    {
        if (bytes.Length <= 0xFF) { buf.Add(0xC4); buf.Add((byte)bytes.Length); }
        else if (bytes.Length <= 0xFFFF) { buf.Add(0xC5); WriteBE16(buf, (ushort)bytes.Length); }
        else { buf.Add(0xC6); WriteBE32(buf, (uint)bytes.Length); }
        buf.AddRange(bytes);
    }

    private static void WriteArrayHeader(List<byte> buf, int n)
    {
        if (n <= 15) buf.Add((byte)(0x90 | n));
        else if (n <= 0xFFFF) { buf.Add(0xDC); WriteBE16(buf, (ushort)n); }
        else { buf.Add(0xDD); WriteBE32(buf, (uint)n); }
    }

    private static void WriteMapHeader(List<byte> buf, int n)
    {
        if (n <= 15) buf.Add((byte)(0x80 | n));
        else if (n <= 0xFFFF) { buf.Add(0xDE); WriteBE16(buf, (ushort)n); }
        else { buf.Add(0xDF); WriteBE32(buf, (uint)n); }
    }

    private static object? ReadValue(ReadOnlySpan<byte> d, ref int pos, int depth)
    {
        if (pos >= d.Length || depth > MaxDepth) return null;
        byte b = d[pos++];
        if (b <= 0x7F) return (long)b;
        if (b >= 0xE0) return (long)(sbyte)b;
        if ((b & 0xE0) == 0xA0) return ReadStr(d, ref pos, b & 0x1F);
        if ((b & 0xF0) == 0x90) return ReadArr(d, ref pos, b & 0x0F, depth);
        if ((b & 0xF0) == 0x80) return ReadMap(d, ref pos, b & 0x0F, depth);

        return b switch
        {
            0xC0 => null,
            0xC2 => false,
            0xC3 => true,
            0xC4 => ReadBytes(d, ref pos, d[pos++]),
            0xC5 => ReadBytes(d, ref pos, ReadBE16(d, ref pos)),
            0xCA => (double)BitConverter.Int32BitsToSingle((int)ReadBE32(d, ref pos)),
            0xCB => BitConverter.Int64BitsToDouble((long)ReadBE64(d, ref pos)),
            0xCC => (long)d[pos++],
            0xCD => (long)ReadBE16(d, ref pos),
            0xCE => (long)ReadBE32(d, ref pos),
            0xCF => ReadBE64(d, ref pos),
            0xD0 => (long)(sbyte)d[pos++],
            0xD1 => (long)(short)ReadBE16(d, ref pos),
            0xD2 => (long)(int)ReadBE32(d, ref pos),
            0xD3 => (long)ReadBE64(d, ref pos),
            0xD9 => ReadStr(d, ref pos, d[pos++]),
            0xDA => ReadStr(d, ref pos, ReadBE16(d, ref pos)),
            0xDB => ReadStr(d, ref pos, (int)ReadBE32(d, ref pos)),
            0xDC => ReadArr(d, ref pos, ReadBE16(d, ref pos), depth),
            0xDD => ReadArr(d, ref pos, (int)ReadBE32(d, ref pos), depth),
            0xDE => ReadMap(d, ref pos, ReadBE16(d, ref pos), depth),
            0xDF => ReadMap(d, ref pos, (int)ReadBE32(d, ref pos), depth),
            0xD7 => ReadFixExt8(d, ref pos),
            0xD8 => ReadFixExt16(d, ref pos),
            0xC7 => ReadExt8(d, ref pos),
            _ => null,
        };
    }

    private static string ReadStr(ReadOnlySpan<byte> d, ref int pos, int len)
    {
        if (len < 0 || pos + len > d.Length) return "";
        string s = Encoding.UTF8.GetString(d.Slice(pos, len));
        pos += len;
        return s;
    }

    private static byte[] ReadBytes(ReadOnlySpan<byte> d, ref int pos, int len)
    {
        if (len < 0 || pos + len > d.Length) return Array.Empty<byte>();
        byte[] arr = d.Slice(pos, len).ToArray();
        pos += len;
        return arr;
    }

    private static List<object?> ReadArr(ReadOnlySpan<byte> d, ref int pos, int n, int depth)
    {
        var list = new List<object?>(Math.Clamp(n, 0, 4096));
        for (int i = 0; i < n && pos < d.Length; i++) list.Add(ReadValue(d, ref pos, depth + 1));
        return list;
    }

    private static Dictionary<string, object?> ReadMap(ReadOnlySpan<byte> d, ref int pos, int n, int depth)
    {
        var map = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (int i = 0; i < n && pos < d.Length; i++)
        {
            string k = ReadValue(d, ref pos, depth + 1)?.ToString() ?? "";
            object? v = ReadValue(d, ref pos, depth + 1);
            map[k] = v;
        }
        return map;
    }

    private static object? ReadFixExt8(ReadOnlySpan<byte> d, ref int pos)
    {
        if (pos + 9 > d.Length) return null;
        sbyte ext = (sbyte)d[pos++];
        float x = ReadLE32F(d, ref pos), y = ReadLE32F(d, ref pos);
        return ext == ExtVec2 ? new ScarlettVec2(x, y) : null;
    }

    private static object? ReadFixExt16(ReadOnlySpan<byte> d, ref int pos)
    {
        if (pos + 17 > d.Length) return null;
        sbyte ext = (sbyte)d[pos++];
        float x = ReadLE32F(d, ref pos), y = ReadLE32F(d, ref pos), z = ReadLE32F(d, ref pos), w = ReadLE32F(d, ref pos);
        return ext switch
        {
            ExtVec4 => new ScarlettVec4(x, y, z, w),
            ExtQuat => new ScarlettQuat(x, y, z, w),
            _ => null,
        };
    }

    private static object? ReadExt8(ReadOnlySpan<byte> d, ref int pos)
    {
        if (pos + 2 > d.Length) return null;
        byte len = d[pos++]; sbyte ext = (sbyte)d[pos++];
        if (pos + len > d.Length) return null;
        if (ext == ExtVec3 && len == 12)
            return new ScarlettVec3(ReadLE32F(d, ref pos), ReadLE32F(d, ref pos), ReadLE32F(d, ref pos));
        pos += len;
        return null;
    }

    private static void WriteBE16(List<byte> b, ushort v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
    private static void WriteBE32(List<byte> b, uint v) { WriteBE16(b, (ushort)(v >> 16)); WriteBE16(b, (ushort)v); }
    private static void WriteBE64(List<byte> b, ulong v) { WriteBE32(b, (uint)(v >> 32)); WriteBE32(b, (uint)v); }
    private static void WriteLE32F(List<byte> b, float f)
    {
        Span<byte> tmp = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(tmp, f);
        b.Add(tmp[0]); b.Add(tmp[1]); b.Add(tmp[2]); b.Add(tmp[3]);
    }
    private static ushort ReadBE16(ReadOnlySpan<byte> d, ref int p) { ushort v = BinaryPrimitives.ReadUInt16BigEndian(d[p..]); p += 2; return v; }
    private static uint ReadBE32(ReadOnlySpan<byte> d, ref int p) { uint v = BinaryPrimitives.ReadUInt32BigEndian(d[p..]); p += 4; return v; }
    private static ulong ReadBE64(ReadOnlySpan<byte> d, ref int p) { ulong v = BinaryPrimitives.ReadUInt64BigEndian(d[p..]); p += 8; return v; }
    private static float ReadLE32F(ReadOnlySpan<byte> d, ref int p) { float v = BinaryPrimitives.ReadSingleLittleEndian(d[p..]); p += 4; return v; }
}
