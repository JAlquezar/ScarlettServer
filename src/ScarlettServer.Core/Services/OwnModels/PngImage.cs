using System.Buffers.Binary;
using System.IO.Compression;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

/// <summary>A picture already open: four bytes for each point (red, green, blue and how solid it is), from the top left corner.</summary>
public sealed record PngImage(int Width, int Height, byte[] Points)
{
    public const int MostSide = 4096;
    private static ReadOnlySpan<byte> Start => [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10];

    /// <returns>Null when it is broken, too big, or saved in turns (interlaced).</returns>
    public static PngImage? Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Start)) return null;
        int width = 0, height = 0, depth = 0, kind = 0;
        byte[] colours = [], clear = [];
        using var packed = new MemoryStream();
        for (int at = 8; ;)
        {
            if (file.Length - at < 12) return null;
            uint says = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            if (says > file.Length - at - 12) return null;
            ReadOnlySpan<byte> name = file.Slice(at + 4, 4), body = file.Slice(at + 8, (int)says);
            if (name.SequenceEqual("IHDR"u8) && body.Length == 13)
            {
                (width, height) = (BinaryPrimitives.ReadInt32BigEndian(body), BinaryPrimitives.ReadInt32BigEndian(body[4..]));
                (depth, kind) = (body[8], body[9]);
                bool known = kind switch { 0 => depth is 1 or 2 or 4 or 8 or 16, 3 => depth is 1 or 2 or 4 or 8, 2 or 4 or 6 => depth is 8 or 16, _ => false };
                if (width is < 1 or > MostSide || height is < 1 or > MostSide || !known || body[12] != 0) return null;
            }
            else if (width == 0) return null;
            else if (name.SequenceEqual("PLTE"u8)) colours = body.ToArray();
            else if (name.SequenceEqual("tRNS"u8)) clear = body.ToArray();
            else if (name.SequenceEqual("IDAT"u8)) packed.Write(body);
            else if (name.SequenceEqual("IEND"u8)) break;
            at += (int)says + 12;
        }
        int parts = kind switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 }, step = Math.Max(1, parts * depth / 8), line = (width * parts * depth + 7) / 8;
        byte[] rows = new byte[(line + 1) * height];
        packed.Position = 0;
        try
        {
            using var open = new ZLibStream(packed, CompressionMode.Decompress);
            if (open.ReadAtLeast(rows, rows.Length, throwOnEndOfStream: false) != rows.Length) return null;
        }
        catch (InvalidDataException) { return null; }
        for (int y = 0; y < height; y++) if (!Unfilter(rows, y, line, step)) return null;
        return new(width, height, Open(rows, width, height, depth, kind, line, colours, clear));
    }

    private static bool Unfilter(byte[] rows, int y, int line, int step)
    {
        int at = y * (line + 1) + 1, up = at - line - 1;
        int filter = rows[at - 1];
        if (filter > 4) return false;
        for (int i = 0; i < line; i++)
        {
            int left = i >= step ? rows[at + i - step] : 0, above = y > 0 ? rows[up + i] : 0, corner = i >= step && y > 0 ? rows[up + i - step] : 0;
            rows[at + i] += (byte)(filter switch { 1 => left, 2 => above, 3 => (left + above) / 2, 4 => Nearest(left, above, corner), _ => 0 });
        }
        return true;
    }

    private static int Nearest(int left, int above, int corner)
    {
        int guess = left + above - corner, a = Math.Abs(guess - left), b = Math.Abs(guess - above), c = Math.Abs(guess - corner);
        return a <= b && a <= c ? left : b <= c ? above : corner;
    }

    private static byte[] Open(byte[] rows, int width, int height, int depth, int kind, int line, byte[] colours, byte[] clear)
    {
        var all = new byte[width * height * 4];
        int parts = kind switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int row = y * (line + 1) + 1, to = (y * width + x) * 4;
                int Part(int k)
                {
                    if (depth >= 8) return rows[row + (x * parts + k) * depth / 8];  // of 16 bits, the half that counts
                    int bits = x * depth;
                    return (rows[row + bits / 8] >> (8 - depth - bits % 8)) & ((1 << depth) - 1);
                }
                int first = Part(0);
                all[to + 3] = 255;
                if (kind == 3)
                {
                    for (int k = 0; k < 3; k++) all[to + k] = first * 3 + k < colours.Length ? colours[first * 3 + k] : (byte)0;
                    if (first < clear.Length) all[to + 3] = clear[first];
                    continue;
                }
                if (depth < 8) first = first * 255 / ((1 << depth) - 1);
                bool grey = kind is 0 or 4;
                all[to] = (byte)first;
                all[to + 1] = (byte)(grey ? first : Part(1));
                all[to + 2] = (byte)(grey ? first : Part(2));
                if (kind is 4 or 6) all[to + 3] = (byte)Part(parts - 1);
            }
        }
        return all;
    }

    /// <summary>Without its fourth byte: what covers a model is solid.</summary>
    public byte[] Write()
    {
        int line = Width * 3;
        var rows = new byte[(line + 1) * Height];
        Span<byte> tried = new byte[line], best = new byte[line], now = new byte[line], before = new byte[line];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++) Points.AsSpan((y * Width + x) * 4, 3).CopyTo(now[(x * 3)..]);
            int least = int.MaxValue;
            for (byte filter = 0; filter < 5; filter++)
            {
                int sum = 0;
                for (int i = 0; i < line; i++)
                {
                    int left = i >= 3 ? now[i - 3] : 0, above = before[i], corner = i >= 3 ? before[i - 3] : 0;
                    tried[i] = (byte)(now[i] - filter switch { 1 => left, 2 => above, 3 => (left + above) / 2, 4 => Nearest(left, above, corner), _ => 0 });
                    sum += Math.Abs((int)(sbyte)tried[i]);
                }
                if (sum >= least) continue;
                least = sum;
                rows[y * (line + 1)] = filter;
                tried.CopyTo(best);
            }
            best.CopyTo(rows.AsSpan(y * (line + 1) + 1));
            now.CopyTo(before);
        }
        using var packed = new MemoryStream();
        using (var close = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) close.Write(rows);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, Width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), Height);
        (head[8], head[9]) = (8, 2);
        using var file = new MemoryStream();
        file.Write(Start);
        Chunk(file, "IHDR"u8, head);
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    private static void Chunk(MemoryStream file, ReadOnlySpan<byte> name, ReadOnlySpan<byte> body)
    {
        var all = new byte[body.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(all, body.Length);
        name.CopyTo(all.AsSpan(4));
        body.CopyTo(all.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(body.Length + 8), PictureFile.Crc(all.AsSpan(4, body.Length + 4)));
        file.Write(all);
    }
}
