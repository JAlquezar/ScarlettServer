using System.Numerics;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

/// <summary>
/// What a model is for who walks into it: some boxes that fill its shape. The space is cut into cubes, those that the surface touches or closes
/// are solid, and the ones that are together become one box. A house with an open door keeps its inside free.
/// </summary>
internal static class ModelBoxes
{
    private const int Finest = 32;
    private const float Smallest = 0.05f, Thinnest = 0.05f;

    public static List<(Vector3 Low, Vector3 High)> Of(IReadOnlyList<Triangle> triangles)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (Triangle t in triangles) foreach (Vector3 p in Three(t)) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        Vector3 size = high - low;
        float most = Math.Max(size.X, Math.Max(size.Y, size.Z));
        for (int across = Finest; ; across = across * 3 / 4)
        {
            float side = Math.Max(Smallest, most / across);
            (int X, int Y, int Z) count = (Cells(size.X, side), Cells(size.Y, side), Cells(size.Z, side));
            List<(Vector3, Vector3)> boxes = Join(Filled(triangles, low, side, count), count, low, side);
            if (boxes.Count > ModelFile.MostBoxes && across > 1) continue;
            return [.. boxes.Take(ModelFile.MostBoxes).Select(b => Shrunk(b, triangles)).Where(b => b is not null).Select(b => b!.Value)];
        }
        static int Cells(float length, float side) => Math.Max(1, (int)MathF.Ceiling(length / side - 1e-3f));
    }

    private static bool[,,] Filled(IReadOnlyList<Triangle> triangles, Vector3 low, float side, (int X, int Y, int Z) count)
    {
        var solid = new bool[count.X, count.Y, count.Z];
        Vector3 half = new(side / 2 * 1.001f);
        foreach (Triangle t in triangles)
        {
            Vector3[] at = [.. Three(t).Select(p => (p - low) / side)];
            (Vector3 from, Vector3 to) = (Vector3.Min(at[0], Vector3.Min(at[1], at[2])), Vector3.Max(at[0], Vector3.Max(at[1], at[2])));
            for (int x = First(from.X, count.X); x <= First(to.X, count.X); x++)
                for (int y = First(from.Y, count.Y); y <= First(to.Y, count.Y); y++)
                    for (int z = First(from.Z, count.Z); z <= First(to.Z, count.Z); z++)
                        solid[x, y, z] = solid[x, y, z] || Touches(t, low + (new Vector3(x, y, z) + new Vector3(0.5f)) * side, half);
        }
        // What cannot be reached from outside is inside.
        var open = new bool[count.X, count.Y, count.Z];
        var left = new Stack<(int X, int Y, int Z)>();
        for (int x = 0; x < count.X; x++)
            for (int y = 0; y < count.Y; y++)
                for (int z = 0; z < count.Z; z++)
                    if (x == 0 || y == 0 || z == 0 || x == count.X - 1 || y == count.Y - 1 || z == count.Z - 1) Visit(x, y, z);
        while (left.TryPop(out var c))
        {
            Visit(c.X - 1, c.Y, c.Z); Visit(c.X + 1, c.Y, c.Z);
            Visit(c.X, c.Y - 1, c.Z); Visit(c.X, c.Y + 1, c.Z);
            Visit(c.X, c.Y, c.Z - 1); Visit(c.X, c.Y, c.Z + 1);
        }
        for (int x = 0; x < count.X; x++) for (int y = 0; y < count.Y; y++) for (int z = 0; z < count.Z; z++) solid[x, y, z] = !open[x, y, z];
        return solid;

        void Visit(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= count.X || y >= count.Y || z >= count.Z || solid[x, y, z] || open[x, y, z]) return;
            open[x, y, z] = true;
            left.Push((x, y, z));
        }
        static int First(float v, int count) => Math.Clamp((int)MathF.Floor(v), 0, count - 1);
    }

    /// <summary>Each box grows as far as it can to one side, then to the next one.</summary>
    private static List<(Vector3, Vector3)> Join(bool[,,] solid, (int X, int Y, int Z) count, Vector3 low, float side)
    {
        var boxes = new List<(Vector3, Vector3)>();
        for (int z = 0; z < count.Z; z++)
            for (int y = 0; y < count.Y; y++)
                for (int x = 0; x < count.X; x++)
                {
                    if (!solid[x, y, z]) continue;
                    (int toX, int toY, int toZ) = (x + 1, y + 1, z + 1);
                    while (toX < count.X && All(toX, toX + 1, y, toY, z, toZ)) toX++;
                    while (toY < count.Y && All(x, toX, toY, toY + 1, z, toZ)) toY++;
                    while (toZ < count.Z && All(x, toX, y, toY, toZ, toZ + 1)) toZ++;
                    for (int i = x; i < toX; i++) for (int j = y; j < toY; j++) for (int k = z; k < toZ; k++) solid[i, j, k] = false;
                    boxes.Add((low + new Vector3(x, y, z) * side, low + new Vector3(toX, toY, toZ) * side));
                }
        return boxes;

        bool All(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            for (int i = x0; i < x1; i++) for (int j = y0; j < y1; j++) for (int k = z0; k < z1; k++) if (!solid[i, j, k]) return false;
            return true;
        }
    }

    /// <summary>The cubes are larger than what they hold: a box ends where the surface inside of it does.</summary>
    private static (Vector3 Low, Vector3 High)? Shrunk((Vector3 Low, Vector3 High) box, IReadOnlyList<Triangle> triangles)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (Triangle t in triangles) foreach (Vector3 p in Cut([.. Three(t)], box.Low, box.High)) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        // Without any surface it is the inside of something larger, and it stays as it is.
        if (low.X > high.X) return box;
        Vector3 middle = (low + high) / 2, half = Vector3.Max((high - low) / 2, new(Thinnest / 2));
        return (middle - half, middle + half);
    }

    /// <summary>What is left of a face inside of a box.</summary>
    private static List<Vector3> Cut(List<Vector3> shape, Vector3 low, Vector3 high)
    {
        for (int side = 0; side < 6 && shape.Count > 0; side++)
        {
            int axis = side / 2;
            float limit = side % 2 == 0 ? low[axis] : high[axis], way = side % 2 == 0 ? 1 : -1;
            var kept = new List<Vector3>();
            for (int i = 0; i < shape.Count; i++)
            {
                (Vector3 a, Vector3 b) = (shape[i], shape[(i + 1) % shape.Count]);
                (float from, float to) = ((a[axis] - limit) * way, (b[axis] - limit) * way);
                if (from >= 0) kept.Add(a);
                if (from >= 0 != to >= 0) kept.Add(Vector3.Lerp(a, b, from / (from - to)));
            }
            shape = kept;
        }
        return shape;
    }

    /// <summary>A face and a cube do not touch if there is a direction in which one ends before the other begins.</summary>
    private static bool Touches(Triangle t, Vector3 centre, Vector3 half)
    {
        (Vector3 a, Vector3 b, Vector3 c) = (t.A.At - centre, t.B.At - centre, t.C.At - centre);
        Vector3[] edges = [b - a, c - b, a - c];
        if (Apart(Vector3.Cross(edges[0], edges[1]))) return false;
        foreach (Vector3 axis in (Vector3[])[Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ])
        {
            if (Apart(axis)) return false;
            foreach (Vector3 edge in edges) if (Apart(Vector3.Cross(axis, edge))) return false;
        }
        return true;

        bool Apart(Vector3 way)
        {
            (float p, float q, float r) = (Vector3.Dot(a, way), Vector3.Dot(b, way), Vector3.Dot(c, way));
            float reach = Vector3.Dot(half, Vector3.Abs(way));
            return Math.Min(p, Math.Min(q, r)) > reach || Math.Max(p, Math.Max(q, r)) < -reach;
        }
    }

    private static Vector3[] Three(Triangle t) => [t.A.At, t.B.At, t.C.At];
}
