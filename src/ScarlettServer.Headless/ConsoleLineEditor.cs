using ScarlettServer.Services;

namespace ScarlettServer.Headless;

/// <summary>
/// The line at the bottom of the terminal, with completion. It uses a single row and only goes back to its beginning, which works
/// in every terminal. What the server prints goes above it.
/// </summary>
public sealed class ConsoleLineEditor(ConsoleSources sources, Func<int> width, Action<string, ConsoleColor?> write)
{
    private const string Prompt = "> ";
    private const int MaxHistory = 100;

    private readonly object _gate = new();
    private readonly ConsoleInputSession _session = new(sources, terminal: true);
    private readonly List<string> _history = [];
    private int _recalled = -1;
    private bool _active;

    public string Text { get; private set; } = "";
    public int Caret { get; private set; }

    public void Start()
    {
        lock (_gate) { _active = true; Draw(); }
    }

    public void Print(string line)
    {
        lock (_gate)
        {
            if (_active) Clear();
            write(line + Environment.NewLine, null);
            if (_active) Draw();
        }
    }

    /// <summary>Returns the line when it is finished.</summary>
    public string? Press(ConsoleKeyInfo key)
    {
        lock (_gate)
        {
            if (key.Key == ConsoleKey.Enter) return Finish();
            bool control = (key.Modifiers & ConsoleModifiers.Control) != 0;
            switch (key.Key)
            {
                case ConsoleKey.Tab:
                    if (Text.Length == 0) Type("/");
                    else if (_session.Tab((key.Modifiers & ConsoleModifiers.Shift) != 0) is { } line) (Text, Caret) = (line.Text, line.Caret);
                    break;
                case ConsoleKey.UpArrow: Recall(-1); break;
                case ConsoleKey.DownArrow: Recall(1); break;
                case ConsoleKey.Escape: Set("", 0); break;
                case ConsoleKey.LeftArrow: Set(Text, control ? WordStart() : Caret - 1); break;
                case ConsoleKey.RightArrow: Set(Text, control ? WordEnd() : Caret + 1); break;
                case ConsoleKey.Home: Set(Text, 0); break;
                case ConsoleKey.End: Set(Text, Text.Length); break;
                case ConsoleKey.Backspace: Cut(control ? WordStart() : Caret - 1, Caret); break;
                case ConsoleKey.Delete: Cut(Caret, control ? WordEnd() : Caret + 1); break;
                default:
                    if (key.KeyChar != 0 && !char.IsControl(key.KeyChar)) Type(key.KeyChar.ToString());
                    break;
            }
            Draw();
            return null;
        }
    }

    private string Finish()
    {
        string line = Text;
        Clear();
        write(Prompt + line + Environment.NewLine, null);
        if (line.Trim().Length > 0 && (_history.Count == 0 || _history[^1] != line)) _history.Add(line);
        if (_history.Count > MaxHistory) _history.RemoveAt(0);
        _recalled = -1;
        Set("", 0);
        Draw();
        return line;
    }

    private void Type(string what) => Set(Text.Insert(Caret, what), Caret + what.Length);

    private void Cut(int from, int to)
    {
        from = Math.Clamp(from, 0, Text.Length);
        to = Math.Clamp(to, from, Text.Length);
        Set(Text.Remove(from, to - from), from);
    }

    private void Set(string text, int caret)
    {
        Text = text;
        Caret = Math.Clamp(caret, 0, text.Length);
        _session.Edited(Text, Caret);
    }

    private void Recall(int step)
    {
        if (_history.Count == 0 || (_recalled < 0 && step > 0)) return;
        int next = _recalled < 0 ? _history.Count - 1 : _recalled + step;
        if (next >= _history.Count) { _recalled = -1; Set("", 0); return; }
        _recalled = Math.Max(0, next);
        Set(_history[_recalled], _history[_recalled].Length);
    }

    private int WordStart()
    {
        int i = Caret;
        while (i > 0 && Text[i - 1] == ' ') i--;
        while (i > 0 && Text[i - 1] != ' ') i--;
        return i;
    }

    private int WordEnd()
    {
        int i = Caret;
        while (i < Text.Length && Text[i] == ' ') i++;
        while (i < Text.Length && Text[i] != ' ') i++;
        return i;
    }

    private int Columns => Math.Max(20, width()) - 1;  // the last column would start another row

    private void Clear() => write("\r" + new string(' ', Columns) + "\r", null);

    private void Draw()
    {
        if (!_active) return;
        Clear();
        int room = Columns - Prompt.Length;
        int from = Math.Max(0, Caret - room + 1);  // a long line moves to the left
        string seen = Text.Substring(from, Math.Min(room, Text.Length - from));
        write(Prompt + seen, null);
        room -= seen.Length;
        foreach ((string part, ConsoleColor color) in Hint(room)) write(part, color);
        write("\r" + Prompt + seen[..(Caret - from)], null);
    }

    /// <summary>What can be written, to the right of the line and never beyond the row.</summary>
    private List<(string, ConsoleColor)> Hint(int room)
    {
        var parts = new List<(string, ConsoleColor)>();
        if (room < 12 || Text.Length == 0) return parts;
        room -= 3;
        void Add(string text, ConsoleColor color)
        {
            if (room <= 0) return;
            if (text.Length > room) text = room > 3 ? text[..(room - 3)] + "..." : text[..room];
            parts.Add((text, color));
            room -= text.Length;
        }
        Add("   ", ConsoleColor.DarkGray);
        if (_session.Current is not { } c) { Add(I18n.T("str.cmd.err.slash"), ConsoleColor.Yellow); return parts; }
        if (c.Problem.Length > 0) { Add(c.Problem, ConsoleColor.Yellow); return parts; }

        // The chosen one is always in sight.
        int first = 0;
        if (_session.Selected > 0)
        {
            int used = c.Items[_session.Selected].Value.Length;
            for (first = _session.Selected; first > 0 && used + c.Items[first - 1].Value.Length + 2 < room / 2; first--) used += c.Items[first - 1].Value.Length + 2;
        }
        for (int i = first; i < c.Items.Count && !c.Settled; i++)
            Add(c.Items[i].Value + "  ", i == _session.Selected ? ConsoleColor.White : ConsoleColor.DarkGray);
        // The usage helps when there is no list to choose from.
        if ((c.Items.Count == 0 || c.Settled) && c.Usages.Count > 0) Add(string.Join("   ", c.Usages) + "   " + c.Help, ConsoleColor.DarkGray);
        return parts;
    }
}
