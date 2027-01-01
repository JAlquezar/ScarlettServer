using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace ScarlettServer.Services.OwnModels;

/// <summary>The bytes of a glTF: its lists of numbers, its materials and its pictures.</summary>
internal sealed partial class GltfReader
{
    private const int MostNumbers = 3_000_000;

    private ReadOnlyMemory<byte> Buffer(int index)
    {
        if (_buffers.TryGetValue(index, out ReadOnlyMemory<byte> known)) return known;
        JsonElement buffer = _root.GetProperty("buffers")[index];
        return _buffers[index] = buffer.TryGetProperty("uri", out JsonElement uri) ? Outside(uri.GetString() ?? "") : index == 0 ? _inside : throw new ModelException("broken");
    }

    /// <summary>What is not inside of the file is next to it, never anywhere else of the computer.</summary>
    private ReadOnlyMemory<byte> Outside(string uri)
    {
        if (uri.StartsWith("data:", StringComparison.Ordinal))
            return uri.IndexOf(";base64,", StringComparison.Ordinal) is > 0 and var at ? Convert.FromBase64String(uri[(at + 8)..]) : throw new ModelException("broken");
        string root = Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(root, Uri.UnescapeDataString(uri)));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) throw new ModelException("no_part", uri);
        return new FileInfo(full).Length > MostBytes ? throw new ModelException("too_heavy", MostBytes >> 20) : File.ReadAllBytes(full);
    }

    private ReadOnlyMemory<byte> View(JsonElement view)
    {
        long from = view.TryGetProperty("byteOffset", out JsonElement o) ? o.GetInt64() : 0, size = view.GetProperty("byteLength").GetInt64();
        ReadOnlyMemory<byte> all = Buffer(view.GetProperty("buffer").GetInt32());
        return from < 0 || size < 0 || from + size > all.Length ? throw new ModelException("broken") : all.Slice((int)from, (int)size);
    }

    private delegate float Reader(ReadOnlySpan<byte> at);

    /// <summary>A list of the file as plain numbers, in groups of so many.</summary>
    private float[] Floats(int index, string type, int wide)
    {
        JsonElement list = _root.GetProperty("accessors")[index];
        int count = list.GetProperty("count").GetInt32(), kind = list.GetProperty("componentType").GetInt32();
        if (list.GetProperty("type").GetString() != type || count < 0 || (long)count * wide > MostNumbers) throw new ModelException("broken");
        if (list.TryGetProperty("sparse", out _) || !list.TryGetProperty("bufferView", out JsonElement of)) throw new ModelException("needs", "sparse");
        bool whole = list.TryGetProperty("normalized", out JsonElement n) && n.GetBoolean();
        (int size, Reader read) = kind switch
        {
            5120 => (1, (Reader)(s => Part((sbyte)s[0], 127))),
            5121 => (1, s => Part(s[0], 255)),
            5122 => (2, s => Part(BinaryPrimitives.ReadInt16LittleEndian(s), 32767)),
            5123 => (2, s => Part(BinaryPrimitives.ReadUInt16LittleEndian(s), 65535)),
            5126 => (4, BinaryPrimitives.ReadSingleLittleEndian),
            _ => throw new ModelException("broken"),
        };
        var all = new float[count * wide];
        Walk(list, of, count, size * wide, (i, s) => { for (int k = 0; k < wide; k++) all[i * wide + k] = read(s[(k * size)..]); });
        return all;
        float Part(int value, float most) => whole ? Math.Max(value / most, -1) : value;
    }

    private delegate void Each(int index, ReadOnlySpan<byte> at);
    private void Walk(JsonElement list, JsonElement of, int count, int size, Each each)
    {
        JsonElement view = _root.GetProperty("bufferViews")[of.GetInt32()];
        ReadOnlySpan<byte> bytes = View(view).Span;
        long from = list.TryGetProperty("byteOffset", out JsonElement o) ? o.GetInt64() : 0;
        int step = Int(view, "byteStride", size);
        if (from < 0 || step < size || (count > 0 && from + (long)(count - 1) * step + size > bytes.Length)) throw new ModelException("broken");
        for (int i = 0; i < count; i++) each(i, bytes.Slice((int)(from + (long)i * step), size));
    }

    private Vector3[] Vectors(int index)
    {
        float[] f = Floats(index, "VEC3", 3);
        return [.. Enumerable.Range(0, f.Length / 3).Select(i => new Vector3(f[3 * i], f[3 * i + 1], f[3 * i + 2]))];
    }
    private Vector2[] Pairs(int index)
    {
        float[] f = Floats(index, "VEC2", 2);
        return f.All(float.IsFinite) ? [.. Enumerable.Range(0, f.Length / 2).Select(i => new Vector2(f[2 * i], f[2 * i + 1]))] : throw new ModelException("broken");
    }
    private int[] Whole(int index)
    {
        JsonElement list = _root.GetProperty("accessors")[index];
        int count = list.GetProperty("count").GetInt32(), size = list.GetProperty("componentType").GetInt32() switch { 5121 => 1, 5123 => 2, 5125 => 4, _ => throw new ModelException("broken") };
        if (count is < 0 or > MostNumbers) throw new ModelException("broken");
        var all = new int[count];
        Walk(list, list.GetProperty("bufferView"), count, size, (i, s) => all[i] = size == 1 ? s[0] : size == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(s) : checked((int)BinaryPrimitives.ReadUInt32LittleEndian(s)));
        return all;
    }

    /// <summary>Its place in the list of paints of the scene. Without a material it is grey, as in Blender.</summary>
    private int PaintOf(int material)
    {
        if (_paintOf.TryGetValue(material, out int known)) return known;
        string name = "";
        Vector3 color = new(0.8f);
        ReadOnlyMemory<byte>? image = null;
        (int Set, Vector2 Offset, Vector2 Scale, float Turn) uv = (0, default, Vector2.One, 0);
        if (material >= 0)
        {
            JsonElement of = _root.GetProperty("materials")[material];
            name = of.TryGetProperty("name", out JsonElement called) ? called.GetString() ?? "" : "";
            if (of.TryGetProperty("alphaMode", out JsonElement alpha) && alpha.GetString() != "OPAQUE") Note("note_glass");
            color = Vector3.One;
            if (of.TryGetProperty("pbrMetallicRoughness", out JsonElement pbr))
            {
                float[] c = Numbers(pbr, "baseColorFactor", [1, 1, 1]);
                color = Vector3.Clamp(new(c[0], c[1], c[2]), Vector3.Zero, Vector3.One);
                if (pbr.TryGetProperty("baseColorTexture", out JsonElement texture)) image = ImageOf(texture, name, ref uv);
            }
        }
        _scene.Paints.Add(new(name, new(ToScreen(color.X), ToScreen(color.Y), ToScreen(color.Z)), image));
        _uvOf[_scene.Paints.Count - 1] = uv;
        return _paintOf[material] = _scene.Paints.Count - 1;
    }

    private ReadOnlyMemory<byte>? ImageOf(JsonElement texture, string paint, ref (int Set, Vector2 Offset, Vector2 Scale, float Turn) uv)
    {
        uv.Set = Int(texture, "texCoord", 0);
        if (texture.TryGetProperty("extensions", out JsonElement more) && more.TryGetProperty("KHR_texture_transform", out JsonElement moved))
        {
            float[] offset = Numbers(moved, "offset", [0, 0]), scale = Numbers(moved, "scale", [1, 1]);
            uv = (Int(moved, "texCoord", uv.Set), new(offset[0], offset[1]), new(scale[0], scale[1]), moved.TryGetProperty("rotation", out JsonElement turn) ? turn.GetSingle() : 0);
        }
        // Without a source it is in a format that only some programs know.
        if (!_root.GetProperty("textures")[texture.GetProperty("index").GetInt32()].TryGetProperty("source", out JsonElement source)) throw new ModelException("not_png", paint);
        JsonElement image = _root.GetProperty("images")[source.GetInt32()];
        ReadOnlyMemory<byte> bytes = image.TryGetProperty("bufferView", out JsonElement view) ? View(_root.GetProperty("bufferViews")[view.GetInt32()]) : Outside(image.GetProperty("uri").GetString() ?? "");
        return bytes.Span.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) ? bytes.ToArray() : throw new ModelException("not_png", paint);
    }

    /// <summary>The colours of the materials are amounts of light: those of a picture are as the eye sees them.</summary>
    internal static float ToScreen(float light) => light <= 0.0031308f ? light * 12.92f : 1.055f * MathF.Pow(light, 1 / 2.4f) - 0.055f;
    internal static float ToLight(float screen) => screen <= 0.04045f ? screen / 12.92f : MathF.Pow((screen + 0.055f) / 1.055f, 2.4f);
}
