using System.Globalization;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>How each person is called here: nobody looks like somebody who is already inside, and no name has the words that the owner does not want.</summary>
public static class PlayerNames
{
    public const int MostLetters = 32, MostWords = 200;
    private const string Nobody = "Player";

    /// <summary>Letters of other alphabets, and numbers, that on the screen are read as one of these.</summary>
    private const string Twins = "0\u043e\u03bf\u0441\u0435\u0430\u03b1\u0454\u03b5\u0456\u03b9\u0440\u03c1\u03c5\u0443\u0445\u03c7\u0455\u0458\u03ba\u043a\u03bd\u0432\u043d\u043c\u0442\u03c41|!",
        Read = "oooceaaeeiippuyxxsjkkvbhmttlll";

    /// <summary>What a name looks like, without capitals, accents, signs and lookalikes. Two with the same one are the same name to whoever reads them.</summary>
    public static string LooksLike(string name)
    {
        var text = new StringBuilder(name.Length);
        foreach (char c in name.Normalize(NormalizationForm.FormKD).ToLowerInvariant())
        {
            int twin = Twins.IndexOf(c);
            char read = twin >= 0 ? Read[twin] : c;
            if (char.IsLetterOrDigit(read) || char.IsSurrogate(read)) text.Append(read is 'i' ? 'l' : read);
        }
        return text.Length > 0 ? text.ToString() : name;
    }

    /// <summary>The same, and with the numbers that are written instead of letters: for the words that somebody tries to hide.</summary>
    private static string Spelled(string text) => LooksLike(text).Replace('3', 'e').Replace('4', 'a').Replace('5', 's').Replace('7', 't');

    public static bool HasWord(string name, IReadOnlyCollection<string> words)
    {
        if (words.Count == 0) return false;
        string spelled = Spelled(name);
        return words.Any(w => w.Length > 0 && spelled.Contains(Spelled(w), StringComparison.Ordinal));
    }

    /// <summary>Without what cannot be seen: control signs, and the ones that turn a text around or join letters.</summary>
    public static string Visible(string name) =>
        new([.. name.Where(c => !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))]);

    /// <summary>The name for who comes in now: theirs, or with a number behind when somebody inside has it.</summary>
    public static string For(string name, IReadOnlyCollection<string> unwanted, IEnumerable<string> inside)
    {
        if (HasWord(name, unwanted)) name = Nobody;
        var taken = inside.Select(LooksLike).ToHashSet(StringComparer.Ordinal);
        string free = name;
        for (int i = 2; taken.Contains(LooksLike(free)); i++)
        {
            string number = $" ({i})";
            int room = Math.Min(name.Length, MostLetters - number.Length);
            if (room > 0 && char.IsHighSurrogate(name[room - 1])) room--;
            free = name[..room] + number;
        }
        return free;
    }

    /// <summary>The list of the owner with a word more, or without it.</summary>
    public static List<string> With(IEnumerable<string> words, string word, bool there)
    {
        word = word.Trim().ToLowerInvariant();
        List<string> left = [.. words.Where(w => !w.Equals(word, StringComparison.OrdinalIgnoreCase))];
        if (there && word.Length > 1 && left.Count < MostWords) left.Add(word);
        return left;
    }
}
