namespace ScarlettServer.Services;

/// <summary>The line after completing a word.</summary>
public readonly record struct ConsoleLine(string Text, int Caret);

/// <summary>
/// The completion while somebody writes, the same for the window and for the terminal: Tab writes the first option and goes on to
/// the next ones, the arrows choose without writing, and any other key starts again.
/// </summary>
public sealed class ConsoleInputSession(ConsoleSources sources, bool terminal = false)
{
    private string _text = "";
    private bool _written;   // the chosen option is already in the line

    public ConsoleCompletion? Current { get; private set; }
    public int Selected { get; private set; } = -1;

    /// <summary>An option chosen with the arrows that is not in the line yet.</summary>
    public bool HasPending => Selected >= 0 && !_written;

    public void Edited(string text, int caret)
    {
        _text = text;
        _written = false;
        Selected = -1;
        Current = ConsoleCompleter.Complete(text, caret, sources, terminal);
    }

    public void Close()
    {
        Current = null;
        Selected = -1;
        _written = false;
    }

    /// <summary>Goes through the options without touching the line. False when there are none.</summary>
    public bool Move(int step)
    {
        if (Current is not { Items.Count: > 0, Settled: false } c) return false;
        Selected = Next(step, c.Items.Count);
        _written = false;
        return true;
    }

    public ConsoleLine? Tab(bool back = false)
    {
        if (Current is not { Items.Count: > 0 } c) return null;
        if (_written || Selected < 0) Selected = Next(back ? -1 : 1, c.Items.Count);
        return Write(c);
    }

    public ConsoleLine? Accept(int index)
    {
        if (Current is not { } c || index < 0 || index >= c.Items.Count) return null;
        Selected = index;
        ConsoleLine line = Write(c);
        Edited(line.Text, line.Caret);
        return line;
    }

    private int Next(int step, int count) => Selected < 0 ? (step > 0 ? 0 : count - 1) : ((Selected + step) % count + count) % count;

    private ConsoleLine Write(ConsoleCompletion c)
    {
        string value = c.Items[Selected].Value;
        string text = string.Concat(_text.AsSpan(0, c.Start), value, _text.AsSpan(c.Start + c.Length));
        int caret = c.Start + value.Length;
        if (c.Items.Count == 1)
        {
            // Nothing else to choose from: on to the next word.
            if (caret == text.Length && ConsoleCompleter.TakesMore(text, sources)) text += " ";
            if (caret < text.Length) caret++;
            Edited(text, caret);
            return new ConsoleLine(text, caret);
        }
        _text = text;
        _written = true;
        Current = c with { Length = value.Length };
        return new ConsoleLine(text, caret);
    }
}
