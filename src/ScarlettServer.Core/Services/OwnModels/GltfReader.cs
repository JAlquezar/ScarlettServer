using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace ScarlettServer.Services.OwnModels;

/// <summary>Why a model cannot be made. Its words are str.model.(key) of the language files.</summary>
public sealed class ModelException(string key, params object[] about) : Exception(I18n.F("str.model." + key, about))
{
    public string Key { get; } = key;
}

internal record struct Corner(Vector3 At, Vector3 Normal, Vector2 Uv);
internal record struct Triangle(Corner A, Corner B, Corner C, int Material);
/// <param name="Color">Of the screen, from 0 to 1.</param>
/// <param name="Image">The bytes of its picture, or null.</param>
internal sealed record Paint(string Name, Vector3 Color, ReadOnlyMemory<byte>? Image);
/// <param name="Boxes">Of the objects whose name says that they are only for the collision, as the box around them.</param>
/// <param name="Solid">And of those that stop somebody face by face.</param>
internal sealed record GltfScene(List<Triangle> Triangles, List<Paint> Paints, List<(Vector3 Low, Vector3 High)> Boxes, List<Triangle> Solid, List<string> Notes);

/// <summary>
/// Reads a scene of glTF 2.0, which is what Blender exports: the faces of all its objects, already in their place, with x to the right, y to the
/// front and z up as in the game. Everything that the file says about itself is checked before it is used.
/// </summary>
internal sealed partial class GltfReader
{
    public const long MostBytes = 256L << 20;
    public const int MostTriangles = 200_000, MostNodes = 20_000, MostDepth = 64;
    /// <summary>An object with a name that begins like this is not drawn: it is a box of the collision.</summary>
    public const string OnlyCollision = "col_";
    /// <summary>And with this, neither: each one of its faces stops who touches it.</summary>
    public const string OnlySolid = "solid_";
    private enum Use { Seen, Box, Solid }

    /// <summary>What a file may need to be read. The rest of what glTF adds only makes it prettier, and the files that have it can be read without it.</summary>
    private static readonly HashSet<string> Known = ["KHR_texture_transform", "KHR_mesh_quantization"];

    private readonly JsonElement _root;
    private readonly ReadOnlyMemory<byte> _inside;
    private readonly string _folder;
    private readonly Dictionary<int, ReadOnlyMemory<byte>> _buffers = [];
    private readonly Dictionary<int, int> _paintOf = [];
    private readonly Dictionary<int, (int Set, Vector2 Offset, Vector2 Scale, float Turn)> _uvOf = [];
    private readonly GltfScene _scene = new([], [], [], [], []);
    private int _nodes;

    private GltfReader(JsonElement root, ReadOnlyMemory<byte> inside, string folder) => (_root, _inside, _folder) = (root, inside, folder);

    public static GltfScene Read(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) throw new ModelException("no_file", path);
        if (file.Length > MostBytes) throw new ModelException("too_heavy", MostBytes >> 20);
        return Read(File.ReadAllBytes(path), file.DirectoryName ?? "");
    }

    public static GltfScene Read(byte[] data, string folder)
    {
        ReadOnlyMemory<byte> json = data, inside = default;
        if (data.AsSpan().StartsWith("glTF"u8)) (json, inside) = Open(data);
        else if (!data.AsSpan().TrimStart("\uFEFF \t\r\n"u8).StartsWith("{"u8)) throw new ModelException("not_gltf");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            return new GltfReader(doc.RootElement, inside, folder).Scene();
        }
        // The file says things of itself that are not so: a number where a list goes, or a place that it does not have.
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            throw new ModelException("broken");
        }
    }

    private static (ReadOnlyMemory<byte> Json, ReadOnlyMemory<byte> Inside) Open(byte[] data)
    {
        ReadOnlyMemory<byte> json = default, inside = default;
        if (data.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) != 2) throw new ModelException("old_gltf");
        for (long at = 12; at + 8 <= data.Length;)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)at)), kind = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)at + 4));
            if (at + 8 + size > data.Length) throw new ModelException("broken");
            var part = new ReadOnlyMemory<byte>(data, (int)at + 8, (int)size);
            if (kind == 0x4E4F534A && json.IsEmpty) json = part;
            else if (kind == 0x004E4942 && inside.IsEmpty) inside = part;
            at += 8 + size;
        }
        return json.IsEmpty ? throw new ModelException("broken") : (json, inside);
    }

    private GltfScene Scene()
    {
        foreach (JsonElement needed in List(_root, "extensionsRequired"))
            if (needed.GetString() is { } name && !Known.Contains(name))
                throw name.Contains("draco", StringComparison.OrdinalIgnoreCase) || name.Contains("meshopt", StringComparison.OrdinalIgnoreCase) ? new ModelException("compressed") : new ModelException("needs", name);
        JsonElement[] nodes = [.. List(_root, "nodes")];
        IEnumerable<int> roots = Enumerable.Range(0, nodes.Length).Except(nodes.SelectMany(n => List(n, "children")).Select(c => c.GetInt32()));
        if (_root.TryGetProperty("scenes", out JsonElement scenes) && scenes.GetArrayLength() > 0)
            roots = List(scenes[Int(_root, "scene", 0)], "nodes").Select(n => n.GetInt32());
        foreach (int root in roots.ToArray()) Node(nodes, root, Matrix4x4.Identity, 0, Use.Seen);
        if (nodes.Any(n => n.TryGetProperty("skin", out _))) _scene.Notes.Add(I18n.T("str.model.note_bones"));
        if (_scene.Triangles.Count == 0) throw new ModelException("empty");
        return _scene;
    }

    private void Node(JsonElement[] nodes, int index, Matrix4x4 parent, int depth, Use use)
    {
        if (++_nodes > MostNodes || depth > MostDepth) throw new ModelException("broken");
        JsonElement node = nodes[index];
        Matrix4x4 world = Placed(node) * parent;
        string called = node.TryGetProperty("name", out JsonElement name) ? name.GetString() ?? "" : "";
        if (called.StartsWith(OnlyCollision, StringComparison.OrdinalIgnoreCase)) use = Use.Box;
        else if (called.StartsWith(OnlySolid, StringComparison.OrdinalIgnoreCase)) use = Use.Solid;
        if (node.TryGetProperty("mesh", out JsonElement mesh)) Mesh(_root.GetProperty("meshes")[mesh.GetInt32()], world, use);
        foreach (JsonElement child in List(node, "children")) Node(nodes, child.GetInt32(), world, depth + 1, use);
    }

    private static Matrix4x4 Placed(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out JsonElement matrix))
        {
            float[] m = [.. matrix.EnumerateArray().Select(v => v.GetSingle())];
            return m.Length != 16 ? throw new ModelException("broken") : new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
        }
        float[] move = Numbers(node, "translation", [0, 0, 0]), turn = Numbers(node, "rotation", [0, 0, 0, 1]), scale = Numbers(node, "scale", [1, 1, 1]);
        return Matrix4x4.CreateScale(scale[0], scale[1], scale[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(turn[0], turn[1], turn[2], turn[3])) * Matrix4x4.CreateTranslation(move[0], move[1], move[2]);
    }

    private void Mesh(JsonElement mesh, Matrix4x4 world, Use use)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        bool seen = use == Use.Seen;
        List<Triangle> faces = seen ? _scene.Triangles : _scene.Solid;
        // A mirrored object has its faces the other way round.
        bool mirrored = world.GetDeterminant() < 0;
        Matrix4x4 ofNormals = Matrix4x4.Invert(world, out Matrix4x4 back) ? Matrix4x4.Transpose(back) : world;
        foreach (JsonElement part in List(mesh, "primitives"))
        {
            int mode = Int(part, "mode", 4);
            if (mode is < 4 or > 6) { Note("note_lines"); continue; }
            JsonElement has = part.GetProperty("attributes");
            if (!has.TryGetProperty("POSITION", out JsonElement places)) continue;
            Vector3[] at = [.. Vectors(places.GetInt32()).Select(p => Turned(Vector3.Transform(p, world)))];
            if (at.Any(p => !float.IsFinite(p.X + p.Y + p.Z))) throw new ModelException("broken");
            if (use == Use.Box) { foreach (Vector3 p in at) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p)); continue; }
            int paint = seen ? PaintOf(part.TryGetProperty("material", out JsonElement material) ? material.GetInt32() : -1) : 0;
            Vector3[]? normals = seen && has.TryGetProperty("NORMAL", out JsonElement n) ? [.. Vectors(n.GetInt32()).Select(v => Turned(Vector3.TransformNormal(v, ofNormals)))] : null;
            (int set, Vector2 offset, Vector2 scale, float turn) = seen ? _uvOf[paint] : default;
            Vector2[]? uvs = seen && has.TryGetProperty("TEXCOORD_" + set, out JsonElement t) ? Pairs(t.GetInt32()) : null;
            if ((normals ?? at).Length != at.Length || (uvs is not null && uvs.Length != at.Length)) throw new ModelException("broken");
            (float sin, float cos) = MathF.SinCos(turn);
            int[] order = part.TryGetProperty("indices", out JsonElement indices) ? Whole(indices.GetInt32()) : [.. Enumerable.Range(0, at.Length)];
            int count = mode == 4 ? order.Length / 3 : Math.Max(0, order.Length - 2);
            if (faces.Count + count > MostTriangles) throw new ModelException("too_many", MostTriangles);
            for (int i = 0; i < count; i++)
            {
                (int a, int b, int c) = mode switch { 4 => (order[3 * i], order[3 * i + 1], order[3 * i + 2]), 5 => (order[i], order[i + 1 + i % 2], order[i + 2 - i % 2]), _ => (order[0], order[i + 1], order[i + 2]) };
                if (mirrored) (b, c) = (c, b);
                Vector3 face = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
                if (!(face.LengthSquared() > 1e-16f)) continue;  // it has no surface
                face = Vector3.Normalize(face);
                faces.Add(new(At(a), At(b), At(c), paint));
                Corner At(int k)
                {
                    if (!seen) return new(at[k], default, default);
                    Vector3 normal = normals is not null && normals[k].LengthSquared() > 1e-12f ? Vector3.Normalize(normals[k]) : face;
                    Vector2 uv = uvs is null ? default : uvs[k] * scale;
                    return new(at[k], float.IsFinite(normal.X + normal.Y + normal.Z) ? normal : face, uvs is null ? default : offset + new Vector2(cos * uv.X + sin * uv.Y, cos * uv.Y - sin * uv.X));
                }
            }
        }
        if (use == Use.Box && low.X <= high.X) _scene.Boxes.Add((low, high));
    }

    /// <summary>glTF has y up and looks to z: the game has z up.</summary>
    private static Vector3 Turned(Vector3 v) => new(v.X, -v.Z, v.Y);

    private void Note(string key)
    {
        string text = I18n.T("str.model." + key);
        if (!_scene.Notes.Contains(text)) _scene.Notes.Add(text);
    }

    private static IEnumerable<JsonElement> List(JsonElement of, string name) => of.TryGetProperty(name, out JsonElement list) ? list.EnumerateArray() : [];
    private static int Int(JsonElement of, string name, int otherwise) => of.TryGetProperty(name, out JsonElement v) ? v.GetInt32() : otherwise;
    private static float[] Numbers(JsonElement of, string name, float[] otherwise)
    {
        if (!of.TryGetProperty(name, out JsonElement list)) return otherwise;
        float[] all = [.. list.EnumerateArray().Select(v => v.GetSingle())];
        return all.Length >= otherwise.Length && all.All(float.IsFinite) ? all : throw new ModelException("broken");
    }
}
