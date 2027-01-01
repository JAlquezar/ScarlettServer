using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
namespace ScarlettServer.Services;

public sealed record LocaleDescriptor(string Code, string Name, string NativeName, string Authors, string Source)
{
    public string DisplayLabel =>
        string.Equals(Name, NativeName, StringComparison.OrdinalIgnoreCase)
            ? $"{Name} ({Code})"
            : $"{NativeName} / {Name} ({Code})";
}

internal sealed class LocalePack
{
    public LocaleMeta? _meta { get; set; }
    public Dictionary<string, string>? Strings { get; set; }
}

internal sealed class LocaleMeta
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string NativeName { get; set; } = "";
    public string Authors { get; set; } = "";
}

/// <summary>
/// Runtime JSON localization with embedded EN/ES/PT packs, community drop-in discovery in
/// <c>locales\</c>, live host resource callback, and English fallback.
/// </summary>
public static class I18n
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>The ones that come inside the program, in the order of the button that changes them.</summary>
    public static IReadOnlyList<string> BuiltInCodes { get; } = ["en", "es", "pt"];

    private static readonly Dictionary<string, string> ActiveStrings = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> FallbackStrings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Before a language is chosen, and with a pack from an older version, the text exists too.</summary>
    private static readonly Lazy<Dictionary<string, string>> BuiltIn = new(() =>
        TryLoadEmbedded("en", out LocalePack? pack) && pack?.Strings is { } strings ? new(strings, StringComparer.OrdinalIgnoreCase) : []);

    public static event Action? LanguageChanged;
    public static Action<IReadOnlyDictionary<string, string>>? OnResourcesApplied { get; set; }

    public static string CurrentCode { get; private set; } = "es";

    public static string NextBuiltIn(string code) => BuiltInCodes[(BuiltInCodes.ToList().FindIndex(c => code.StartsWith(c, StringComparison.OrdinalIgnoreCase)) + 1) % BuiltInCodes.Count];
    public static string AppLocalesDir => Path.Combine(AppContext.BaseDirectory, "locales");

    public static IReadOnlyList<LocaleDescriptor> DiscoverLocales(string? extraDir = null)
    {
        var map = new Dictionary<string, (LocaleDescriptor Desc, LocalePack Pack)>(StringComparer.OrdinalIgnoreCase);
        foreach (string code in BuiltInCodes)
        {
            if (TryLoadEmbedded(code, out LocalePack? pack) && pack is not null)
                RegisterPack(map, code, pack, "built-in");
        }

        ScanDiskDirectory(AppLocalesDir, "app", map);
        if (!string.IsNullOrWhiteSpace(extraDir))
            ScanDiskDirectory(extraDir, "custom", map);

        return map.Values.Select(v => v.Desc).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string ResolveCode(string? requested, string? extraDir = null)
    {
        if (!string.IsNullOrWhiteSpace(requested) && !string.Equals(requested, "auto", StringComparison.OrdinalIgnoreCase))
            return requested.Trim();

        var available = DiscoverLocales(extraDir).Select(d => d.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        CultureInfo ui = CultureInfo.CurrentUICulture;
        if (available.Contains(ui.Name)) return ui.Name;
        if (available.Contains(ui.TwoLetterISOLanguageName)) return ui.TwoLetterISOLanguageName;
        return ui.TwoLetterISOLanguageName.Equals("es", StringComparison.OrdinalIgnoreCase) ? "es" : "en";
    }

    public static void Apply(string? requestedCode, string? extraDir = null)
    {
        var map = new Dictionary<string, (LocaleDescriptor Desc, LocalePack Pack)>(StringComparer.OrdinalIgnoreCase);
        foreach (string code in BuiltInCodes)
        {
            if (TryLoadEmbedded(code, out LocalePack? emb) && emb is not null)
                RegisterPack(map, code, emb, "built-in");
        }

        ScanDiskDirectory(AppLocalesDir, "app", map);
        if (!string.IsNullOrWhiteSpace(extraDir))
            ScanDiskDirectory(extraDir, "custom", map);

        FallbackStrings.Clear();
        if (map.TryGetValue("en", out var enEntry) && enEntry.Pack.Strings is not null)
        {
            foreach (var kv in enEntry.Pack.Strings)
                FallbackStrings[kv.Key] = kv.Value;
        }

        string target = ResolveCode(requestedCode, extraDir);
        if (!map.ContainsKey(target))
            target = map.ContainsKey("en") ? "en" : map.Keys.FirstOrDefault() ?? "en";

        ActiveStrings.Clear();
        foreach (var kv in FallbackStrings)
            ActiveStrings[kv.Key] = kv.Value;

        if (map.TryGetValue(target, out var chosen) && chosen.Pack.Strings is not null)
        {
            foreach (var kv in chosen.Pack.Strings)
            {
                if (!string.IsNullOrEmpty(kv.Value))
                    ActiveStrings[kv.Key] = kv.Value;
            }
        }

        CurrentCode = target;
        OnResourcesApplied?.Invoke(GetActiveStringsSnapshot());
        LanguageChanged?.Invoke();
    }

    public static IReadOnlyDictionary<string, string> GetActiveStringsSnapshot() =>
        new Dictionary<string, string>(ActiveStrings, StringComparer.OrdinalIgnoreCase);

    public static string T(string key) =>
        ActiveStrings.TryGetValue(key, out string? v)
            ? v
            : (FallbackStrings.TryGetValue(key, out string? fb) || BuiltIn.Value.TryGetValue(key, out fb) ? fb : key);

    /// <summary>A text in another language than the one in use, without changing it. No language is the one of this computer.</summary>
    public static string TextIn(string? code, string key) =>
        TryLoadEmbedded(ResolveCode(code), out LocalePack? pack) && pack?.Strings?.TryGetValue(key, out string? text) == true ? text : T(key);

    public static string F(string key, params object?[] args)
    {
        string fmt = T(key);
        try { return string.Format(CultureInfo.CurrentCulture, fmt, args); }
        catch (FormatException) { return fmt; }
    }

    public static string ExportTemplate(string destDir)
    {
        Directory.CreateDirectory(destDir);
        string destFile = Path.Combine(destDir, "template-en.json");
        if (TryReadEmbeddedText("en", out string text))
        {
            File.WriteAllText(destFile, text);
            return destFile;
        }

        var doc = new
        {
            _meta = new { code = "xx", name = "Language Name", nativeName = "Native Name", authors = "Your Name" },
            strings = FallbackStrings.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value),
        };
        File.WriteAllText(destFile, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
        return destFile;
    }

    private static void ScanDiskDirectory(string dir, string source, Dictionary<string, (LocaleDescriptor, LocalePack)> map)
    {
        if (!Directory.Exists(dir)) return;
        foreach (string file in Directory.EnumerateFiles(dir, "*.json", SearchOption.TopDirectoryOnly))
        {
            string code = Path.GetFileNameWithoutExtension(file);
            if (code.StartsWith("template", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                LocalePack? pack = JsonSerializer.Deserialize<LocalePack>(File.ReadAllText(file), JsonOptions);
                if (pack?.Strings is { Count: > 0 })
                    RegisterPack(map, string.IsNullOrWhiteSpace(pack._meta?.Code) ? code : pack._meta.Code, pack, source);
            }
            catch { /* skip corrupt pack */ }
        }
    }

    private static void RegisterPack(Dictionary<string, (LocaleDescriptor, LocalePack)> map, string code, LocalePack pack, string source)
    {
        string c = code.Trim();
        string name = string.IsNullOrWhiteSpace(pack._meta?.Name) ? c : pack._meta.Name.Trim();
        string native = string.IsNullOrWhiteSpace(pack._meta?.NativeName) ? name : pack._meta.NativeName.Trim();
        string authors = pack._meta?.Authors?.Trim() ?? "";

        LocalePack mergedPack = pack;
        if (map.TryGetValue(c, out var existing) && existing.Item2.Strings is not null)
        {
            var merged = new Dictionary<string, string>(existing.Item2.Strings, StringComparer.OrdinalIgnoreCase);
            if (pack.Strings is not null)
            {
                foreach (var kv in pack.Strings)
                {
                    if (!string.IsNullOrEmpty(kv.Value))
                        merged[kv.Key] = kv.Value;
                }
            }
            mergedPack = new LocalePack { _meta = pack._meta ?? existing.Item2._meta, Strings = merged };
        }

        map[c] = (new LocaleDescriptor(c, name, native, authors, source), mergedPack);
    }

    private static bool TryLoadEmbedded(string code, out LocalePack? pack)
    {
        pack = null;
        if (!TryReadEmbeddedText(code, out string text)) return false;
        try { pack = JsonSerializer.Deserialize<LocalePack>(text, JsonOptions); return pack is not null; }
        catch { return false; }
    }

    private static bool TryReadEmbeddedText(string code, out string content)
    {
        content = "";
        Assembly asm = Assembly.GetExecutingAssembly();
        string suffix = $".locales.{code}.json";
        string? resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (resName is null) return false;
        using Stream? s = asm.GetManifestResourceStream(resName);
        if (s is null) return false;
        using var r = new StreamReader(s);
        content = r.ReadToEnd();
        return true;
    }
}
