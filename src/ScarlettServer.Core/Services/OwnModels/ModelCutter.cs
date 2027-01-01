using System.Numerics;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

internal sealed record ModelPiece(List<Corner> Corners, List<(int A, int B, int C)> Faces);

/// <summary>
/// The game draws a model in pieces of a few faces that are together, and hides those that are not seen. This cuts a shape into them: each piece
/// grows over the faces that touch it, first those that add fewest corners.
/// </summary>
internal static class ModelCutter
{
    /// <summary>How finely each number is written: a tenth of a millimetre, and a thousandth of a direction.</summary>
    public const int PlaceDigits = 4, NormalDigits = 3, UvDigits = 4;

    public static List<ModelPiece> Cut(IReadOnlyList<Triangle> triangles)
    {
        // Two faces share a corner only if everything that is written of it is the same.
        var corners = new List<Corner>();
        var known = new Dictionary<Corner, int>();
        var faces = new List<(int A, int B, int C)>();
        foreach (Triangle t in triangles)
        {
            (int a, int b, int c) = (Of(t.A), Of(t.B), Of(t.C));
            (Vector3 p, Vector3 q, Vector3 r) = (corners[a].At, corners[b].At, corners[c].At);
            if (p != q && q != r && p != r && Vector3.Cross(q - p, r - p) != Vector3.Zero) faces.Add((a, b, c));
        }
        var touching = new List<int>[corners.Count];
        for (int f = 0; f < faces.Count; f++) foreach (int c in Three(faces[f])) (touching[c] ??= []).Add(f);

        int[] order = InSpace(faces, corners);
        var used = new bool[faces.Count];
        var pieces = new List<ModelPiece>();
        int next = 0;
        while (true)
        {
            while (next < order.Length && used[order[next]]) next++;
            if (next == order.Length) return pieces;
            pieces.Add(Grow(order, next, faces, corners, touching, used));
        }

        int Of(Corner c)
        {
            var written = new Corner(Round(c.At, PlaceDigits), Round(c.Normal, NormalDigits), new(Round(c.Uv.X, UvDigits), Round(c.Uv.Y, UvDigits)));
            if (known.TryGetValue(written, out int at)) return at;
            corners.Add(written);
            return known[written] = corners.Count - 1;
        }
    }

    private static ModelPiece Grow(int[] order, int from, List<(int A, int B, int C)> faces, List<Corner> corners, List<int>[] touching, bool[] used)
    {
        var inside = new Dictionary<int, int>();
        var piece = new ModelPiece([], []);
        var near = new HashSet<int>();
        int seed = order[from], scan = from;
        Vector3 centre = Middle(faces[seed], corners);
        for (int face = seed; face >= 0;)
        {
            used[face] = true;
            near.Remove(face);
            int[] at = [.. Three(faces[face]).Select(Put)];
            piece.Faces.Add((at[0], at[1], at[2]));
            foreach (int c in Three(faces[face])) foreach (int f in touching[c]) if (!used[f]) near.Add(f);
            if (piece.Faces.Count == ModelFile.MostFaces) break;
            (face, int fewest, float closest) = (-1, 4, float.MaxValue);
            foreach (int f in near)
            {
                int adds = Three(faces[f]).Count(c => !inside.ContainsKey(c));
                if (inside.Count + adds > ModelFile.MostCorners || adds > fewest) continue;
                float away = Vector3.DistanceSquared(centre, Middle(faces[f], corners));
                // Of two that are as good, always the same one: the same file has to give the same model.
                if (adds < fewest || away < closest || (away == closest && f < face)) (face, fewest, closest) = (f, adds, away);
            }
            if (face >= 0 || near.Count > 0) continue;
            // Nothing else touches it: the next one that is close in space, so that a shape of many loose parts does not need a piece for each.
            while (scan < order.Length && used[order[scan]]) scan++;
            if (scan < order.Length && inside.Count + 3 <= ModelFile.MostCorners) face = order[scan];
        }
        return piece;

        int Put(int corner)
        {
            if (inside.TryGetValue(corner, out int at)) return at;
            piece.Corners.Add(corners[corner]);
            return inside[corner] = piece.Corners.Count - 1;
        }
    }

    /// <summary>The faces in an order in which those that follow each other are close: the bits of their three coordinates, one of each in turn.</summary>
    private static int[] InSpace(List<(int A, int B, int C)> faces, List<Corner> corners)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (Corner c in corners) (low, high) = (Vector3.Min(low, c.At), Vector3.Max(high, c.At));
        float side = Math.Max(1e-6f, Math.Max(high.X - low.X, Math.Max(high.Y - low.Y, high.Z - low.Z)));
        uint[] keys = [.. faces.Select(f =>
        {
            Vector3 at = (Middle(f, corners) - low) / side * 1023;
            return Spread((uint)at.X) | Spread((uint)at.Y) << 1 | Spread((uint)at.Z) << 2;
        })];
        return [.. Enumerable.Range(0, faces.Count).OrderBy(i => keys[i])];

        static uint Spread(uint v)
        {
            uint all = 0;
            for (int i = 0; i < 10; i++) all |= (v >> i & 1) << (3 * i);
            return all;
        }
    }

    private static Vector3 Middle((int A, int B, int C) f, List<Corner> corners) => (corners[f.A].At + corners[f.B].At + corners[f.C].At) / 3;
    private static int[] Three((int A, int B, int C) f) => [f.A, f.B, f.C];
    private static Vector3 Round(Vector3 v, int digits) => new(Round(v.X, digits), Round(v.Y, digits), Round(v.Z, digits));
    /// <summary>Never -0, that is not the same as 0 when it is looked for.</summary>
    private static float Round(float v, int digits) => MathF.Round(v, digits) + 0f;
}
