using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Import;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.Testing;

public sealed record ResourceTestCase(string Name, bool Ok, string Why);

/// <param name="Faults">What has to be corrected.</param>
/// <param name="Notices">What works in another way than somebody may expect.</param>
public sealed record ResourceTestReport(string Resource, IReadOnlyList<ResourceTestCase> Cases, IReadOnlyList<string> Faults, IReadOnlyList<string> Notices)
{
    public bool Ok => Faults.Count == 0 && Cases.All(c => c.Ok);
}

/// <summary>
/// /resource test: reads a resource, starts a copy of it in a world of its own with players that do not exist, and runs the tests that its
/// author wrote. It needs no game, and it touches nothing of the server that is running.
/// </summary>
public static partial class ResourceTest
{
    /// <summary>In the manifest: scarlett_test 'tests/*.lua'.</summary>
    public const string Setting = "scarlett_test";
    private const string Own = TestWorld.KitName;
    private static readonly string[] NotCopied = ["stream", "node_modules", ".git"];

    [GeneratedRegex(@"^(@?[\w\-./]+?\.(?:lua|js):\d+: )(\1)?", RegexOptions.CultureInvariant)] private static partial Regex Twice();

    /// <param name="find">Where a resource is, by its name.</param>
    /// <param name="most">How long one test may take.</param>
    public static async Task<ResourceTestReport> RunAsync(string id, Func<string, (ParsedResourceManifest Manifest, string Directory)?> find, TimeSpan? most = null)
    {
        if (!ResourceVm.Available(out string why)) return new ResourceTestReport(id, [], [why], []);
        string folder = Path.Combine(Path.GetTempPath(), "scarlett-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            return await RunIn(folder, id, find, most ?? TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Windows cleans its temporary folder by itself. */ }
        }
    }

    /// <summary>One that is not in a server. What it needs is looked for beside it.</summary>
    public static Task<ResourceTestReport> RunFolderAsync(string folder, TimeSpan? most = null)
    {
        string id = Path.GetFileName(folder), beside = Path.GetDirectoryName(folder) ?? folder;
        string? At(string name) => name.Equals(id, StringComparison.OrdinalIgnoreCase) ? folder
            : ResourceFolders.Enumerate(beside).FirstOrDefault(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase));
        return RunAsync(id, name => At(name) is { } at && Directory.Exists(at) && ManifestParser.LoadFromFolder(at) is { } m ? (m, at) : null, most);
    }

    private static async Task<ResourceTestReport> RunIn(string folder, string id, Func<string, (ParsedResourceManifest Manifest, string Directory)?> find, TimeSpan most)
    {
        var copies = new Dictionary<string, (ParsedResourceManifest Manifest, string Directory)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var faults = new List<string>();
        Copy(id, find, folder, copies, order, faults);
        if (!copies.TryGetValue(id, out var mine)) return new ResourceTestReport(id, [], [I18n.F("str.rtest.unknown", id)], []);

        var notices = new List<string>();
        Read(mine.Directory, mine.Manifest, Path.Combine(folder, "resources"), faults, notices);
        string[] tests = [.. ManifestParser.ExpandSafeGlobs(mine.Directory, mine.Manifest.Metadata.All(Setting))];
        foreach (string file in tests.Where(t => !t.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || ManifestParser.SafePath(mine.Directory, t) is null)) faults.Add(I18n.F("str.rtest.file", file));

        List<ResourceTestCase> cases;
        IReadOnlyList<(string Level, string Source, string Text)> said;
        using (var world = new TestWorld(folder, copies.Keys, name => copies.TryGetValue(name, out var c) ? c : null))
        {
            foreach (string name in order) world.World.Post(() => world.World.Start(copies[name].Manifest, copies[name].Directory));
            (ParsedResourceManifest kit, string at) = Kit(folder, mine.Manifest, tests);
            world.World.Post(() => world.World.Start(kit, at));
            while (!world.Finished.IsCompleted)
            {
                await Task.WhenAny(world.Finished, Task.Delay(100)).ConfigureAwait(false);
                if (world.Now is var now && now.Ms > most.TotalMilliseconds) { faults.Add(I18n.F("str.rtest.slow", now.Name.Length > 0 ? now.Name : id, (int)most.TotalSeconds)); break; }
            }
            await world.World.Ask(() => { world.World.Stop(Own); world.World.Stop(id); return true; }).ConfigureAwait(false);
            (cases, said) = ([.. world.Cases], world.Said);
        }
        foreach ((string level, string source, string text) in said)
        {
            bool kit = source == "script:" + Own, its = kit || source == "script:" + id;
            string line = its ? Tidy(text) : $"{source}: {text}";
            if (level == "ERROR") Add(faults, line);
            else if (level == "WARN" && its) Add(notices, line);
        }
        if (cases is [{ Name: "", Ok: true }]) cases.Clear();  // it brought none, and nothing went wrong
        return new ResourceTestReport(id, [.. cases.Select(c => c with { Why = Tidy(c.Why) })], faults, notices);
    }

    private static void Add(List<string> to, string line) { if (!to.Contains(line)) to.Add(line); }
    /// <summary>The file, the line and what happened. How it got there is in the log of a server.</summary>
    private static string Tidy(string text) => Twice().Replace(text.Split('\n', 2)[0].TrimEnd(), m => m.Groups[1].Value.TrimStart('@'));

    /// <summary>A resource and all that it needs, the needed ones first. Copies: some write in their own folder.</summary>
    private static void Copy(string id, Func<string, (ParsedResourceManifest Manifest, string Directory)?> find, string folder,
        Dictionary<string, (ParsedResourceManifest, string)> copies, List<string> order, List<string> faults)
    {
        if (copies.ContainsKey(id)) return;
        string? from = find(id)?.Directory;
        if (from is null && BaseResources.Names.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            string all = Path.Combine(folder, "base");
            if (!Directory.Exists(all)) BaseResources.WriteTo(all);
            from = Path.Combine(all, id.ToLowerInvariant());
        }
        if (from is null) { if (copies.Count > 0) faults.Add(I18n.F("str.import.needs", id)); return; }
        string to = Path.Combine(folder, "resources", Path.GetFileName(Path.TrimEndingDirectorySeparator(from)));
        CopyFolder(from, to);
        if (ManifestParser.LoadFromFolder(to) is not { } m) { faults.Add(I18n.F("str.rtest.manifest", id)); return; }
        copies[id] = (m, to);
        IEnumerable<string> lent = m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts).Concat(m.Files).Select(f => ManifestParser.SplitForeign(f)?.Resource).OfType<string>();
        foreach (string need in m.Dependencies.Where(d => !d.StartsWith('/')).Concat(lent).Distinct(StringComparer.OrdinalIgnoreCase)) Copy(need, find, folder, copies, order, faults);
        order.Add(id);
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string inside in Directory.EnumerateDirectories(from))
            if (!NotCopied.Contains(Path.GetFileName(inside), StringComparer.OrdinalIgnoreCase) && (File.GetAttributes(inside) & FileAttributes.ReparsePoint) == 0)
                CopyFolder(inside, Path.Combine(to, Path.GetFileName(inside)));
    }

    /// <summary>What can be known without running it: the functions that do not exist, the files that are missing, and the Lua of the players, that only runs in a game.</summary>
    private static void Read(string directory, ParsedResourceManifest m, string all, List<string> faults, List<string> notices)
    {
        ImportedResource? read = ServerImport.Analyze(all).Resources.FirstOrDefault(r => r.Id.Equals(m.Id, StringComparison.OrdinalIgnoreCase));
        foreach (ImportNote n in read?.Notes ?? [])
        {
            if (n.Key is "str.import.functionAsked" or "str.import.ours") continue;  // it looks first if it is there
            bool wrong = n.Weight == ImportVerdict.No || n.Key is "str.import.function" or "str.import.noFile";
            string where = n.Key is "str.import.function" or "str.import.functionIdle" ? WhereIs(directory, m, n.Args[0]) : "";
            Add(wrong ? faults : notices, where + ImportReport.Tell(n));
        }
        var listener = new Listener();
        using var vm = new ResourceVm(m.Id, 1, false, new ResourceVmLimits(), listener);
        foreach (string file in Scripts(m.ClientScripts).Where(f => f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
            if (ManifestParser.SafePath(directory, file) is { } path && !Reads(vm, $"{m.Id}/{file}", File.ReadAllText(path))) Add(faults, Tidy(listener.Last));

        IEnumerable<string> Scripts(IEnumerable<string> patterns) => ManifestParser.ExpandSafeGlobs(directory, patterns).Where(f => !f.StartsWith('@'));
    }

    /// <summary>Whether that Lua is well written. It does not run.</summary>
    private static bool Reads(ResourceVm vm, string name, string code)
    {
        string marks = "=";
        while (code.Contains($"]{marks}]", StringComparison.Ordinal) || code.EndsWith("]" + marks, StringComparison.Ordinal)) marks += "=";
        string check = $"local read, why = load([{marks}[\n{code.TrimStart('\uFEFF')}]{marks}], '@{name}', 't') if not read then error(why, 0) end";
        return vm.Load("@check", Encoding.UTF8.GetBytes(check), 0, out _);
    }

    private static string WhereIs(string directory, ParsedResourceManifest m, string function)
    {
        var call = new Regex($@"(?<![\w.:]){Regex.Escape(function)}\s*\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        foreach (string file in ManifestParser.ExpandSafeGlobs(directory, m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts)))
        {
            if (file.StartsWith('@') || ManifestParser.SafePath(directory, file) is not { } path) continue;
            string text = file.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) ? LuaCalls.Bare(File.ReadAllText(path)) : File.ReadAllText(path);
            if (call.Match(text) is { Success: true } at) return $"{m.Id}/{file}:{text.AsSpan(0, at.Index).Count('\n') + 1}: ";
        }
        return "";
    }

    /// <summary>The tests are another resource, that speaks the same units: they only see of this one what any other would see.</summary>
    private static (ParsedResourceManifest, string) Kit(string folder, ParsedResourceManifest m, IEnumerable<string> tests)
    {
        string at = Path.Combine(folder, Own);
        Directory.CreateDirectory(at);
        using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream("testing/kit.lua")!)
        using (FileStream to = File.Create(Path.Combine(at, "kit.lua"))) from.CopyTo(to);
        File.WriteAllText(Path.Combine(at, "run.lua"), "ScarlettRunTests()");
        // What the resource takes from others is there for its tests too: @scarlett/lib.lua, @oxmysql/lib/MySQL.lua.
        IEnumerable<string> libraries = m.SharedScripts.Concat(m.ServerScripts).Where(s => s.StartsWith('@') && s.EndsWith(".lua", StringComparison.OrdinalIgnoreCase));
        var kit = new ParsedResourceManifest { Id = Own, Name = Own, FromVimp = m.FromVimp, ServerScripts = ["kit.lua", .. libraries, .. tests.Select(t => $"@{m.Id}/{t}"), "run.lua"] };
        kit.Metadata.Add("tries", m.Id);
        foreach (string key in new[] { ResourceDialect.Setting, "game" }) foreach (string value in m.Metadata.All(key)) kit.Metadata.Add(key, value);
        return (kit, at);
    }

    /// <summary>The report, as it is read in the console. The first word of each line says what it is.</summary>
    public static IEnumerable<(bool Bad, string Text)> Lines(ResourceTestReport r)
    {
        foreach (string f in r.Faults) yield return (true, $"  {I18n.T("str.rtest.fault")} {f}");
        foreach (string n in r.Notices) yield return (false, $"  {I18n.T("str.rtest.notice")} {n}");
        foreach (ResourceTestCase c in r.Cases) yield return (!c.Ok, c.Ok ? $"  {I18n.T("str.rtest.pass")} {c.Name}" : $"  {I18n.T("str.rtest.fail")} {c.Name}{(c.Name.Length > 0 ? ": " : "")}{c.Why}");
        if (r.Cases.Count == 0) yield return (false, "  " + I18n.T("str.rtest.none"));
        yield return (!r.Ok, r.Ok ? I18n.F("str.rtest.ok", r.Resource, r.Cases.Count) : I18n.F("str.rtest.bad", r.Resource, r.Faults.Count, r.Cases.Count(c => !c.Ok), r.Cases.Count));
    }

    /// <summary>A machine says in its log what it does not understand.</summary>
    private sealed class Listener : IResourceVmHost
    {
        public string Last { get; private set; } = "";
        public byte[] OnHostCall(ResourceVm vm, HostCall call, byte[] args)
        {
            if (call != HostCall.Log) return MpWriter.Nothing;
            var a = new MpReader(args);
            a.ReadArrayHeader();
            a.ReadInt();
            Last = a.ReadString();
            return MpWriter.Nothing;
        }
    }
}
