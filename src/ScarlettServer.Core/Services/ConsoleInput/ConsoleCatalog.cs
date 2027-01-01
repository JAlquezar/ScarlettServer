using ScarlettServer.Services.Net;
using static ScarlettServer.Services.ConsoleArg;

namespace ScarlettServer.Services;

/// <summary>A command and the ways of writing it. Its help is <c>str.cmd.(name)</c> in the language files.</summary>
public sealed record ConsoleCommand(string Name, params ConsoleArg[][] Forms)
{
    /// <summary>Only in the console of the server without a window.</summary>
    public bool TerminalOnly { get; init; }
    public string HelpKey => "str.cmd." + Name;

    public IEnumerable<string> Usages(ConsoleSources sources, Func<string, string>? texts = null) =>
        Forms.Select(f => string.Join(' ', f.Select(a => a.Label(sources, texts)).Prepend("/" + Name)));
}

/// <summary>
/// The commands of the server console, for the completion, for /help and for the interpreter: it runs nothing that is not here,
/// so a new command cannot be left without its help.
/// </summary>
public static class ConsoleCatalog
{
    private static readonly ConsoleArg Density = Number("density", 0, 1.5,
        new ConsoleOption("off"), new ConsoleOption("low", Note: "0.4"), new ConsoleOption("normal", Note: "1.0"));

    private static readonly ConsoleArg[] None = [];

    public const int MaxRestartWait = 86400;

    public static IReadOnlyList<ConsoleCommand> Commands { get; } =
    [
        new("help", [From("command", _ => Commands!.Where(c => !c.TerminalOnly).Select(c => new ConsoleOption(c.Name, c.HelpKey))).Maybe()]),
        new("announce", [Rest("message")]),
        new("weather", [Choice("weather", WorldSyncService.WeatherSettings), Number("seconds", 0, 600).Maybe()]),
        new("time", [Number("hour", 0, 23), Number("minute", 0, 59).Maybe()]),
        new("mode", [Choice("mode", WorldSyncService.ValidGameModes)]),
        new("preset", [Choice("preset", WorldPresetService.Presets.Select(p => new ConsoleOption(p.Id, Note: p.Name)).ToArray())]),
        new("ff", [OnOff()]),
        new("traffic", [Density]),
        new("peds", [Density]),
        new("cops", [OnOff()]),
        new("sharedtraffic", [OnOff()]),
        new("entities", [Choice("entities", Explained("entities", "off", "vehicles", "traffic", "all")).Maybe()]),
        new("livemenus", [OnOff().Maybe()]),
        new("bot",
            [Choice("bot", Explained("bot", "foot", "drive", "passenger", "pickup", "convoy", "handoff", "mirror", "combat", "medic", "patient")),
                From("vehicle", _ => RageHashHelper.KnownVehicleModels.Select(m => new ConsoleOption($"0x{m:X16}"))).Maybe()],
            [Literal("double", "str.cmd.bot.double"), Number("meters", 1, 20).Maybe()],
            [Literal("squad", "str.cmd.bot.squad")],
            [Literal("record", "str.cmd.bot.record"), Word("route"), Player().Maybe()],
            [Literal("save", "str.cmd.bot.save")],
            [Literal("play", "str.cmd.bot.play"), From("route", s => s.Routes()), Literal("once", "str.cmd.bot.once").Maybe()],
            [Literal("routes", "str.cmd.bot.routes")],
            [Literal("forget", "str.cmd.bot.forget"), From("route", s => s.Routes())],
            [Literal("clear", "str.cmd.bot.clear")]),
        new("players", None),
        new("kick", [Player(), Rest("reason").Maybe()]),
        new("ban", [Player(), BanTime().Maybe(), Rest("reason").Maybe()]),
        new("unban", [From("ban", s => s.Bans())]),
        new("bans", None),
        new("test_ace", [Player(), Word("ace")]),
        new("warn", [Player(), Rest("reason").Maybe()]),
        new("mute", [Player()]),
        new("unmute", [Player()]),
        new("tp", [Player(), Word("x"), Word("y"), Word("z")]),
        new("bring", [Player()]),
        new("god", [Player(), OnOff().Maybe()]),
        new("heal", [Player()]),
        new("nopolice", [Player(), OnOff().Maybe()]),
        new("wanted", [Player(), Number("stars", 0, 6)]),
        new("fix", [Player()]),
        new("car", [Player(), From("vehicle", _ => WorldCatalogService.VerifiedVehicles.Select(v => new ConsoleOption(v.Id, Note: v.Label)))]),
        new("give", [Player(), From("item", _ => WorldCatalogService.GetBuiltInPresets().Select(i => new ConsoleOption(i.Id, Note: i.Name))), Number("quantity", 1, 9999).Maybe()]),
        new("bucket", [Player(), Number("bucket", 0, int.MaxValue)]),
        new("creator", [OnOff()], [Player()]),
        new("resetkey", [From("player", s => s.KnownPlayers())]),
        new("voice", [OnOff()]),
        new("resource",
            [Literal("reload", "str.cmd.resource.reload").Maybe()],
            [Literal("start", "str.cmd.resource.start"), From("resource", s => s.Resources(false))],
            [Literal("restart", "str.cmd.resource.restart"), From("resource", s => s.Resources(true))],
            [Literal("stop", "str.cmd.resource.stop"), From("resource", s => s.Resources(true))],
            [Literal("test", "str.cmd.resource.test"), From("resource", s => s.Resources(false))],
            [Literal("usage", "str.cmd.resource.usage")],
            [Literal("new", "str.cmd.resource.new"), Choice("template", Explained("resource.new", "empty", "page", "phone")), Word("newname"), Choice("language", new ConsoleOption("js")).Maybe()]),
        new("bazaar",
            [Literal("find", "str.cmd.bazaar.find").Maybe(), Rest("bazaartext").Maybe()],
            [Literal("info", "str.cmd.bazaar.info"), From("bazaaritem", s => s.Bazaar(false).Concat(s.Bazaar(true)))],
            [Literal("install", "str.cmd.bazaar.install"), From("bazaaritem", s => s.Bazaar(false))],
            [Literal("update", "str.cmd.bazaar.update"), From("bazaaritem", s => s.Bazaar(true).Prepend(new ConsoleOption("all")))],
            [Literal("remove", "str.cmd.bazaar.remove"), From("bazaaritem", s => s.Bazaar(true))],
            [Literal("trust", "str.cmd.bazaar.trust")]),
        new("model",
            [Literal("list", "str.cmd.model.list").Maybe()],
            [Literal("add", "str.cmd.model.add"), Rest("glbfile")],
            [Literal("remove", "str.cmd.model.remove"), From("ownmodel", s => s.OwnModels())]),
        new("ports", [OnOff().Maybe()], [Literal("check", "str.cmd.ports.check")]),
        new("oneport", [OnOff().Maybe()]),
        new("invite", [OnOff().Maybe()]),
        new("downloads", [OnOff().Maybe()], [Number("mbps", 1, 10000), Number("mbpseach", 1, 10000).Maybe()]),
        new("netcut", [Number("seconds", 1, ScarlettUdpRelay.MaxNetCutSeconds).Maybe()]),
        new("cipher", [Choice("cipher", Explained("cipher", "chacha", "aes")).Maybe()]),
        new("netbatch", [OnOff().Maybe()]),
        new("netsave", [OnOff().Maybe()]),
        new("synchz",
            [Choice("synchz", Explained("synchz", "low", "normal", "high", "max")).Maybe()],
            [Choice("synchzpart", Explained("synchz", "foot", "cars", "traffic")), Number("hz", SyncRates.Least, SyncRates.Most)]),
        new("trafficlimit", [Number("cars", 16, 110).Maybe()]),
        new("keepcars", [OnOff().Maybe()], [Number("minutes", 0, EntityRegistryOptions.MostKeepMinutes)]),
        new("carsteal", [OnOff().Maybe()]),
        new("oldlaunchers", [OnOff().Maybe()]),
        new("names",
            [OnOff().Maybe()],
            [Literal("block", "str.cmd.names.block"), Word("nameword")],
            [Literal("allow", "str.cmd.names.allow"), From("nameword", s => s.NameWords())]),
        new("netstats", None),
        new("worldlog", [OnOff().Maybe()]),
        new("areahost", None),
        new("clientscripts", [OnOff().Maybe()]),
        new("nui", [Choice("nui", Explained("nui", "on", "window", "off")).Maybe()]),
        new("pvp", [Choice("pvp", Explained("pvp", "on", "opt-in", "teams", "off")).Maybe()]),
        new("natives", [Choice("natives", Explained("natives", "all", "checked")).Maybe()], [OnOff(), Word("nativename")]),
        new("dialect",
            [Choice("dialect", Explained("dialect", "fivem", "gta6", "auto")).Maybe()],
            [From("resource", s => s.Resources(true)), Choice("dialect", Explained("dialect", "fivem", "gta6", "auto"))]),
        new("base", [OnOff().Maybe()], [From("baseresource", _ => [.. Resources.BaseResources.Modules.Select(m => m.Id).Union(Resources.BaseResources.Names).Select(n => new ConsoleOption(n))]), Choice("onoff", Explained("base", "on", "off", "copy"))]),
        new("web", [OnOff().Maybe()], [Literal("allow", "str.cmd.web.allow"), Word("webplace")], [Literal("forget", "str.cmd.web.forget"), From("webplace", s => s.WebPlaces())]),
        new("import", [Word("serverfolder")]),
        new("db", [OnOff().Maybe()], [Literal("import", "str.cmd.db.import"), Word("sqlfile")], [Literal("tables", "str.cmd.db.tables"), OnOff().Maybe()]),
        new("frameworks", [OnOff().Maybe()]),
        new("js", [OnOff().Maybe()]),
        new("set", [Word("setting"), Rest("settingvalue").Maybe()]),
        new("setr", [Word("setting"), Rest("settingvalue").Maybe()]),
        new("fullsync", [OnOff().Maybe()], [Choice("fullsyncpart", Explained("fullsync", [.. FullSyncParts.Names])), OnOff()]),
        new("anticheat",
            [Choice("anticheat", Explained("anticheat", "off", "record")).Maybe()],
            [Choice("anticheatrule", Explained("anticheat", [.. Security.AntiCheatPenalty.Rules])), Choice("penalty", Explained("penalty", "off", "kick", "ban")), BanTime().Maybe()]),
        new("webhooks", None),
        new("staffshift",
            [Player().Maybe(), Word("role").Maybe(), Number("minutes", 1, 1440).Maybe()],
            [Literal("end", "str.cmd.staffshift.end"), From("player", s => s.Shifts())]),
        new("approve", [From("approval", s => s.Approvals()), From("decision", _ => [new ConsoleOption("reject", "str.cmd.approve.reject")]).Maybe()]),
        new("kvp", [Word("resource"), Rest("keyvalue")]),
        new("statebag", [Word("bag"), Rest("keyvalue")]),
        new("clear", None),
        new("restart",
            [Number("seconds", 0, MaxRestartWait).Maybe()],
            [Literal("now", "str.cmd.restart.now")],
            [Literal("cancel", "str.cmd.restart.cancel")],
            [Literal("every", "str.cmd.restart.every"), Number("minutes", 0, 1440)]),
        new("stop", None) { TerminalOnly = true },
    ];

    public static ConsoleCommand? Find(string name) => Commands.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The command that somebody meant when writing this, if there is one.</summary>
    public static string? Nearest(string typed) =>
        Matching(typed, Commands.Where(c => !c.TerminalOnly).Select(c => new ConsoleOption(c.Name))).FirstOrDefault()?.Value;

    /// <summary>Those that start like the text. Without any, those that contain it, and then those that a slip would explain.</summary>
    internal static List<ConsoleOption> Matching(string typed, IEnumerable<ConsoleOption> options)
    {
        List<ConsoleOption> all = options.DistinctBy(o => o.Value, StringComparer.OrdinalIgnoreCase).ToList();
        if (typed.Length == 0) return all;
        List<ConsoleOption> found = all.Where(o => o.Value.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0 && typed.Length > 1) found = all.Where(o => o.Value.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count > 0 || typed.Length < 3) return found;
        int slips = typed.Length < 6 ? 1 : 2;
        return all.Select(o => (Option: o, Slips: Slips(typed.ToLowerInvariant(), o.Value.ToLowerInvariant())))
            .Where(o => o.Slips <= slips).OrderBy(o => o.Slips).Select(o => o.Option).ToList();
    }

    /// <summary>Letters to add, remove, change or swap with the next one to go from one word to the other.</summary>
    internal static int Slips(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int same = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + same);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        }
        return d[a.Length, b.Length];
    }

    private static ConsoleOption[] Explained(string command, params string[] words) =>
        words.Select(w => new ConsoleOption(w, $"str.cmd.{command}.{w}")).ToArray();
}
