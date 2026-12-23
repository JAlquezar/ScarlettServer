namespace ScarlettServer.Services;

/// <summary>One way of writing the command, with the place where the person is. -1 when it is past the end.</summary>
public sealed record ConsoleUsage(IReadOnlyList<string> Parts, int Active)
{
    public override string ToString() => string.Join(' ', Parts);
}

/// <summary>What can go in the word under the caret, which is the one that starts at <paramref name="Start"/>.</summary>
public sealed record ConsoleCompletion(
    int Start,
    int Length,
    IReadOnlyList<ConsoleOption> Items,
    IReadOnlyList<ConsoleUsage> Usages,
    string Help,
    string Problem)
{
    /// <summary>The word is already complete and there is nothing to choose.</summary>
    public bool Settled { get; init; }
}

/// <summary>Works out the completion of a line. It keeps nothing between calls.</summary>
public static class ConsoleCompleter
{
    public static ConsoleCompletion? Complete(string text, int caret, ConsoleSources sources, bool terminal = false)
    {
        if (text.Length == 0 || text[0] != '/') return null;
        caret = Math.Clamp(caret, 1, text.Length);

        int start = Math.Max(1, text.LastIndexOf(' ', caret - 1) + 1);
        int end = text.IndexOf(' ', caret);
        if (end < 0) end = text.Length;
        string typed = text[start..caret];
        string word = text[start..end];
        string[] before = text[1..start].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (before.Length == 0)
        {
            List<ConsoleOption> commands = ConsoleCatalog.Matching(typed,
                ConsoleCatalog.Commands.Where(c => terminal || !c.TerminalOnly).Select(c => new ConsoleOption(c.Name, c.HelpKey)));
            ConsoleCommand? exact = ConsoleCatalog.Find(typed);
            return new ConsoleCompletion(start, end - start, commands,
                exact is null ? [] : exact.Forms.Select(f => Usage(exact, f, 0, sources)).ToList(),
                exact is null ? "" : I18n.T(exact.HelpKey),
                commands.Count == 0 ? I18n.T("str.cmd.err.unknown") : "") { Settled = IsSettled(commands, word) };
        }

        ConsoleCommand? command = ConsoleCatalog.Find(before[0]);
        if (command is null)
        {
            string? meant = ConsoleCatalog.Nearest(before[0]);
            return new ConsoleCompletion(start, end - start, [], [], "",
                meant is null ? I18n.T("str.cmd.err.unknown") : I18n.F("str.cmd.err.meant", "/" + meant));
        }

        string[] args = before[1..];
        // A closed form such as "end <player>" says more than one that takes any word there.
        List<ConsoleArg[]> forms = command.Forms.Where(f => Fits(f, args, sources))
            .OrderByDescending(f => f.Take(args.Length).Count(a => a.IsClosed)).ToList();
        if (args.Length > 0 && forms.Count > 1 && forms[0].Length > 0 && forms[0][0].IsLiteral) forms = [forms[0]];

        var items = new List<ConsoleOption>();
        var usages = new List<ConsoleUsage>();
        bool accepted = false, closed = false;
        ConsoleArg? first = null;
        foreach (ConsoleArg[] form in forms)
        {
            ConsoleArg? here = At(form, args.Length);
            usages.Add(Usage(command, form, here is null ? -1 : Array.IndexOf(form, here) + 1, sources));
            if (here is null) continue;
            first ??= here;
            closed |= here.IsClosed;
            accepted |= typed.Length == 0 || here.Accepts(typed, sources);
            // The rest of a sentence is not something to complete.
            if (!here.TakesRest || args.Length < form.Length) items.AddRange(here.Options(sources));
        }
        List<ConsoleOption> matches = ConsoleCatalog.Matching(typed, items);

        string problem = "";
        if (forms.Count == 0) problem = Problem(command, args, sources);
        else if (first is null) problem = typed.Length > 0 ? I18n.T("str.cmd.err.many") : "";
        else if (closed && !accepted && matches.Count == 0) problem = Problem(first, sources);
        if (usages.Count == 0) usages.AddRange(command.Forms.Select(f => Usage(command, f, -1, sources)));

        return new ConsoleCompletion(start, end - start, matches, usages, I18n.T(command.HelpKey), problem) { Settled = IsSettled(matches, word) };
    }

    private static bool IsSettled(List<ConsoleOption> options, string word) =>
        options.Count == 1 && options[0].Value.Equals(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether something else can be written after this line.</summary>
    public static bool TakesMore(string text, ConsoleSources sources)
    {
        string[] words = text.TrimStart('/').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || ConsoleCatalog.Find(words[0]) is not { } command) return false;
        string[] args = words[1..];
        return command.Forms.Any(f => f.Length > args.Length && Fits(f, args, sources));
    }

    private static ConsoleArg? At(ConsoleArg[] form, int index) =>
        index < form.Length ? form[index] : form.Length > 0 && form[^1].TakesRest ? form[^1] : null;

    private static bool Fits(ConsoleArg[] form, string[] args, ConsoleSources sources)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (At(form, i) is not { } arg || !arg.Accepts(args[i], sources)) return false;
        }
        return true;
    }

    private static ConsoleUsage Usage(ConsoleCommand command, ConsoleArg[] form, int active, ConsoleSources sources) =>
        new(form.Select(a => a.Label(sources)).Prepend("/" + command.Name).ToList(), active);

    /// <summary>The first word that does not fit in any way of writing the command.</summary>
    private static string Problem(ConsoleCommand command, string[] args, ConsoleSources sources)
    {
        for (int n = 1; n <= args.Length; n++)
        {
            if (command.Forms.Any(f => Fits(f, args[..n], sources))) continue;
            ConsoleArg? wrong = command.Forms.Where(f => Fits(f, args[..(n - 1)], sources)).Select(f => At(f, n - 1)).FirstOrDefault(a => a is not null);
            return wrong is null ? I18n.T("str.cmd.err.many") : $"{args[n - 1]}: {Problem(wrong, sources)}";
        }
        return "";
    }

    private static string Problem(ConsoleArg arg, ConsoleSources sources) =>
        I18n.F("str.cmd.err.expected", arg.Label(sources).Trim('[', ']', '<', '>'));
}
