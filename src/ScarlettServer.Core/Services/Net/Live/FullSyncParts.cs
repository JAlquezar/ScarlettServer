namespace ScarlettServer.Services.Net;

/// <summary>The names of the parts of the full synchronization, for the console and the settings.</summary>
public static class FullSyncParts
{
    public static IReadOnlyList<string> Names { get; } =
        Enum.GetValues<LiveParts>().Where(p => p != LiveParts.None).Select(p => p.ToString().ToLowerInvariant()).ToArray();

    /// <summary>What a list like "dents,rooms" switches off. A name that does not exist switches nothing.</summary>
    public static LiveParts Off(string? names)
    {
        LiveParts off = LiveParts.None;
        foreach (string name in (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) off |= One(name);
        return off;
    }

    public static string With(string? names, string part, bool on)
    {
        LiveParts off = on ? Off(names) & ~One(part) : Off(names) | One(part);
        return string.Join(',', Names.Where(n => (off & One(n)) != 0));
    }

    private static LiveParts One(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase) ? Enum.Parse<LiveParts>(name, ignoreCase: true) : LiveParts.None;
}
