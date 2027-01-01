using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace ScarlettServer.Tests;

/// <summary>Writes small .glb files as Blender does, for the tests of the converter.</summary>
internal sealed class GltfMaker
{
    private readonly MemoryStream _bytes = new();
    private readonly List<string> _views = [], _lists = [], _meshes = [], _nodes = [], _materials = [], _images = [];

    /// <summary>What goes as it is in the file, such as "extensionsRequired".</summary>
    public string More { get; set; } = "";

    private int View(byte[] data)
    {
        while (_bytes.Length % 4 != 0) _bytes.WriteByte(0);
        _views.Add($$"""{"buffer":0,"byteOffset":{{_bytes.Length}},"byteLength":{{data.Length}}}""");
        _bytes.Write(data);
        return _views.Count - 1;
    }
    private int List(byte[] data, int count, int kind, string type)
    {
        _lists.Add($$"""{"bufferView":{{View(data)}},"componentType":{{kind}},"count":{{count}},"type":"{{type}}"}""");
        return _lists.Count - 1;
    }
    private static byte[] Bytes(IEnumerable<float> all) => [.. all.SelectMany(BitConverter.GetBytes)];

    public int Material(string name, string color, byte[]? image = null, string more = "")
    {
        string texture = "";
        if (image is not null)
        {
            _images.Add($$"""{"bufferView":{{View(image)}},"mimeType":"image/png"}""");
            texture = $$""","baseColorTexture":{"index":{{_images.Count - 1}}{{more}}}""";
        }
        _materials.Add($$$"""{"name":"{{{name}}}","pbrMetallicRoughness":{"baseColorFactor":{{{color}}}{{{texture}}}}}""");
        return _materials.Count - 1;
    }

    /// <param name="at">In the axes of glTF: y is up.</param>
    public int Mesh(Vector3[] at, int[] order, Vector3[]? normals = null, Vector2[]? uvs = null, int material = -1)
    {
        string has = $"\"POSITION\":{List(Bytes(at.SelectMany(v => new[] { v.X, v.Y, v.Z })), at.Length, 5126, "VEC3")}";
        if (normals is not null) has += $",\"NORMAL\":{List(Bytes(normals.SelectMany(v => new[] { v.X, v.Y, v.Z })), normals.Length, 5126, "VEC3")}";
        if (uvs is not null) has += $",\"TEXCOORD_0\":{List(Bytes(uvs.SelectMany(v => new[] { v.X, v.Y })), uvs.Length, 5126, "VEC2")}";
        int indices = List([.. order.SelectMany(i => BitConverter.GetBytes((ushort)i))], order.Length, 5123, "SCALAR");
        string of = material < 0 ? "" : $",\"material\":{material}";
        _meshes.Add("{\"primitives\":[{\"attributes\":{" + has + "},\"indices\":" + indices + of + "}]}");
        return _meshes.Count - 1;
    }

    /// <summary>A closed box with its faces to the outside, in the axes of glTF.</summary>
    public int Box(Vector3 low, Vector3 high, int material = -1, Vector2[]? uvs = null)
    {
        var at = new List<Vector3>();
        var order = new List<int>();
        for (int side = 0; side < 6; side++)
        {
            int axis = side / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
            bool far = side % 2 == 0;
            foreach ((float a, float b) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 1f) })
            {
                var p = new Vector3();
                p[axis] = far ? high[axis] : low[axis];
                p[u] = low[u] + (high[u] - low[u]) * a;
                p[v] = low[v] + (high[v] - low[v]) * b;
                at.Add(p);
            }
            int n = side * 4;
            order.AddRange(far ? [n, n + 1, n + 2, n, n + 2, n + 3] : [n, n + 2, n + 1, n, n + 3, n + 2]);
        }
        return Mesh([.. at], [.. order], null, uvs is null ? null : [.. Enumerable.Range(0, 24).Select(i => uvs[i % 4])], material);
    }

    public GltfMaker Node(int mesh, string name = "", string more = "")
    {
        _nodes.Add($$"""{"mesh":{{mesh}},"name":"{{name}}"{{more}}}""");
        return this;
    }

    public byte[] Make()
    {
        string textures = string.Join(',', Enumerable.Range(0, _images.Count).Select(i => "{\"source\":" + i + "}"));
        string json = string.Create(CultureInfo.InvariantCulture, $$"""
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[{{string.Join(',', Enumerable.Range(0, _nodes.Count))}}]}],"nodes":[{{string.Join(',', _nodes)}}],
            "meshes":[{{string.Join(',', _meshes)}}],"accessors":[{{string.Join(',', _lists)}}],"bufferViews":[{{string.Join(',', _views)}}],"materials":[{{string.Join(',', _materials)}}],
            "textures":[{{textures}}],"images":[{{string.Join(',', _images)}}],"buffers":[{"byteLength":{{_bytes.Length}}}]{{More}}}
            """);
        byte[] text = Encoding.UTF8.GetBytes(json), inside = _bytes.ToArray();
        text = [.. text, .. Enumerable.Repeat((byte)' ', (4 - text.Length % 4) % 4)];
        inside = [.. inside, .. new byte[(4 - inside.Length % 4) % 4]];
        return [.. "glTF"u8, .. U32(2), .. U32(28 + text.Length + inside.Length), .. U32(text.Length), .. "JSON"u8, .. text, .. U32(inside.Length), .. "BIN\0"u8, .. inside];
        static byte[] U32(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); return b; }
    }
}
