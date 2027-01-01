using System.Globalization;

namespace ScarlettServer.Services;

/// <summary>Something that can be written in a place of a command. The help is a key of the language files, or a text as it is.</summary>
public sealed record ConsoleOption(string Value, string HelpKey = "", string Note = "")
{
    public string Help => HelpKey.Length > 0 ? I18n.T(HelpKey) : Note;
}

/// <summary>What the console knows about the server at this moment.</summary>
public sealed class ConsoleSources
{
    public Func<IEnumerable<ConsoleOption>> Online { get; init; } = () => [];
    public Func<IEnumerable<ConsoleOption>> KnownPlayers { get; init; } = () => [];
    public Func<bool, IEnumerable<ConsoleOption>> Resources { get; init; } = _ => [];
    public Func<IEnumerable<ConsoleOption>> Approvals { get; init; } = () => [];
    public Func<IEnumerable<ConsoleOption>> Shifts { get; init; } = () => [];
    /// <summary>The ones that /bot record made.</summary>
    public Func<IEnumerable<ConsoleOption>> Routes { get; init; } = () => [];
    public Func<IEnumerable<ConsoleOption>> Bans { get; init; } = () => [];
    public Func<IEnumerable<ConsoleOption>> WebPlaces { get; init; } = () => [];
    public Func<IEnumerable<ConsoleOption>> NameWords { get; init; } = () => [];
    /// <summary>The ones that /model add made.</summary>
    public Func<IEnumerable<ConsoleOption>> OwnModels { get; init; } = () => [];
    /// <summary>True for the ones of the bazaar that this server has.</summary>
    public Func<bool, IEnumerable<ConsoleOption>> Bazaar { get; init; } = _ => [];

    public static ConsoleSources From(ServerApiHost host) => new()
    {
        // The commands are split by spaces, so a name that has them is offered by its id.
        Online = () => host.GetOnlineSessions().Select(s => s.Username.Length == 0 || s.Username.Contains(' ')
            ? new ConsoleOption(s.PlayerId, Note: s.Username)
            : new ConsoleOption(s.Username, Note: s.PlayerId)),
        KnownPlayers = () => host.Players.GetAll().Select(p => new ConsoleOption(p.PlayerId, Note: p.Username)),
        Resources = running => host.Resources.GetAll()
            .Where(r => host.Resources.IsRunning(r.Id) == running)
            .Select(r => new ConsoleOption(r.Id, Note: r.Name)),
        Approvals = () => host.Staff.GetApprovals("pending").Select(a => new ConsoleOption(a.Id, Note: $"{a.Action} {a.Target}")),
        WebPlaces = () => host.WebPlaces.Select(p => new ConsoleOption(p)),
        NameWords = () => host.NameWords.Select(w => new ConsoleOption(w)),
        Bans = () => host.Moderation.GetActiveBans().Select(b => new ConsoleOption(b.Id, Note: $"{b.Username ?? b.PlayerId ?? b.IpAddress}: {b.Reason}")),
        OwnModels = () => Services.OwnModels.OwnModelFolder.Names(host.Resources.DirectoryPath).Select(n => new ConsoleOption(n)),
        Bazaar = installed => host.KnownBazaar.Where(r => r.Installed is not null == installed).Select(r => new ConsoleOption(r.Item.Id, Note: r.Item.Title)),
        Routes = () => host.Routes.All().Select(r => new ConsoleOption(r.Name)),
        Shifts = () => host.Staff.GetActiveShifts().Select(s => new ConsoleOption(s.PlayerId, Note: s.Role)),
    };
}

/// <summary>One place of a command.</summary>
public sealed class ConsoleArg
{
    private const int MaxInlineOptions = 6;

    private ConsoleArg(string name) => Name = name;

    /// <summary>The word itself in a literal, and otherwise the end of its key in the language files.</summary>
    public string Name { get; }
    public bool IsLiteral { get; private init; }
    public bool IsOptional { get; private init; }
    /// <summary>It takes the rest of the line, spaces included.</summary>
    public bool TakesRest { get; private init; }
    /// <summary>Only the options are valid, or a number inside of the range.</summary>
    public bool IsClosed { get; private init; }
    public (double Min, double Max)? Range { get; private init; }
    public Func<ConsoleSources, IEnumerable<ConsoleOption>> Options { get; private init; } = _ => [];

    public static ConsoleArg Literal(string word, string helpKey = "") =>
        new(word) { IsLiteral = true, IsClosed = true, Options = _ => [new ConsoleOption(word, helpKey)] };

    public static ConsoleArg Choice(string name, params ConsoleOption[] options) => new(name) { IsClosed = true, Options = _ => options };
    public static ConsoleArg Choice(string name, IEnumerable<string> options) => Choice(name, options.Select(o => new ConsoleOption(o)).ToArray());
    public static ConsoleArg OnOff() => Choice("onoff", "on", "off");
    private static ConsoleArg Choice(string name, params string[] options) => Choice(name, (IEnumerable<string>)options);

    public static ConsoleArg Number(string name, double min, double max, params ConsoleOption[] words) =>
        new(name) { IsClosed = true, Range = (min, max), Options = _ => words };

    public static ConsoleArg From(string name, Func<ConsoleSources, IEnumerable<ConsoleOption>> options) => new(name) { Options = options };
    public static ConsoleArg Player() => From("player", s => s.Online());
    public static ConsoleArg BanTime() => From("bantime", _ => [new ConsoleOption("2h"), new ConsoleOption("1d"), new ConsoleOption("7d"), new ConsoleOption("30d"), new ConsoleOption("perm")]);
    public static ConsoleArg Word(string name) => new(name);
    public static ConsoleArg Rest(string name) => new(name) { TakesRest = true };

    public ConsoleArg Maybe() => new(Name)
    {
        IsLiteral = IsLiteral, IsOptional = true, TakesRest = TakesRest, IsClosed = IsClosed, Range = Range, Options = Options,
    };

    public bool Accepts(string token, ConsoleSources sources) =>
        !IsClosed
        || (Range is { } r && double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= r.Min && v <= r.Max)
        || Options(sources).Any(o => o.Value.Equals(token, StringComparison.OrdinalIgnoreCase));

    /// <summary>As it is shown in the usage of the command, in the language of the server or with other texts.</summary>
    public string Label(ConsoleSources sources, Func<string, string>? texts = null)
    {
        string text;
        if (IsLiteral) text = Name;
        else
        {
            string[] words = IsClosed ? Options(sources).Select(o => o.Value).ToArray() : [];
            string range = Range is { } r ? string.Create(CultureInfo.InvariantCulture, $"{r.Min:0.##}..{r.Max:0.##}") : "";
            string name = (texts ?? I18n.T)("str.cmd.arg." + Name);
            text = (words.Length, range.Length) switch
            {
                (> 0 and <= MaxInlineOptions, 0) => string.Join('|', words),
                (> 0, > 0) => range + "|" + string.Join('|', words),
                (_, > 0) => name + ": " + range,
                _ => name,
            };
        }
        return IsOptional ? $"[{text}]" : IsLiteral ? text : $"<{text}>";
    }
}
