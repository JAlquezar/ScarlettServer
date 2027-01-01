using System.IO;
using System.Reflection;
using System.Text.Json;

namespace ScarlettServer.Services.Import;

/// <summary>What the scripts of each side can call here, and why some functions of FiveM and VI-MP are not there. A test keeps the lists right.</summary>
public static class OfferedFunctions
{
    private static readonly Lazy<HashSet<string>> ServerNames = new(() => All("server")), ClientNames = new(() => All("client"));
    private static readonly Lazy<Dictionary<(bool Client, string Name), JsonElement>> Reasons = new(ReadReasons);

    private static readonly Lazy<Dictionary<string, string>> ServerIdle = new(() => WithWhy("compat/functions-idle-server.txt")), ClientIdle = new(() => WithWhy("compat/functions-idle-client.txt"));
    private static readonly Lazy<Dictionary<string, string>> IdleInSpanish = new(() => ReadIdle("idle")), IdleInPortuguese = new(() => ReadIdle("idlePt"));

    public static IReadOnlySet<string> Of(bool client) => (client ? ClientNames : ServerNames).Value;

    /// <summary>Null when nobody wrote it down: it is a function of GTA V, or of a program that is not here.</summary>
    public static string? WhyNot(bool client, string name) =>
        Reasons.Value.TryGetValue((client, name), out JsonElement why) ? why.GetProperty(I18n.CurrentCode switch { "es" => "why", "pt" => "pt", _ => "en" }).GetString() : null;

    /// <summary>The ones that answer, so that the script goes on, and do nothing. Null when it is not one of them.</summary>
    public static string? WhyIdle(bool client, string name) =>
        !(client ? ClientIdle : ServerIdle).Value.TryGetValue(name, out string? why) ? null : InOtherLanguage?.TryGetValue(why, out string? said) == true ? said : Sentence(why);

    /// <summary>The names of all of those.</summary>
    public static IReadOnlyCollection<string> Idle(bool client) => (client ? ClientIdle : ServerIdle).Value.Keys;

    private static IReadOnlyDictionary<string, string>? InOtherLanguage => I18n.CurrentCode switch { "es" => IdleInSpanish.Value, "pt" => IdleInPortuguese.Value, _ => null };

    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..] + ".";

    private static Dictionary<string, string> WithWhy(string file) => Names(file).Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

    private static Dictionary<string, string> ReadIdle(string list)
    {
        using JsonDocument doc = JsonDocument.Parse(Read("compat/reasons.json"));
        return doc.RootElement.GetProperty(list).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
    }

    private static string Read(string name)
    {
        using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not inside the program");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private static HashSet<string> Names(string file) => [.. Read(file).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The ones of FiveM, and the ones that only Scarlett has.</summary>
    private static HashSet<string> All(string side) => [.. Names($"compat/functions-{side}.txt"), .. Names($"compat/functions-own-{side}.txt")];

    private static Dictionary<(bool, string), JsonElement> ReadReasons()
    {
        var all = new Dictionary<(bool, string), JsonElement>();
        using JsonDocument doc = JsonDocument.Parse(Read("compat/reasons.json"));
        foreach (JsonElement r in doc.RootElement.GetProperty("reasons").EnumerateArray())
            foreach (JsonElement side in r.GetProperty("sides").EnumerateArray())
                foreach (JsonElement name in r.GetProperty("names").EnumerateArray())
                    all[(side.GetString() == "client", name.GetString()!)] = r.Clone();
        return all;
    }
}
