using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Import;

public enum ImportVerdict { Works, Partly, No }

/// <param name="Weight">What this alone makes of the resource.</param>
/// <param name="Key">The text of the report, in the language of the server.</param>
public sealed record ImportNote(ImportVerdict Weight, string Key, params string[] Args);

/// <summary>A resource of the other server. <paramref name="Started"/> is null when there is no server.cfg to say it.</summary>
public sealed record ImportedResource(string Id, string Folder, bool? Started, ImportVerdict Verdict, IReadOnlyList<ImportNote> Notes, int Functions, IReadOnlyList<string> SqlFiles);

public sealed record ImportAnalysis(string Folder, string? Cfg, IReadOnlyList<ImportedResource> Resources, IReadOnlyList<string> Absent, IReadOnlyList<ImportNote> Server)
{
    public int Count(ImportVerdict v) => Resources.Count(r => r.Verdict == v);
}

/// <summary>
/// Reads the folder of a server of FiveM or VI-MP and says what would work here. It only reads text: no manifest, script or program of
/// that folder runs, nothing in it changes, and no value of its server.cfg (keys, passwords) goes out of here.
/// </summary>
public static partial class ServerImport
{
    private const int MaxResources = 4000, MaxFiles = 2000;
    private const long MaxFileBytes = 4 << 20;

    /// <summary>What a server of FiveM needs around its resources, and here is not a resource.</summary>
    private static readonly HashSet<string> NotNeeded = new(StringComparer.OrdinalIgnoreCase) { "monitor", "webpack", "yarn" };
    private static readonly string[] NodeModules = ["fs", "path", "http", "https", "net", "child_process", "os", "crypto", "util", "events", "stream", "url", "querystring", "zlib"];

    [GeneratedRegex(@"\brequire\s*\(\s*['""]([^'""./][^'""]*)['""]\s*\)|(?:^|;)\s*import\s[^'""\n]*['""]([^'""./][^'""]*)['""]", RegexOptions.CultureInvariant | RegexOptions.Multiline, 2000)]
    private static partial Regex Module();
    [GeneratedRegex(@"\b(?:RequestModel|CreateVehicle|CreateVehicleServerSetter|CreatePed|CreateObject|CreateObjectNoOffset|SetPlayerModel)\s*\(", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex UsesModels();

    private sealed class Found
    {
        public required string Folder { get; init; }
        public required ParsedResourceManifest Manifest { get; init; }
        public List<ImportNote> Notes { get; } = [];
        public string Id => Manifest.Id;
        public int Functions { get; set; }
        public void Say(ImportVerdict weight, string key, params string[] args) { if (!Notes.Any(n => n.Key == key && n.Args.SequenceEqual(args))) Notes.Add(new ImportNote(weight, key, args)); }
    }

    /// <param name="folder">The one with the server.cfg, the one of its resources, or a single resource.</param>
    public static ImportAnalysis Analyze(string folder)
    {
        string root = Path.GetFullPath(folder);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        string? cfgFile = new[] { root, Path.GetDirectoryName(root) ?? root }.Select(d => Path.Combine(d, "server.cfg")).FirstOrDefault(File.Exists);
        ParsedServerCfg? cfg = cfgFile is null ? null : ServerCfgParser.Parse(Text(cfgFile) ?? "", name => ManifestParser.SafePath(Path.GetDirectoryName(cfgFile)!, name) is { } p ? Text(p) : null);
        string inside = Path.Combine(root, "resources");
        IEnumerable<string> folders = ManifestIn(root) is not null ? [root] : ResourceFolders.Enumerate(Directory.Exists(inside) ? inside : root);

        var all = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        List<string> plain = [];
        foreach (string dir in folders.Where(IsReal).Take(MaxResources))
            if (ManifestIn(dir) is null) plain.Add(Path.GetFileName(dir));
            else if (ManifestIn(dir) is { } file && Text(file) is { } text)
            {
                ParsedResourceManifest m = ManifestParser.ParseFxManifestStatic(text, Path.GetFileName(dir));
                all.TryAdd(m.Id, new Found { Folder = dir, Manifest = m });
            }
        bool vimp = cfg?.Convars.Keys.Any(k => k.StartsWith("vimp_", StringComparison.OrdinalIgnoreCase)) == true;
        foreach (Found f in all.Values)
        {
            try { Look(f, all, vimp || File.Exists(Path.Combine(f.Folder, "vimp-resource.json"))); }
            catch (RegexMatchTimeoutException) { f.Say(ImportVerdict.Partly, "str.import.big", f.Id); }
        }
        // A resource goes as far as what it cannot be without.
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (Found f in all.Values)
                foreach (string need in Needs(f.Manifest))
                    if (all.TryGetValue(need, out Found? other) && Of(other) == ImportVerdict.No && !Ours(need) && !f.Notes.Any(n => n.Key == "str.import.needsBroken" && n.Args[0] == other.Id))
                    { f.Say(ImportVerdict.No, "str.import.needsBroken", other.Id); changed = true; }
        }

        bool? Started(Found f) => cfg is null ? null : cfg.EnsureResources.Any(e => e.Equals(f.Id, StringComparison.OrdinalIgnoreCase)
            || (ResourceFolders.IsGroup(e) && ResourceFolders.IsIn(Path.GetRelativePath(root, f.Folder), e))) && !cfg.StopResources.Contains(f.Id, StringComparer.OrdinalIgnoreCase);
        List<ImportedResource> resources = [.. all.Values.Select(f => new ImportedResource(f.Id, Path.GetRelativePath(root, f.Folder).Replace('\\', '/'), Started(f), Of(f),
            [.. f.Notes.OrderByDescending(n => n.Weight)], f.Functions, SqlOf(f.Folder))).OrderByDescending(r => r.Started ?? true).ThenBy(r => r.Id, StringComparer.Ordinal)];
        List<string> absent = cfg is null ? [] : [.. cfg.EnsureResources.Where(e => !ResourceFolders.IsGroup(e) && !all.ContainsKey(e) && !Ours(e) && !NotNeeded.Contains(e))];
        List<ImportNote> server = cfg is null ? [new ImportNote(ImportVerdict.Partly, "str.import.noCfg")] : OfServer(cfg, all);
        if (plain.Count > 0) server.Add(new ImportNote(ImportVerdict.Works, "str.import.noManifest", string.Join(", ", plain.Take(12)) + (plain.Count > 12 ? $" (+{plain.Count - 12})" : "")));
        return new ImportAnalysis(root, cfgFile, resources, absent, server);
    }

    private static ImportVerdict Of(Found f) => f.Notes.Count == 0 ? ImportVerdict.Works : f.Notes.Max(n => n.Weight);
    private static bool Ours(string id) => BaseResources.Names.Contains(id.ToLowerInvariant());

    /// <summary>What it says that it needs. "/server:5848" and the like are about the program of FiveM.</summary>
    private static IEnumerable<string> Needs(ParsedResourceManifest m) => m.Dependencies.Where(d => !d.StartsWith('/'));

    private static void Look(Found f, Dictionary<string, Found> all, bool vimp)
    {
        ParsedResourceManifest m = f.Manifest;
        if (NotNeeded.Contains(f.Id)) { f.Say(ImportVerdict.Works, "str.import.notNeeded"); return; }
        if (Ours(f.Id)) f.Say(ImportVerdict.Works, "str.import.ours");
        string[] games = [.. m.Metadata.All("game").Select(g => g.ToLowerInvariant())];
        if (games.Length > 0 && games.All(g => g is "rdr3")) f.Say(ImportVerdict.No, "str.import.redm");
        if (File.Exists(Path.Combine(f.Folder, ".fxap"))) { f.Say(ImportVerdict.No, "str.import.locked"); return; }
        foreach (string need in Needs(m))
            if (!all.ContainsKey(need) && !Ours(need) && !all.Values.Any(o => o.Manifest.Provides.Contains(need, StringComparer.OrdinalIgnoreCase))) f.Say(ImportVerdict.No, "str.import.needs", need);
        string stream = Path.Combine(f.Folder, "stream");
        if (Directory.Exists(stream) && Directory.EnumerateFiles(stream, "*", SearchOption.AllDirectories).Any(s => Path.GetExtension(s).ToLowerInvariant() is not (".md" or ".txt"))) f.Say(OnlyFiles(m) ? ImportVerdict.No : ImportVerdict.Partly, "str.import.stream");
        else if (m.Metadata.CountOf("data_file") + m.Metadata.CountOf("map") > 0 || m.Metadata.Says("this_is_a_map")) f.Say(ImportVerdict.Partly, "str.import.data");

        var shared = Scripts(f, m.SharedScripts).ToList();
        var own = new HashSet<string>(StringComparer.Ordinal);
        var sides = new[] { (Client: false, Files: Scripts(f, m.ServerScripts).Concat(shared).ToList()), (Client: true, Files: Scripts(f, m.ClientScripts).Concat(shared).ToList()) };
        var code = new Dictionary<bool, string>();
        foreach ((bool client, List<string> files) in sides)
        {
            var lua = new StringBuilder();
            foreach (string path in files) if (OneScript(f, all, path, client) is { } text) lua.Append(text).Append('\n');
            code[client] = lua.ToString();
            own.UnionWith(LuaCalls.Defined(code[client]));
        }
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach ((bool client, string text) in code) Functions(f, client, text, own, used, shared.Count > 0);
        f.Functions = used.Count;
        // One written for VI-MP already has the models of this game.
        if (code.Values.Any(t => UsesModels().IsMatch(t)) && !games.Contains("gta6") && !vimp) f.Say(ImportVerdict.Partly, "str.import.models");
    }

    private static bool OnlyFiles(ParsedResourceManifest m) => m.ClientScripts.Count + m.ServerScripts.Count + m.SharedScripts.Count == 0;
    private static IEnumerable<string> Scripts(Found f, List<string> patterns) => ManifestParser.ExpandSafeGlobs(f.Folder, patterns).Take(MaxFiles);

    /// <summary>The Lua of a script without its comments, or null after writing down why it is not read.</summary>
    private static string? OneScript(Found f, Dictionary<string, Found> all, string path, bool client)
    {
        string folder = f.Folder, file = path;
        if (ManifestParser.SplitForeign(path) is { } foreign)
        {
            if (Ours(foreign.Resource)) return null;
            if (!all.TryGetValue(foreign.Resource, out Found? other)) { f.Say(ImportVerdict.No, "str.import.needs", foreign.Resource); return null; }
            (folder, file) = (other.Folder, foreign.File);
        }
        string kind = file.EndsWith(".net.dll", StringComparison.OrdinalIgnoreCase) ? ".dll" : Path.GetExtension(file).ToLowerInvariant();
        if (kind == ".dll") { f.Say(ImportVerdict.No, "str.import.csharp"); return null; }
        if (kind is ".js" && client) { f.Say(OnlyJs(f) ? ImportVerdict.No : ImportVerdict.Partly, "str.import.clientJs"); return null; }
        if (ManifestParser.SafePath(folder, file) is not { } full) { f.Say(ImportVerdict.Partly, "str.import.noFile", path); return null; }
        if (Text(full) is not { } text) { f.Say(ImportVerdict.Partly, "str.import.big", path); return null; }
        if (text.StartsWith("FXAP", StringComparison.Ordinal)) { f.Say(ImportVerdict.No, "str.import.locked"); return null; }
        if (kind is ".js")
        {
            string[] modules = [.. Module().Matches(text).Select(x => x.Groups[1].Value + x.Groups[2].Value).Select(n => n.StartsWith("node:", StringComparison.Ordinal) ? n[5..] : n).Distinct()];
            if (modules.Length > 0) f.Say(ImportVerdict.No, "str.import.node", string.Join(", ", modules.OrderBy(n => NodeModules.Contains(n) ? 0 : 1).Take(6)));
            return null;
        }
        // What another resource lends is judged with that resource. Here only the names that it makes count.
        return kind != ".lua" ? null : folder == f.Folder ? LuaCalls.Bare(text) : string.Join('\n', LuaCalls.Defined(LuaCalls.Bare(text)).Select(n => n + " = 0"));
    }

    private static bool OnlyJs(Found f) => !f.Manifest.ClientScripts.Concat(f.Manifest.SharedScripts).Any(s => s.EndsWith(".lua", StringComparison.OrdinalIgnoreCase));

    private static void Functions(Found f, bool client, string code, HashSet<string> own, HashSet<string> used, bool shared)
    {
        foreach ((string name, bool asks) in LuaCalls.Find(code, own).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            used.Add(name);
            if (OfferedFunctions.Of(client).Contains(name)) continue;
            // A shared file runs on both sides, and half of it is usually behind IsDuplicityVersion().
            if (shared && OfferedFunctions.Of(!client).Contains(name)) continue;
            if ((OfferedFunctions.WhyIdle(client, name) ?? (shared ? OfferedFunctions.WhyIdle(!client, name) : null)) is { } nothing) { f.Say(ImportVerdict.Partly, "str.import.functionIdle", name, nothing); continue; }
            string why = OfferedFunctions.WhyNot(client, name) ?? "";
            f.Say(asks ? ImportVerdict.Works : ImportVerdict.Partly, asks ? "str.import.functionAsked" : "str.import.function", name, why);
        }
    }

    private static List<ImportNote> OfServer(ParsedServerCfg cfg, Dictionary<string, Found> all)
    {
        var notes = new List<ImportNote>();
        if (cfg.Convars.ContainsKey("mysql_connection_string")) notes.Add(new(ImportVerdict.Works, "str.import.mysql"));
        if (cfg.AceRules.Count + cfg.PrincipalLinks.Count > 0) notes.Add(new(ImportVerdict.Works, "str.import.aces", $"{cfg.AceRules.Count + cfg.PrincipalLinks.Count}"));
        if (cfg.Convars.Count > 0) notes.Add(new(ImportVerdict.Works, "str.import.convars", $"{cfg.Convars.Count}"));
        foreach ((string id, string name) in new[] { ("es_extended", "ESX"), ("qb-core", "QBCore"), ("qbx_core", "Qbox"), ("ox_core", "ox_core"), ("vrp", "vRP") })
            if (all.ContainsKey(id)) notes.Add(new(ImportVerdict.Partly, "str.import.framework", name));
        notes.AddRange(cfg.Problems.Select(p => new ImportNote(ImportVerdict.Partly, "str.import.exec", p.Split(' ')[1].TrimEnd(':'))));
        return notes;
    }

    private static string? ManifestIn(string dir) => new[] { "fxmanifest.lua", "__resource.lua" }.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);
    private static bool IsReal(string dir) => (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0;
    private static List<string> SqlOf(string dir) => [.. Directory.EnumerateFiles(dir, "*.sql", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })
        .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Where(f => !f.Contains("node_modules/", StringComparison.Ordinal)).Take(20)];

    /// <summary>Null when it is too big or cannot be read.</summary>
    private static string? Text(string file)
    {
        try { return new FileInfo(file).Length > MaxFileBytes ? null : File.ReadAllText(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
