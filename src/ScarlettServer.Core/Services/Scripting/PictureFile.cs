using System.Buffers.Binary;
using System.IO.Compression;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The drawings that a resource names with "scarlett_picture": a PNG of up to 512 points each side, for an icon of the phone or of the map.
/// The server looks at them when the resource starts, to tell its owner what is wrong. Each player looks at them again. The same rules are in
/// PictureFile.h of ScarlettLauncher, with the same examples.
/// </summary>
public static class PictureFile
{
    public const string Setting = "scarlett_picture";
    public const int MostBytes = 512 << 10, MostSide = 512, LeastSide = 8;
    private const string Cut = "it is cut short", Broken = "it is broken", Colours = "its colours are broken", NotOne = "it is not a PNG";

    /// <returns>What is wrong, or nothing when it can be used.</returns>
    public static string Why(ReadOnlySpan<byte> file)
    {
        if (file.Length > MostBytes) return $"it is bigger than {MostBytes >> 10} KB";
        if (!file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10])) return NotOne;
        int width = 0, height = 0, depth = 0, kind = 0, colours = 0;
        using var packed = new MemoryStream();
        for (int at = 8; ;)
        {
            if (file.Length - at < 12) return Cut;
            uint says = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            if (says > file.Length - at - 12) return Cut;
            int size = (int)says;
            ReadOnlySpan<byte> name = file.Slice(at + 4, 4), body = file.Slice(at + 8, size);
            if (Crc(file.Slice(at + 4, size + 4)) != BinaryPrimitives.ReadUInt32BigEndian(file[(at + 8 + size)..])) return Broken;
            if (width == 0)
            {
                if (!name.SequenceEqual("IHDR"u8) || size != 13) return NotOne;
                uint w = BinaryPrimitives.ReadUInt32BigEndian(body), h = BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                if (w is < LeastSide or > MostSide || h is < LeastSide or > MostSide) return $"each side goes from {LeastSide} to {MostSide} points";
                (width, height, depth, kind) = ((int)w, (int)h, body[8], body[9]);
                bool deep = depth is 8 or 16, thin = depth is 1 or 2 or 4;
                if (!(kind switch { 0 => deep || thin, 3 => depth == 8 || thin, 2 or 4 or 6 => deep, _ => false }) || body[10] != 0 || body[11] != 0) return NotOne;
                if (body[12] != 0) return "it is saved in turns (interlaced): save it without that";
            }
            else if (name.SequenceEqual("IHDR"u8)) return Broken;
            else if (name.SequenceEqual("PLTE"u8)) { if (size is 0 or > 768 || size % 3 != 0 || colours != 0) return Colours; colours = size / 3; }
            else if (name.SequenceEqual("tRNS"u8)) { if (size > 256) return Colours; }
            else if (name.SequenceEqual("IDAT"u8)) packed.Write(body);
            else if (name.SequenceEqual("IEND"u8)) break;
            else if ((name[0] & 0x20) == 0) return "it needs something that is not known here";
            at += size + 12;
        }
        if (kind == 3 && colours == 0) return Colours;
        int line = (width * (kind switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 }) * depth + 7) / 8 + 1;
        return Inside(packed, line, height);
    }

    /// <summary>It unpacks as much as its measures say, and not a byte more.</summary>
    private static string Inside(MemoryStream packed, int line, int height)
    {
        byte[] rows = new byte[line * height + 1];
        packed.Position = 0;
        try
        {
            using var open = new ZLibStream(packed, CompressionMode.Decompress);
            if (open.ReadAtLeast(rows, rows.Length, throwOnEndOfStream: false) != rows.Length - 1) return Broken;
        }
        catch (Exception e) when (e is InvalidDataException or IOException) { return Broken; }
        for (int y = 0; y < height; y++) if (rows[y * line] > 4) return Broken;
        return "";
    }

    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; return c; })];
    internal static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c = uint.MaxValue;
        foreach (byte b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
        return ~c;
    }
}
