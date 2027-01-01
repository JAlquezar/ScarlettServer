using System.Globalization;
using System.Numerics;
using System.Text;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

/// <param name="Text">The file that the players get. See <see cref="ModelFile"/>.</param>
/// <param name="Picture">A PNG that goes next to it, or null when a color is enough.</param>
/// <param name="Notes">What its author should know, already in words.</param>
public sealed record ConvertedModel(string Name, byte[] Text, byte[]? Picture, Vector3 Size, int Faces, int Pieces, int Boxes, IReadOnlyList<string> Notes);

/// <summary>Makes a model of Scarlett from a scene of glTF: all its objects become one, with its colors and with boxes of collision.</summary>
public static class ModelConverter
{
    /// <exception cref="ModelException">With what is wrong, in words.</exception>
    public static ConvertedModel Convert(string path, string? name = null) => Make(GltfReader.Read(path), NameFrom(name ?? Path.GetFileNameWithoutExtension(path)));

    /// <param name="folder">Where the files that it names are.</param>
    public static ConvertedModel Convert(byte[] file, string folder, string name) => Make(GltfReader.Read(file, folder), NameFrom(name));

    /// <summary>A name as scripts write it: small letters, numbers and _. What is not that in the name of the file becomes _.</summary>
    public static string NameFrom(string text)
    {
        string plain = new([.. text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_')]);
        plain = string.Join('_', plain.Split('_', StringSplitOptions.RemoveEmptyEntries));
        if (plain.Length > 0 && char.IsAsciiDigit(plain[0])) plain = "m" + plain;
        if (plain.Length > 48) plain = plain[..48].TrimEnd('_');
        return plain.Length > 0 ? plain : throw new ModelException("bad_name", text);
    }

    private static ConvertedModel Make(GltfScene scene, string name)
    {
        var notes = new List<string>(scene.Notes);
        scene = Centred(scene, notes);
        ModelColours.Result painted = ModelColours.Join(scene, notes);
        List<ModelPiece> pieces = ModelCutter.Cut(painted.Triangles);
        if (pieces.Count == 0) throw new ModelException("empty");
        int faces = pieces.Sum(p => p.Faces.Count);
        if (pieces.Count > ModelFile.MostPieces) throw new ModelException("too_many_pieces", faces, faces * ModelFile.MostPieces / pieces.Count * 9 / 10);

        List<(Vector3 Low, Vector3 High)> boxes = scene.Boxes;
        if (boxes.Count > ModelFile.MostBoxes) throw new ModelException("too_many_boxes", boxes.Count, ModelFile.MostBoxes, GltfReader.OnlyCollision);
        if (boxes.Count == 0) boxes = ModelBoxes.Of(scene.Triangles);

        byte[] text = Encoding.UTF8.GetBytes(Write(name, painted, pieces, boxes));
        // The same rules that the players use, so that nothing that they would refuse is ever written.
        ModelFile.Found found = ModelFile.Check(text);
        if (!found.Good) throw new ModelException("refused", found.Wrong[0]);
        (Vector3 low, Vector3 high) = Around(scene.Triangles);
        return new(name, text, painted.Picture, high - low, faces, pieces.Count, boxes.Count, notes);
    }

    /// <summary>
    /// The origin of Blender is the point by which the object is put in the game. When the scene is far from it, somebody modelled it in the
    /// middle of something larger: then it is put by the middle of its base.
    /// </summary>
    private static GltfScene Centred(GltfScene scene, List<string> notes)
    {
        (Vector3 low, Vector3 high) = Around(scene.Triangles);
        Vector3 size = high - low, outside = Vector3.Max(Vector3.Max(low, -high), Vector3.Zero);
        float most = Math.Max(size.X, Math.Max(size.Y, size.Z)), farthest = (float)ModelFile.Farthest;
        if (most > farthest * 2 || size.Z > farthest) throw new ModelException("too_big", Metres(size), farthest * 2, farthest);
        if (most < ModelFile.Thinnest) throw new ModelException("too_small", Metres(size));
        bool fits = Math.Max(Largest(Vector3.Abs(low)), Largest(Vector3.Abs(high))) <= farthest;
        if (fits && outside.Length() <= most) return scene;
        var move = new Vector3(-(low.X + high.X) / 2, -(low.Y + high.Y) / 2, -low.Z);
        notes.Add(I18n.T("str.model.note_moved"));
        return scene with
        {
            Triangles = [.. scene.Triangles.Select(t => t with { A = t.A with { At = t.A.At + move }, B = t.B with { At = t.B.At + move }, C = t.C with { At = t.C.At + move } })],
            Boxes = [.. scene.Boxes.Select(b => (b.Low + move, b.High + move))],
        };
        static float Largest(Vector3 v) => Math.Max(v.X, Math.Max(v.Y, v.Z));
    }

    private static (Vector3 Low, Vector3 High) Around(List<Triangle> triangles)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (Triangle t in triangles) foreach (Vector3 p in (Vector3[])[t.A.At, t.B.At, t.C.At]) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        return (low, high);
    }

    public static string Metres(Vector3 size) => FormattableString.Invariant($"{size.X:0.##} x {size.Y:0.##} x {size.Z:0.##}");

    private static string Write(string name, ModelColours.Result painted, List<ModelPiece> pieces, List<(Vector3 Low, Vector3 High)> boxes)
    {
        var text = new StringBuilder(ModelFile.FirstLine).Append("\n# Made by /model add. corner: x y z, its normal and its place in the picture. Numbers in metres\n");
        if (painted.Color is { } c) text.Append(CultureInfo.InvariantCulture, $"color {c.Red} {c.Green} {c.Blue}\n");
        else text.Append("picture ").Append(name).Append(".png\n");
        foreach (ModelPiece piece in pieces)
        {
            text.Append("piece\n");
            foreach (Corner k in piece.Corners)
            {
                text.Append("corner");
                Three(k.At, ModelCutter.PlaceDigits);
                Three(k.Normal, ModelCutter.NormalDigits);
                Number(k.Uv.X, ModelCutter.UvDigits);
                Number(k.Uv.Y, ModelCutter.UvDigits);
                text.Append('\n');
            }
            foreach ((int a, int b, int d) in piece.Faces) text.Append(CultureInfo.InvariantCulture, $"face {a + 1} {b + 1} {d + 1}\n");
        }
        var farthest = new Vector3((float)ModelFile.Farthest);
        foreach ((Vector3 low, Vector3 high) in boxes)
        {
            text.Append("box");
            Three(Vector3.Max(low, -farthest), ModelCutter.PlaceDigits);
            Three(Vector3.Min(Vector3.Max(high, low + new Vector3(0.02f)), farthest), ModelCutter.PlaceDigits);
            text.Append('\n');
        }
        return text.ToString();

        void Three(Vector3 v, int digits) { Number(v.X, digits); Number(v.Y, digits); Number(v.Z, digits); }
        void Number(float v, int digits)
        {
            string t = Math.Round((double)v, digits).ToString("0.####", CultureInfo.InvariantCulture);
            text.Append(' ').Append(t == "-0" ? "0" : t);
        }
    }
}
