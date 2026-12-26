namespace ScarlettServer.Services.Scripting;

/// <summary>
/// In which units a resource speaks. FiveM: degrees, and the engine of a car from 0 to 1000. Gta6: what the game itself uses, radians
/// and from 0 to 1, that is also what the resources written for VI-MP expect.
/// </summary>
public enum ScriptDialect { FiveM, Gta6 }

/// <summary>Which one each resource gets, and why. The console says it when the resource starts.</summary>
public static class ResourceDialect
{
    /// <summary>The name of the setting: alone for the whole server, and followed by "_" and the resource for one of them.</summary>
    public const string Setting = "scarlett_dialect";

    public static string NameOf(ScriptDialect d) => d == ScriptDialect.Gta6 ? "gta6" : "fivem";

    public static ScriptDialect? Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "fivem" or "gta5" => ScriptDialect.FiveM,
        "gta6" or "vimp" => ScriptDialect.Gta6,
        _ => null,
    };

    /// <summary>The ones chosen with /dialect, from the text that the configuration keeps.</summary>
    public static Dictionary<string, ScriptDialect> Chosen(string? text)
    {
        var all = new Dictionary<string, ScriptDialect>(StringComparer.OrdinalIgnoreCase);
        foreach (string one in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (one.Split('=', 2) is [{ Length: > 0 } name, string value] && Parse(value) is { } d) all[name] = d;
        return all;
    }

    /// <summary>The same text with another choice. "auto" leaves the resource as if nobody had chosen.</summary>
    public static string With(string? text, string name, string value)
    {
        Dictionary<string, ScriptDialect> all = Chosen(text);
        if (Parse(value) is { } d) all[name] = d; else all.Remove(name);
        return string.Join(',', all.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => $"{e.Key}={NameOf(e.Value)}"));
    }

    /// <summary>What Decide asks for, taken from that text.</summary>
    public static string? SettingFrom(string? text, string setting)
    {
        string name = setting.Length > Setting.Length ? setting[(Setting.Length + 1)..] : "*";
        return Chosen(text).TryGetValue(name, out ScriptDialect d) ? NameOf(d) : null;
    }

    /// <param name="setting">What the owner of the server chose under that name, or null.</param>
    public static (ScriptDialect Dialect, string Why) Decide(ParsedResourceManifest m, Func<string, string?> setting)
    {
        if (Parse(setting($"{Setting}_{m.Id}")) is { } chosen) return (chosen, "chosen in this server");
        if (Parse(m.Metadata.First(Setting)) is { } written) return (written, "its manifest says so");
        if (m.FromVimp) return (ScriptDialect.Gta6, "it brings the file of the VI-MP catalogue");
        List<string> games = m.Metadata.All("game").Select(g => g.ToLowerInvariant()).ToList();
        if (games.Contains("gta6")) return (ScriptDialect.Gta6, "game 'gta6'");
        if (games.Contains("gta5")) return (ScriptDialect.FiveM, "game 'gta5'");
        return (Parse(setting(Setting)) ?? ScriptDialect.FiveM, "the one of the server");
    }
}
