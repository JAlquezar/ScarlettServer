namespace ScarlettServer.Services.Security;

/// <summary>What the owner wants done with whoever breaks a rule again and again. For nobody and nothing until the owner says so: see /anticheat.</summary>
/// <param name="BanTime">Empty for a kick, a time such as 1d, or perm.</param>
public sealed record AntiCheatPenalty(AntiCheatRule Rule, string BanTime)
{
    public const string Kick = "kick", Ban = "ban", Forever = "perm";
    public static IReadOnlyList<string> Rules { get; } = Enum.GetNames<AntiCheatRule>().Select(n => n.ToLowerInvariant()).ToArray();

    public bool IsBan => BanTime.Length > 0;
    public TimeSpan? Time => ModerationService.TryParseTime(BanTime, out TimeSpan time) ? time : null;

    private string Name => Rule.ToString().ToLowerInvariant();
    public override string ToString() => IsBan ? $"{Name}={Ban}:{BanTime}" : $"{Name}={Kick}";

    /// <summary>The list that the file keeps, such as "teleport=kick,speed=ban:1d". What is not understood punishes nobody.</summary>
    public static IReadOnlyList<AntiCheatPenalty> Read(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(One).OfType<AntiCheatPenalty>().DistinctBy(p => p.Rule).OrderBy(p => p.Rule).ToList();

    /// <summary>The list with one rule changed. Nothing if it is not a rule, a penalty or a time.</summary>
    public static string? With(string? text, string rule, string penalty, string time)
    {
        if (!Rules.Contains(rule, StringComparer.OrdinalIgnoreCase)) return null;
        IEnumerable<AntiCheatPenalty> others = Read(text).Where(p => !p.Name.Equals(rule, StringComparison.OrdinalIgnoreCase));
        if (penalty.Equals("off", StringComparison.OrdinalIgnoreCase)) return string.Join(',', others);
        bool ban = penalty.Equals(Ban, StringComparison.OrdinalIgnoreCase);
        return One(ban ? $"{rule}={Ban}:{(time.Length > 0 ? time : "1d")}" : $"{rule}={penalty}") is { } wanted
            ? string.Join(',', others.Append(wanted).OrderBy(p => p.Rule)) : null;
    }

    private static AntiCheatPenalty? One(string text)
    {
        string[] sides = text.ToLowerInvariant().Split('=', 2);
        if (sides.Length != 2 || !Rules.Contains(sides[0].Trim())) return null;
        var rule = Enum.Parse<AntiCheatRule>(sides[0].Trim(), ignoreCase: true);
        string[] what = sides[1].Trim().Split(':', 2);
        if (what[0] == Kick && what.Length == 1) return new(rule, "");
        return what[0] == Ban && what.Length == 2 && (what[1] == Forever || ModerationService.TryParseTime(what[1], out _)) ? new(rule, what[1]) : null;
    }
}
