using System.Numerics;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

/// <summary>
/// A model has one color or one picture, and a scene has as many materials as its author wanted. This puts them together in one picture, each
/// material in its square, and moves the corners to where theirs is.
/// </summary>
internal static class ModelColours
{
    /// <summary>How many times a picture can repeat in one face. More would leave too few points for each.</summary>
    private const int MostRepeats = 4;
    /// <summary>The points around a square that only repeat its edge, so that the next one does not show at it.</summary>
    private const int Edge = 2;

    public sealed record Result(List<Triangle> Triangles, (byte Red, byte Green, byte Blue)? Color, byte[]? Picture);

    private sealed record Square(PngImage? Image, Vector3 Color, Vector2 From, Vector2 Size);

    public static Result Join(GltfScene scene, List<string> notes)
    {
        int[] used = [.. scene.Triangles.Select(t => t.Material).Distinct().Order()];
        Vector3[] plain = [.. used.Where(m => scene.Paints[m].Image is null).Select(m => scene.Paints[m].Color).Distinct()];
        int[] drawn = [.. used.Where(m => scene.Paints[m].Image is not null)];
        if (drawn.Length == 0 && plain.Length == 1)
            return new([.. scene.Triangles.Select(t => t with { A = t.A with { Uv = default }, B = t.B with { Uv = default }, C = t.C with { Uv = default } })], (Byte(plain[0].X), Byte(plain[0].Y), Byte(plain[0].Z)), null);

        List<Triangle> triangles = [.. scene.Triangles.Select(t => scene.Paints[t.Material].Image is null ? t : Folded(t, scene.Paints[t.Material].Name))];
        var squares = new List<Square>();
        var squareOf = new Dictionary<int, int>();
        foreach (int m in drawn)
        {
            PngImage image = PngImage.Read(scene.Paints[m].Image!.Value.Span) ?? throw new ModelException("bad_png", scene.Paints[m].Name, PngImage.MostSide);
            Vector2 low = new(float.MaxValue), high = new(float.MinValue);
            foreach (Triangle t in triangles.Where(t => t.Material == m))
                foreach (Vector2 uv in (Vector2[])[t.A.Uv, t.B.Uv, t.C.Uv]) (low, high) = (Vector2.Min(low, uv), Vector2.Max(high, uv));
            var least = new Vector2(1f / image.Width, 1f / image.Height);
            squareOf[m] = squares.Count;
            squares.Add(new(image, scene.Paints[m].Color, low, Vector2.Max(high - low, least)));
        }
        foreach (Vector3 color in plain)
        {
            foreach (int m in used.Where(m => scene.Paints[m].Image is null && scene.Paints[m].Color == color)) squareOf[m] = squares.Count;
            squares.Add(new(null, color, default, Vector2.One));
        }
        int across = (int)Math.Ceiling(Math.Sqrt(squares.Count)), side = drawn.Length == 0 ? ModelFile.LeastPicture : SideFor(squares, across);
        while (side / across < 8 && side < PictureFile.MostSide) side *= 2;
        if (side / across < 8) throw new ModelException("many_paints", squares.Count);
        byte[] picture = Draw(squares, across, side).Write();
        while (picture.Length > PictureFile.MostBytes)
        {
            side /= 2;
            if (side / across < 8) throw new ModelException("many_paints", squares.Count);
            picture = Draw(squares, across, side).Write();
        }
        if (drawn.Length > 0) notes.Add(I18n.F("str.model.note_picture", drawn.Length, side));
        int cell = side / across;
        return new([.. triangles.Select(t => t with { A = Moved(t.A, t.Material), B = Moved(t.B, t.Material), C = Moved(t.C, t.Material) })], null, picture);

        Corner Moved(Corner c, int material)
        {
            int at = squareOf[material];
            Square s = squares[at];
            Vector2 inside = s.Image is null ? new(0.5f) : (c.Uv - s.From) / s.Size;
            return c with { Uv = (new Vector2(at % across, at / across) * cell + new Vector2(Edge) + inside * (cell - 2 * Edge)) / side };
        }
    }

    /// <summary>The picture repeats forever, so a face that is ten repeats away looks the same as if it were in the first one.</summary>
    private static Triangle Folded(Triangle t, string name)
    {
        Vector2 low = Vector2.Min(t.A.Uv, Vector2.Min(t.B.Uv, t.C.Uv)), high = Vector2.Max(t.A.Uv, Vector2.Max(t.B.Uv, t.C.Uv)), size = high - low;
        if (!(size.X <= MostRepeats && size.Y <= MostRepeats)) throw new ModelException("repeats", name, (int)Math.Min(1e6f, Math.Ceiling(Math.Max(size.X, size.Y))), MostRepeats);
        // A face that ends just at the edge stays in the same repeat as the ones that touch it.
        var move = new Vector2(MathF.Floor(low.X + 1e-4f), MathF.Floor(low.Y + 1e-4f));
        return t with { A = t.A with { Uv = t.A.Uv - move }, B = t.B with { Uv = t.B.Uv - move }, C = t.C with { Uv = t.C.Uv - move } };
    }

    /// <summary>As many points as the finest picture has, up to what fits.</summary>
    private static int SideFor(List<Square> squares, int across)
    {
        float finest = squares.Where(s => s.Image is not null).Max(s => Math.Max(s.Size.X * s.Image!.Width, s.Size.Y * s.Image.Height));
        int side = ModelFile.LeastPicture;
        while (side < PictureFile.MostSide && side / across - 2 * Edge < finest) side *= 2;
        return side;
    }

    private static PngImage Draw(List<Square> squares, int across, int side)
    {
        int cell = side / across;
        var points = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int column = x / cell, row = y / cell, to = (y * side + x) * 4;
                points[to + 3] = 255;
                if (column >= across || row * across + column >= squares.Count) continue;
                Square s = squares[row * across + column];
                Vector3 color = s.Color;
                if (s.Image is not null)
                {
                    Vector2 point = s.Size / (cell - 2 * Edge);
                    var at = new Vector2(Math.Clamp(x % cell - Edge, 0, cell - 2 * Edge - 1), Math.Clamp(y % cell - Edge, 0, cell - 2 * Edge - 1));
                    color = Tinted(Seen(s.Image, s.From + at * point, point), s.Color);
                }
                (points[to], points[to + 1], points[to + 2]) = (Byte(color.X), Byte(color.Y), Byte(color.Z));
            }
        }
        return new(side, side, points);
    }

    /// <summary>What there is in a part of a picture, from 0 to 1: the mean of up to sixteen of its points.</summary>
    private static Vector3 Seen(PngImage image, Vector2 from, Vector2 size)
    {
        int wide = Math.Clamp((int)MathF.Ceiling(size.X * image.Width), 1, 4), high = Math.Clamp((int)MathF.Ceiling(size.Y * image.Height), 1, 4);
        Vector3 sum = default;
        for (int j = 0; j < high; j++)
        {
            for (int i = 0; i < wide; i++)
            {
                int x = Inside(from.X + size.X * (i + 0.5f) / wide, image.Width), y = Inside(from.Y + size.Y * (j + 0.5f) / high, image.Height), at = (y * image.Width + x) * 4;
                sum += new Vector3(image.Points[at], image.Points[at + 1], image.Points[at + 2]);
            }
        }
        return sum / (wide * high * 255f);
        static int Inside(float v, int side) => Math.Clamp((int)((v - MathF.Floor(v)) * side), 0, side - 1);
    }

    /// <summary>A material can give a color to its picture, as a glass does to the light.</summary>
    private static Vector3 Tinted(Vector3 seen, Vector3 color) => color == Vector3.One ? seen : new(One(seen.X, color.X), One(seen.Y, color.Y), One(seen.Z, color.Z));
    private static float One(float seen, float color) => GltfReader.ToScreen(GltfReader.ToLight(seen) * GltfReader.ToLight(color));
    private static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
}
