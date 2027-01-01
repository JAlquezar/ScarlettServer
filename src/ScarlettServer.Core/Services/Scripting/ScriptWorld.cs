using System.Diagnostics;
using System.IO;
using ScarlettServer.Services.State;

namespace ScarlettServer.Services.Scripting;

/// <summary>What the scripts need from the rest of the server. The defaults make a world on its own, for tests.</summary>
public sealed partial record ScriptWorldServices
{
    public required Action<string, string, string> Log { get; init; }
    public required AcePermissionService Ace { get; init; }
    public required KvpStoreService Kvp { get; init; }
    public EventRateLimiter Limiter { get; init; } = new();
    public Func<string, byte[], bool> Send { get; init; } = (_, _) => false;
    public Func<string, RelayPlayer?> FindPlayer { get; init; } = _ => null;
    public Func<string, string> RoleOf { get; init; } = _ => "";
    public Action<string, string> Drop { get; init; } = (_, _) => { };
    public Action<string, int> SetBucket { get; init; } = (_, _) => { };
    /// <summary>A script asks to start or stop another resource. It happens later, not inside the call.</summary>
    public Func<string, bool, bool> ControlResource { get; init; } = (_, _) => false;
    public Func<string, (ParsedResourceManifest Manifest, string Directory)?> FindResource { get; init; } = _ => null;
    public Func<IReadOnlyList<string>> ResourceNames { get; init; } = () => [];
    public IScriptEntities? Entities { get; init; }
    public Database.DatabaseService? Database { get; init; }
    /// <summary>The owner lets the resources use the web, in both directions. See /web.</summary>
    public Func<bool> Web { get; init; } = () => true;
    /// <summary>The places inside the network of the owner that the resources may ask, and the port where this server answers.</summary>
    public Func<string> WebAllow { get; init; } = () => "";
    public Func<int> WebPort { get; init; } = () => 0;
    /// <summary>The time of the game.</summary>
    public Func<(int Hour, int Minute, int Second)> Clock { get; init; } = () => default;
    /// <summary>What the owner chose with /dialect. It wins over the convar with the same name.</summary>
    public Func<string, string?> DialectSetting { get; init; } = _ => null;
    public Func<bool> JavaScript { get; init; } = () => true;
    /// <summary>What a loading screen may show to the player with that name, as a JSON object. Null: no loading screens.</summary>
    public Func<string, string?> LoadScreenFacts { get; init; } = _ => null;
    /// <summary>Why that player left, for playerDropped.</summary>
    public Func<string, string> WhyGone { get; init; } = _ => "disconnected";
    /// <summary>A line of the console, without its "/". It runs later. False when there is no console.</summary>
    public Func<string, bool> RunConsole { get; init; } = _ => false;
    /// <summary>Whether that resource came with the server.</summary>
    public Func<string, bool> IsBase { get; init; } = _ => false;
    /// <summary>The ones that may give any order of the console: ours, and the copies of them that the owner made with /base.</summary>
    public Func<string, bool> MayOrder { get; init; } = _ => false;
    /// <summary>True when the owner wants none of the resources of the server: then the game draws everything.</summary>
    public Func<bool> AllHud { get; init; } = () => false;
    /// <summary>(player, name, text, also to whoever wrote it).</summary>
    public Action<string, string, string, bool> SayInChat { get; init; } = (_, _, _, _) => { };
    public Action<string, bool> MuteChat { get; init; } = (_, _) => { };
    public Func<string, bool> ChatMuted { get; init; } = _ => false;
    public PvpService Pvp { get; init; } = new();
    public Action<string, bool> MuteVoice { get; init; } = (_, _) => { };
    public Func<string, bool> IsVoiceMuted { get; init; } = _ => false;
    /// <summary>(player, channel to speak, channels that they hear besides).</summary>
    public Action<string, int, int[]> SetRadio { get; init; } = (_, _, _) => { };
    public Func<string, int> RadioOf { get; init; } = _ => 0;
    /// <summary>(player, number of the call, or 0).</summary>
    public Action<string, int> SetCall { get; init; } = (_, _) => { };
    public Func<string, int> CallOf { get; init; } = _ => 0;
    /// <summary>(player, reason). For ten minutes, as in FiveM.</summary>
    public Action<string, string> TempBan { get; init; } = (_, _) => { };
    public Func<string, (long Cash, long Bank)?> MoneyOf { get; init; } = _ => null;
    /// <summary>(player, how much, which resource, why). Below zero it takes, and it is false when there is not enough.</summary>
    public Func<string, long, string, string, bool> MoveMoney { get; init; } = (_, _, _, _) => false;
    /// <summary>(from, to, how much, which resource, why), from bank to bank.</summary>
    public Func<string, string, long, string, string, bool> SendMoney { get; init; } = (_, _, _, _, _) => false;
    /// <summary>(player, how much, which resource, why). To the bank, or from it when it is below zero.</summary>
    public Func<string, long, string, string, bool> BankMoney { get; init; } = (_, _, _, _) => false;
    /// <summary>(player, how much, which resource, why). Money that comes from outside and goes to the bank.</summary>
    public Func<string, long, string, string, bool> GiveBank { get; init; } = (_, _, _, _) => false;
    /// <summary>For so many milliseconds, where this player appears is not suspicious.</summary>
    public Action<string, int> AllowJumps { get; init; } = (_, _) => { };
    /// <summary>(player, the one that they watch or null).</summary>
    public Action<string, string?> Watch { get; init; } = (_, _) => { };
    /// <summary>A resource is about to write this file of its own: it is not a change of the owner that has to start it again.</summary>
    public Action<string> OwnWrite { get; init; } = _ => { };
    /// <summary>Changes the world of everybody until the server closes, without touching what the owner has saved.</summary>
    public Func<WorldWish, bool> ChangeWorld { get; init; } = _ => false;
    public Func<WorldWish> World { get; init; } = () => new();
    public ResourceVmLimits Limits { get; init; } = new();
}

/// <summary>
/// The resources of the server and everything that they share. One thread runs all the scripts: whoever comes from outside
/// leaves its work in the queue with <see cref="Post"/>.
/// </summary>
public sealed partial class ScriptWorld : IResourceVmHost, IScriptChannelHandler, IDisposable
{
    /// <summary>Shortest time between two turns of the threads that ask for "as soon as possible".</summary>
    private const int FrameMs = 10;
    /// <summary>A turn that lasts longer than this lets in whoever is waiting outside before it goes on.</summary>
    private const int LongFrameMs = 100;
    private const int CutsAllowed = 5, CutsWindowMs = 60_000;
    private const uint BudgetUs = 20_000;

    private sealed class Running
    {
        public required ResourceVm Vm { get; init; }
        /// <summary>Whether it brings scripts in JavaScript.</summary>
        public bool Js { get; init; }
        public required string Directory { get; init; }
        public required ParsedResourceManifest Manifest { get; init; }
        /// <summary>As it was when it started: while it stops, the list of resources may already be another.</summary>
        public bool MayOrder { get; init; }
        public ScriptPackage? Package { get; set; }
        public Queue<long> Cuts { get; } = new();
        /// <summary>How much it had worked at some moments of the last seconds.</summary>
        public Queue<(long At, ulong CpuUs)> Spent { get; } = new();
        public uint CutsSeen { get; set; }
        public ulong NextMs { get; set; }
    }

    private readonly ScriptWorldServices _s;
    private readonly object _gate = new();
    private readonly Queue<Action> _jobs = new();
    private readonly List<Running> _running = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Thread _thread;
    private uint _lastInstance;
    private volatile int _runningCount;
    private bool _stopping;

    public ScriptWorld(ScriptWorldServices services)
    {
        _s = services;
        _outside = new WebGate(services.WebAllow, services.WebPort, TimeSpan.FromSeconds(WebSeconds));
        DefineAll();
        _thread = new Thread(Work) { IsBackground = true, Name = "scripts" };
        _thread.Start();
    }

    public ScriptPackages Packages { get; } = new();
    public int RunningCount => _runningCount;
    /// <summary>Players whose game runs scripts.</summary>
    public int ListeningCount => _members.Values.Count(m => m.Listening);
    private ulong Now => (ulong)(_clock.ElapsedMilliseconds + Volatile.Read(ref _ahead));
    private long _ahead;
    /// <summary>For the tests: the scripts believe that this time has passed, and what they left for later is due.</summary>
    public void Skip(TimeSpan time) { Interlocked.Add(ref _ahead, (long)time.TotalMilliseconds); Post(static () => { }); }

    /// <summary>Leaves something to do in the thread of the scripts.</summary>
    public void Post(Action job)
    {
        lock (_gate)
        {
            if (_stopping) return;
            _jobs.Enqueue(job);
            Monitor.Pulse(_gate);
        }
    }

    /// <summary>The same, and finishes when it is done. Never call it from the thread of the scripts.</summary>
    public Task<T> Ask<T>(Func<T> job)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) if (_stopping) { done.SetCanceled(); return done.Task; }
        Post(() => { try { done.SetResult(job()); } catch (Exception ex) { done.SetException(ex); } });
        return done.Task;
    }

    private void Work()
    {
        ulong next = ulong.MaxValue;
        while (true)
        {
            Action[] jobs;
            lock (_gate)
            {
                while (_jobs.Count == 0 && !_stopping && Now < next)
                    Monitor.Wait(_gate, (int)Math.Min(next - Now, 1000));
                if (_stopping) break;
                jobs = _jobs.ToArray();
                _jobs.Clear();
            }
            foreach (Action job in jobs) Guard(job);
            Guard(() => next = Math.Min(Frame(), WorldTurn()));
        }
        foreach (Running r in _running.ToArray().Reverse()) Guard(() => Remove(r, "the server is stopping"));
    }

    private void Guard(Action job)
    {
        try { job(); }
        catch (Exception ex) { _s.Log("ERROR", "scripts", $"{ex.GetType().Name}: {ex.Message}"); }
    }

    /// <summary>One turn for everybody. What a turn starts runs in it too, up to a limit.</summary>
    private ulong Frame()
    {
        ulong now = Now;
        long started = _clock.ElapsedMilliseconds;
        NoteUsage();
        for (int round = 0; round < 32; round++)
        {
            bool more = false;
            foreach (Running r in _running.ToArray())
            {
                if (r.NextMs > now || !_running.Contains(r)) continue;
                r.NextMs = r.Vm.Tick(now, BudgetUs);
                more |= r.NextMs <= now;
                CheckCuts(r);
            }
            if (!more) break;
            // A resource that is stuck is cut several times before it is stopped. Between two of them, a player that wants to come in is heard.
            if (_clock.ElapsedMilliseconds - started > LongFrameMs) lock (_gate) if (_jobs.Count > 0) break;
        }
        ulong next = _running.Count == 0 ? ulong.MaxValue : _running.Min(r => r.NextMs);
        return next == ulong.MaxValue ? next : Math.Max(next, now + FrameMs);
    }

    /// <summary>Something entered the machine: it may have left threads ready.</summary>
    private static void Touch(Running r) => r.NextMs = 0;

    private void CheckCuts(Running r)
    {
        uint cuts = r.Vm.Stats().Cuts;
        if (cuts == r.CutsSeen) return;
        for (; r.CutsSeen != cuts; r.CutsSeen++) r.Cuts.Enqueue((long)Now);
        while (r.Cuts.Count > 0 && (long)Now - r.Cuts.Peek() > CutsWindowMs) r.Cuts.Dequeue();
        if (r.Cuts.Count < CutsAllowed) return;
        Post(() =>
        {
            if (!_running.Contains(r)) return;
            _s.Log("ERROR", $"script:{r.Vm.Name}", $"stopped: it blocked the server {CutsAllowed} times in a minute");
            Remove(r, "too slow");
            _s.ControlResource(r.Vm.Name, false);
        });
    }

    // ---------------------------------------------------------------- resources

    private static bool HasJs(ParsedResourceManifest m) => m.SharedScripts.Concat(m.ServerScripts).Concat(m.ClientScripts).Any(ScriptPackages.IsJs);
    public IReadOnlyList<string> WithJavaScript() => _running.Where(r => HasJs(r.Manifest)).Select(r => r.Vm.Name).ToList();

    /// <summary>Starts a resource, or starts it again. Call it from the thread of the scripts.</summary>
    public bool Start(ParsedResourceManifest manifest, string directory)
    {
        Stop(manifest.Id);
        string id = manifest.Id;
        void Warn(string text) => _s.Log("WARN", $"script:{id}", text);

        List<string> files = manifest.SharedScripts.Concat(manifest.ServerScripts).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string other in files.Where(f => !ScriptPackages.IsScript(f))) Warn($"{other}: only Lua and JavaScript run in the server");
        files.RemoveAll(f => !ScriptPackages.IsScript(f));
        if (!_s.JavaScript() && HasJs(manifest)) { Warn("its JavaScript does not run: /js is off"); files.RemoveAll(ScriptPackages.IsJs); }
        foreach (string problem in manifest.Problems) Warn(problem);
        (ScriptDialect dialect, string why) = DialectOf(manifest);
        foreach (string needed in manifest.Dependencies.Where(d => !d.StartsWith('/') && Find(d) is null)) Warn($"it needs '{needed}', that is not running");
        ScriptPackage? package = Packages.Build(manifest, directory, Warn, OtherResource, dialect, _s.JavaScript());

        // The event goes out before its scripts exist, so that somebody else can say no.
        if (!Emit("onResourceStarting", Args(id))) { Packages.Forget(id); Warn("another resource did not let it start"); return false; }

        ResourceVm vm;
        try { vm = new ResourceVm(id, ++_lastInstance, true, _s.Limits, this) { Dialect = dialect }; }
        catch (InvalidOperationException ex) { Packages.Forget(id); _s.Log("ERROR", $"script:{id}", ex.Message); return false; }
        var r = new Running { Vm = vm, Directory = directory, Manifest = manifest, Package = package, Js = files.Any(ScriptPackages.IsJs), MayOrder = _s.MayOrder(id) };
        _running.Add(r);
        ListChanged();
        bool ok = true;
        foreach (string file in files)
        {
            if (ScriptPath(file, directory, Warn) is not { } path) continue;
            string name = file.Replace('\\', '/');
            ok &= LoadInto(r, name.StartsWith('@') ? name[1..] : $"{id}/{name}", File.ReadAllBytes(path));
        }
        DeclareExports(r, manifest.ServerExports);
        CheckCuts(r);
        if (package is not null) Broadcast(StartMessage(package));
        ChooseLoadScreen();
        Emit("onResourceStart", Args(id));
        Emit("onServerResourceStart", Args(id));
        _s.Log(ok ? "INFO" : "WARN", $"script:{id}", $"started{(ok ? "" : " with errors")}, dialect {ResourceDialect.NameOf(dialect)} ({why})");
        return true;
    }

    private (ScriptDialect Dialect, string Why) DialectOf(ParsedResourceManifest m) =>
        ResourceDialect.Decide(m, name => _s.DialectSetting(name) ?? (_convars.TryGetValue(name, out var set) ? set.Value : null));

    /// <summary>The running ones that would start now with other units. From the thread of the scripts.</summary>
    public IReadOnlyList<string> WithAnotherDialect() => _running.Where(r => DialectOf(r.Manifest).Dialect != r.Vm.Dialect).Select(r => r.Vm.Name).ToList();

    /// <summary>For the console, one line for each group. From any thread.</summary>
    public IReadOnlyList<string> Dialects { get; private set; } = [];

    private void ListChanged()
    {
        _runningCount = _running.Count;
        Dialects = _running.GroupBy(r => r.Vm.Dialect).OrderBy(g => g.Key).Select(g => $"{ResourceDialect.NameOf(g.Key)}: {string.Join(", ", g.Select(r => r.Vm.Name))}").ToList();
        ChooseHud();
        ChooseRadio();
    }

    private (ParsedResourceManifest Manifest, string Directory)? OtherResource(string name) => Find(name) is { } r ? (r.Manifest, r.Directory) : _s.FindResource(name);

    /// <summary>Where a script of the server is: in its folder, or in the one of another resource when it says "@other/file".</summary>
    private string? ScriptPath(string file, string directory, Action<string> warn)
    {
        string? path;
        if (ManifestParser.SplitForeign(file) is not { } foreign) path = ManifestParser.SafePath(directory, file);
        else if (OtherResource(foreign.Resource) is { } other) path = ManifestParser.SafePath(other.Directory, foreign.File);
        else { warn($"{file}: there is no resource '{foreign.Resource}'"); return null; }
        if (path is null) warn($"{file}: not found");
        return path;
    }

    private volatile Net.Snet2LoadScreen? _loadScreen;

    /// <summary>Which loading screen the owner wants, by the name of its resource: setr scarlett_loadscreen qb-loading.</summary>
    public const string LoadScreenSetting = "scarlett_loadscreen";

    /// <summary>
    /// The one that the owner named, or else the first one that they put, or else ours. The one that comes inside of a framework is the last:
    /// who installs ESX did not choose its loading screen. The thread of the relay reads it when a player arrives.
    /// </summary>
    private void ChooseLoadScreen()
    {
        string? named = _convars.TryGetValue(LoadScreenSetting, out var set) ? set.Value : null;
        int Turn(string id) => id.Equals(named, StringComparison.OrdinalIgnoreCase) ? 0 : ServerApiHost.IsFrameworkScreen(id) ? 3 : _s.IsBase(id) ? 2 : 1;
        Running? r = _running.Where(x => x.Package is not null && x.Manifest.Metadata.First("loadscreen").Length > 0).OrderBy(x => Turn(x.Vm.Name)).FirstOrDefault();
        if (r is not null && _loadScreen?.Resource != r.Vm.Name) _s.Log("INFO", $"script:{r.Vm.Name}", "its loading screen is the one of the server");
        _loadScreen = r is null ? null : new Net.Snet2LoadScreen(r.Vm.Name, r.Package!.Digest, Yes("loadscreen_manual_shutdown"), Yes("loadscreen_cursor"), "{}");
        bool Yes(string key) => r!.Manifest.Metadata.Says(key);
    }

    public Net.Snet2LoadScreen? LoadScreenFor(string playerId, string name) =>
        _loadScreen is { } s && _s.LoadScreenFacts(name) is { } facts ? s with { Facts = WithHandover(facts, playerId) } : null;

    public void Stop(string id)
    {
        // Only by its own name: the one that provides "mysql-async" goes on when the real one starts or stops.
        if (_running.FirstOrDefault(x => x.Vm.Name.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } r) Remove(r, "stopped");
    }

    private void Remove(Running r, string reason)
    {
        string id = r.Vm.Name;
        Emit("onResourceStop", Args(id));
        Emit("onServerResourceStop", Args(id));
        if (!_running.Remove(r)) return;
        ListChanged();
        ForgetMachine(r);
        DoorsWithout(id);
        SpotsWithout(id);
        WorldWithout(id);
        HoldsWithout(r.Vm.Instance);
        WebWithout(r.Vm.Instance);
        LimitsWithout(r.Vm.Instance);
        _readers.Remove(r.Vm.Instance);
        _convarWatchers.Remove(r.Vm.Instance);
        ChooseLoadScreen();
        Packages.Forget(id);
        if (r.Package is not null) Broadcast(new Net.ScriptMessage(Net.ScriptMessageKind.ResourceStop, id));
        _s.Entities?.DeleteAllOf(id);
        r.Vm.Dispose();
        _s.Log("INFO", $"script:{id}", reason);
    }

    private bool LoadInto(Running r, string name, byte[] code)
    {
        // Editors on Windows add a mark that Lua does not know.
        if (code.AsSpan().StartsWith("\uFEFF"u8)) code = code[3..];
        bool ok = r.Vm.Load("@" + name, code, Now, out string error);
        if (!ok) _s.Log("ERROR", $"script:{r.Vm.Name}", error);
        Touch(r);
        return ok;
    }

    /// <summary>The exports written in the manifest are global functions of the script.</summary>
    private void DeclareExports(Running r, IEnumerable<string> names)
    {
        foreach (string name in names.Where(n => n.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && !char.IsDigit(n[0])))
        {
            string only = r.Js ? $"if rawget(_G, '{name}') then " : "", end = r.Js ? " end" : "";
            LoadInto(r, "exports", System.Text.Encoding.ASCII.GetBytes($"{only}exports('{name}', function(...) return {name}(...) end){end}"));
            if (r.Js) LoadInto(r, "exports.js", System.Text.Encoding.ASCII.GetBytes($"if (typeof {name} === 'function') exports('{name}', (...a) => {name}(...a))"));
        }
    }

    /// <summary>By its name, or by one that it provides.</summary>
    private Running? Find(string id) => _running.FirstOrDefault(r => r.Vm.Name.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? _running.FirstOrDefault(r => r.Manifest.Provides.Contains(id, StringComparer.OrdinalIgnoreCase));
    private Running? Find(uint instance) => _running.FirstOrDefault(r => r.Vm.Instance == instance);
    private static byte[] Args(string text) => MpWriter.One(text);

    public IReadOnlyList<object> Snapshot() => _running.Select(r =>
    {
        ResourceVmStats s = r.Vm.Stats();
        return (object)new
        {
            resource = r.Vm.Name, engine = r.Js ? "CfxLua 2 + QuickJs" : "CfxLua 2", memoryBytes = s.MemoryBytes, peakMemoryBytes = s.PeakMemoryBytes, activeThreads = s.Threads,
            ticks = s.Ticks, watchdogTrips = s.Cuts, cpuUs = s.CpuUs, errors = s.Errors, functions = s.Functions,
        };
    }).ToList();

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stopping) return;
            _stopping = true;
            _jobs.Clear();
            Monitor.Pulse(_gate);
        }
        if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromSeconds(10));
    }
}
