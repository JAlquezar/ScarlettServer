using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The models that a resource makes and names with "scarlett_model": a text with the corners, the faces and the collision, and nothing
/// of the game. The server reads them when the resource starts, to tell its owner which line is wrong, and a model with a wrong line is not sent.
/// Each player reads them again. The same rules are in ModelFile.h of ScarlettLauncher, with the same examples.
/// </summary>
public static class ModelFile
{
    public const string Setting = "scarlett_model", FirstLine = "scarlett-model 1";
    /// <summary>The game draws a model by pieces, and these are the corners and faces that fit in each one.</summary>
    public const int MostCorners = 126, MostFaces = 76, MostPieces = 512;
    public const int MostBytes = 4 << 20, MostBoxes = 64, MostOfResource = 64, LeastPicture = 16;
    /// <summary>Faces that stop who touches them. More would be felt when the game gets ready to look for them.</summary>
    public const int MostSolid = 4096;
    /// <summary>In metres from its origin, and in times that a picture repeats.</summary>
    public const double Farthest = 64, MostTurns = 3.99, Thinnest = 0.01;
    /// <summary>What the numbers of the players, that are of 32 bits, can be off by so far from the origin.</summary>
    private const double Slack = 2e-5;

    public sealed record Found(int Pieces, int Corners, int Faces, int Boxes, int Solid, string Picture, IReadOnlyList<MapFile.Wrong> Wrong)
    {
        public bool Good => Wrong.Count == 0;
    }

    public static Found Check(ReadOnlySpan<byte> data)
    {
        if (data.Length > MostBytes) return Not(0, $"it is over {MostBytes >> 20} MB");
        string[] lines = Encoding.UTF8.GetString(data).TrimStart('\uFEFF').Split('\n');
        var wrong = new List<MapFile.Wrong>();
        var read = new Reading();
        bool begun = false;
        for (int i = 0; i < lines.Length && wrong.Count < MapFile.MostWrong; i++)
        {
            string line = lines[i].TrimEnd('\r', ' ', '\t');
            if (!begun)
            {
                if (line.Length == 0) continue;
                if (line != FirstLine) return Not(i + 1, $"a model begins with the line: {FirstLine}");
                begun = true;
                continue;
            }
            string? why = line.Length > MapFile.MostLine ? $"it has more than {MapFile.MostLine} letters" : read.Line(line);
            if (why is not null) wrong.Add(new(i + 1, why));
        }
        if (!begun) return Not(1, $"a model begins with the line: {FirstLine}");
        // What is missing is only worth telling once what there is can be read.
        if (wrong.Count == 0 && read.Missing() is { } missing) wrong.Add(new(0, missing));
        return new(read.Pieces, read.Corners, read.Faces, read.Boxes, read.Solid, read.Picture, wrong);

        static Found Not(int line, string why) => new(0, 0, 0, 0, 0, "", [new(line, why)]);
    }

    /// <summary>A model is called as its file, in small letters. Nothing when that is not a name.</summary>
    public static string NameOf(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path.Replace('\\', '/')).ToLowerInvariant();
        return MapFile.IsModel(name) && !name.StartsWith("0x", StringComparison.Ordinal) ? name : "";
    }

    /// <summary>The picture of a model is next to it: its name has no folders.</summary>
    public static string BesideOf(string path, string picture)
    {
        string plain = path.Replace('\\', '/');
        return plain[..(plain.LastIndexOf('/') + 1)] + picture;
    }

    /// <summary>What a picture needs to cover a model, besides what every picture needs.</summary>
    public static string WhyPicture(ReadOnlySpan<byte> png)
    {
        if (PictureFile.Why(png) is { Length: > 0 } why) return why;
        uint width = BinaryPrimitives.ReadUInt32BigEndian(png[16..]), height = BinaryPrimitives.ReadUInt32BigEndian(png[20..]);
        return Fits(width) && Fits(height) ? "" : $"it is {width} x {height}, and each side of the picture of a model is 16, 32, 64, 128, 256 or 512";
        static bool Fits(uint side) => side >= LeastPicture && (side & (side - 1)) == 0;
    }

    private static bool IsPicture(string t) => t.Length is > 4 and <= 64 && t.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        && t[..^4].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private sealed class Reading
    {
        private readonly double[] _low = [double.MaxValue, double.MaxValue, double.MaxValue], _high = [double.MinValue, double.MinValue, double.MinValue];
        private int _corners, _faces;
        private bool _colour, _unseen, _all;
        private int _hidden;

        public int Pieces { get; private set; }
        public int Corners { get; private set; }
        public int Faces { get; private set; }
        public int Boxes { get; private set; }
        /// <summary>The faces that stop who touches them: those of the pieces that are not seen, and the others too when it has the line "solid".</summary>
        public int Solid => _all ? _hidden + Faces : _hidden;
        public string Picture { get; private set; } = "";

        /// <returns>What is wrong in it, or null.</returns>
        public string? Line(string line)
        {
            var w = new MapFile.Words(line);
            if (!w.More) return null;
            bool ok = w.Next() switch
            {
                "piece" => Piece(w),
                "corner" => Corner(w),
                "face" => Face(w),
                "box" => Box(w),
                "solid" => _all = true,
                "color" => Colour(w),
                "picture" => Drawn(w),
                var other => w.No($"'{other}' is not known: a line begins with piece, corner, face, box, solid, color or picture"),
            };
            if (ok && w.More) w.No($"there is something left over: '{w.Next()}'");
            return w.Why;
        }

        public string? Missing()
        {
            if (Pieces == 0) return "it has no pieces";
            if (Unfinished() is { } last) return last;
            if (Faces == 0) return "nothing of it is seen: it needs a piece that is not only solid";
            if (_all && Solid > MostSolid) return $"'solid' makes each one of its faces stop who touches it, and there are up to {MostSolid}: it has {Solid}";
            return Enumerable.Range(0, 3).Max(a => _high[a] - _low[a]) < Thinnest - Slack ? "it is smaller than a centimetre" : null;
        }

        private string? Unfinished() => Pieces > 0 && _faces == 0 ? $"piece {Pieces} has no faces" : null;

        private bool Piece(MapFile.Words w)
        {
            if (Unfinished() is { } before) return w.No(before);
            if (Pieces == MostPieces) return w.No($"a model has up to {MostPieces} pieces");
            string how = w.Next();
            if (how is not ("" or "solid")) return w.No("a piece is only 'piece', or 'piece solid' when it is not seen and stops who touches it");
            _unseen = how.Length > 0;
            Pieces++;
            _corners = _faces = 0;
            return true;
        }

        private bool Corner(MapFile.Words w)
        {
            if (Pieces == 0) return w.No("the first piece has not begun: it needs a line that says piece");
            if (_corners == MostCorners) return w.No($"a piece has up to {MostCorners} corners");
            Span<double> at = stackalloc double[3], out_ = stackalloc double[3];
            if (!w.Place(Farthest, at)) return false;
            if (_unseen) { _corners++; return true; }
            for (int a = 0; a < 3; a++) if (!w.Number("the normal", -1, 1, out out_[a])) return false;
            if (!w.Number("u", -MostTurns, MostTurns) || !w.Number("v", -MostTurns, MostTurns)) return false;
            if (out_[0] * out_[0] + out_[1] * out_[1] + out_[2] * out_[2] < 0.25) return w.No("its normal is too short: it says where the surface looks, and it measures 1");
            for (int a = 0; a < 3; a++) (_low[a], _high[a]) = (Math.Min(_low[a], at[a]), Math.Max(_high[a], at[a]));
            _corners++;
            Corners++;
            return true;
        }

        private bool Face(MapFile.Words w)
        {
            if (_corners < 3) return w.No("a face comes after the corners of its piece, and there are not three yet");
            if (_faces == MostFaces) return w.No($"a piece has up to {MostFaces} faces");
            if (_unseen && _hidden == MostSolid) return w.No($"the solid pieces of a model have up to {MostSolid} faces between all of them");
            Span<int> of = stackalloc int[3];
            for (int i = 0; i < 3; i++)
            {
                string t = w.Next();
                if (t.Length is 0 or > 3 || !t.All(char.IsAsciiDigit) || (of[i] = int.Parse(t, System.Globalization.CultureInfo.InvariantCulture)) < 1 || of[i] > _corners)
                    return w.No($"a face needs three corners of its piece, from 1 to {_corners}{(t.Length == 0 ? "" : $", and it has '{t}'")}");
            }
            if (of[0] == of[1] || of[1] == of[2] || of[0] == of[2]) return w.No("the three corners of a face are different ones");
            _faces++;
            if (_unseen) _hidden++;
            else Faces++;
            return true;
        }

        private bool Box(MapFile.Words w)
        {
            if (Boxes == MostBoxes) return w.No($"a model has up to {MostBoxes} boxes");
            Span<double> low = stackalloc double[3], high = stackalloc double[3];
            if (!w.Place(Farthest, low) || !w.Place(Farthest, high)) return false;
            for (int a = 0; a < 3; a++) if (high[a] - low[a] < Thinnest - Slack) return w.No("a box goes from its lowest corner to its highest one, and each side has a centimetre at least");
            Boxes++;
            return true;
        }

        private bool Colour(MapFile.Words w)
        {
            if (_colour || Picture.Length > 0) return w.No("a model has one color or one picture");
            return _colour = w.Number("color", 0, 255) && w.Number("color", 0, 255) && w.Number("color", 0, 255);
        }

        private bool Drawn(MapFile.Words w)
        {
            if (_colour || Picture.Length > 0) return w.No("a model has one color or one picture");
            string name = w.Next();
            if (!IsPicture(name)) return w.No($"the picture is a file .png that is next to the model, with letters, numbers, _ and -{(name.Length == 0 ? "" : $", and it has '{name}'")}");
            Picture = name;
            return true;
        }
    }
}
