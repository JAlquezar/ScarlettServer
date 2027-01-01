using System.Globalization;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The maps of objects that a resource names with "scarlett_map": the server reads them when the resource starts, to tell its owner which
/// line is wrong. Each player reads them again. The same rules are in PlacedMap.h of ScarlettLauncher, with the same examples.
/// </summary>
public static class MapFile
{
    public const string Setting = "scarlett_map", FirstLine = "scarlett-map 1";
    public const int MostBytes = 1 << 20, MostLine = 400, MostWords = 24, MostObjects = 4096, MostLights = 1024, MostHides = 256, MostParts = 64, MostWrong = 20;
    private const double Farthest = 50000;

    /// <param name="Line">Zero when it is about the whole file.</param>
    public sealed record Wrong(int Line, string Why)
    {
        public override string ToString() => Line > 0 ? $"line {Line}: {Why}" : Why;
    }

    public sealed record Found(bool IsMap, int Objects, int Lights, IReadOnlyList<Wrong> Wrong);

    public static Found Check(ReadOnlySpan<byte> data)
    {
        var wrong = new List<Wrong>();
        if (data.Length > MostBytes) return new(false, 0, 0, [new(0, $"it is over {MostBytes >> 10} KB")]);
        string[] lines = Encoding.UTF8.GetString(data).TrimStart('\uFEFF').Split('\n');
        bool begun = false;
        var kept = new Dictionary<string, int> { ["objects"] = 0, ["lights"] = 0, ["pieces hidden"] = 0, ["parts of the city"] = 0 };
        // Of what does not fit, only the first one is told.
        string? Keep(string what, int most) => ++kept[what] == most + 1 ? $"a map has up to {most} {what}: this one and the next ones are left out" : null;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r', ' ', '\t');
            if (!begun)
            {
                if (line.Length == 0) continue;
                if (line != FirstLine) return new(false, 0, 0, [new(i + 1, $"a map begins with the line: {FirstLine}")]);
                begun = true;
                continue;
            }
            string? why = null;
            if (line.Length > MostLine) why = $"it has more than {MostLine} letters";
            else if (new Words(line) is { More: true } w)
            {
                switch (w.Next())
                {
                    case "object": if (Object(w)) why = Keep("objects", MostObjects); break;
                    case "light": if (Light(w)) why = Keep("lights", MostLights); break;
                    case "hide": if (Hide(w)) why = Keep("pieces hidden", MostHides); break;
                    case "show": if (Show(w)) why = Keep("parts of the city", MostParts); break;
                    case var other: w.No($"'{other}' is not known: a line begins with object, light, hide or show"); break;
                }
                why ??= w.Why;
            }
            if (why is not null && wrong.Count < MostWrong) wrong.Add(new(i + 1, why));
        }
        if (!begun) return new(false, 0, 0, [new(1, $"a map begins with the line: {FirstLine}")]);
        return new(true, Math.Min(kept["objects"], MostObjects), Math.Min(kept["lights"], MostLights), wrong);
    }

    private static bool Hide(Words w)
    {
        if (!w.Model() || !w.Place()) return false;
        while (w.More)
            if (!(w.Next() is var what && what == "radius" ? w.Number("radius", 0.1, 25) : w.No($"what is hidden does not have '{what}': it has radius"))) return false;
        return true;
    }

    private static bool Show(Words w)
    {
        string name = w.Next();
        if (!IsModel(name)) return w.No(name.Length == 0 ? "the name of the part is missing" : $"'{name}' is not the name of a part: it has letters, numbers and _, or it is 0x and 16 digits");
        return !w.More || w.No($"a part only has its name, and there is '{w.Next()}'");
    }

    private static bool Object(Words w)
    {
        if (!w.Model() || !w.Place()) return false;
        while (w.More)
        {
            bool ok = w.Next() switch
            {
                "heading" => w.Number("heading", -360, 360),
                "turn" => w.Number("turn", -360, 360) && w.Number("turn", -360, 360) && w.Number("turn", -360, 360),
                "solid" => w.YesNo("solid"),
                "distance" => w.Number("distance", 5, 300),
                var other => w.No($"an object does not have '{other}': it has heading, turn, solid and distance"),
            };
            if (!ok) return false;
        }
        return true;
    }

    private static bool Light(Words w)
    {
        if (!w.Place()) return false;
        while (w.More)
        {
            bool ok = w.Next() switch
            {
                "color" => w.Number("color", 0, 255) && w.Number("color", 0, 255) && w.Number("color", 0, 255),
                "range" => w.Number("range", 0.5, 50),
                "power" => w.Number("power", 0.1, 20),
                "distance" => w.Number("distance", 5, 200),
                var other => w.No($"a light does not have '{other}': it has color, range, power and distance"),
            };
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>Like -12.5 and nothing else: not 1e9, nor a comma.</summary>
    internal static bool IsNumber(string t, double low, double high)
    {
        string plain = t.StartsWith('-') ? t[1..] : t;
        string[] halves = plain.Split('.');
        return halves.Length is 1 or 2 && halves.All(h => h.Length is > 0 and < 10 && h.All(char.IsAsciiDigit))
            && double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture) is var v && v >= low && v <= high;
    }

    internal static bool IsModel(string t)
    {
        if (t.Length is 0 or > 64) return false;
        if (t.Length == 18 && t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return ulong.TryParse(t.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong v) && v > uint.MaxValue;
        return !char.IsAsciiDigit(t[0]) && t.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    }

    internal sealed class Words(string line)
    {
        private readonly string[] _words = Cut(line);
        private int _at;

        private static string[] Cut(string line)
        {
            string[] all = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            return [.. all.TakeWhile(w => w[0] != '#').Take(MostWords)];
        }

        public bool More => _at < _words.Length;
        public string? Why { get; private set; }
        public string Next() => More ? _words[_at++] : "";
        public bool No(string why) { Why = why; return false; }

        public bool Number(string of, double low, double high) => Number(of, low, high, out _);
        public bool Number(string of, double low, double high, out double value)
        {
            string t = Next();
            value = 0;
            if (!IsNumber(t, low, high)) return No(FormattableString.Invariant($"'{of}' needs a number from {low} to {high}") + Has(t));
            value = double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
            return true;
        }
        public bool Place() => Place(Farthest, stackalloc double[3]);
        public bool Place(double farthest, Span<double> at) => Number("x", -farthest, farthest, out at[0]) && Number("y", -farthest, farthest, out at[1]) && Number("z", -farthest, farthest, out at[2]);
        public bool Model()
        {
            string t = Next();
            return IsModel(t) || No(t.Length == 0 ? "the name of the model is missing" : $"'{t}' is not the name of a model: it has letters, numbers and _, or it is 0x and 16 digits");
        }
        public bool YesNo(string of)
        {
            string t = Next();
            return t is "yes" or "no" || No($"'{of}' is yes or no{Has(t)}");
        }
        private static string Has(string t) => t.Length == 0 ? "" : $", and it has '{t}'";
    }
}
