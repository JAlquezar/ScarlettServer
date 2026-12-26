using System.IO;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.State;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Isolated multi-VM resource script host: 1 isolated CfxLua / QuickJS VM per resource,
/// dependency-ordered startup, shared MessagePack exports/events, StateBags/KVP/ACE bridges,
/// and a cooperative 20 Hz scheduler tick pump.
/// </summary>
public sealed class ScriptHostManager : IScriptHostSink, IDisposable
{
    private readonly object _gate = new();
    private readonly IScriptRuntime _runtime;
    private readonly AcePermissionService _ace;
    private readonly StateBagService _stateBags;
    private readonly KvpStoreService _kvp;
    private readonly Action<string, string, string> _logger;
    private readonly Action<string, string, byte[]>? _netEventSink;
    private readonly Dictionary<string, List<IScriptVm>> _vmsByResource = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _tickCts;

    public ScriptHostManager(
        AcePermissionService ace,
        StateBagService stateBags,
        KvpStoreService kvp,
        Action<string, string, string> logger,
        Action<string, string, byte[]>? netEventSink = null,
        IScriptRuntime? runtime = null)
    {
        _ace = ace;
        _stateBags = stateBags;
        _kvp = kvp;
        _logger = logger;
        _netEventSink = netEventSink;
        _runtime = runtime ?? new NativeScriptRuntime();
    }

    public bool IsRuntimeAvailable => _runtime.IsAvailable;
    public string RuntimeVersion => _runtime.RuntimeVersion;
    public ScriptVmLimits DefaultLimits { get; set; } = new();

    public void StartLoop()
    {
        if (!_runtime.IsAvailable || _tickCts is { IsCancellationRequested: false }) return;
        _tickCts = new CancellationTokenSource();
        CancellationToken ct = _tickCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                TickAll();
                try { await Task.Delay(50, ct); }
                catch (OperationCanceledException) { break; }
            }
        }, ct);
    }

    public void StopLoop()
    {
        _tickCts?.Cancel();
        _tickCts?.Dispose();
        _tickCts = null;
    }

    public int LoadAllActiveResources(string resourcesDir, Func<string, bool> isRunningCheck)
    {
        if (!_runtime.IsAvailable || !Directory.Exists(resourcesDir)) return 0;

        var manifests = new List<(string Dir, ParsedResourceManifest Manifest)>();
        foreach (string dir in ResourceFolders.Enumerate(resourcesDir))
        {
            ParsedResourceManifest? m = ManifestParser.LoadFromFolder(dir);
            if (m is not null && isRunningCheck(m.Id))
                manifests.Add((dir, m));
        }

        DependencyResolutionResult graph = ResourceGraphResolver.ResolveStartOrder(manifests.Select(x => x.Manifest));
        var dirById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string dir, ParsedResourceManifest m) in manifests) dirById.TryAdd(m.Id, dir);

        int started = 0;
        foreach (ParsedResourceManifest m in graph.StartOrder)
        {
            if (dirById.TryGetValue(m.Id, out string? resDir) && StartResource(m, resDir))
                started++;
        }
        return started;
    }

    public bool StartResource(ParsedResourceManifest manifest, string resourceDir)
    {
        if (!_runtime.IsAvailable) return false;
        StopResource(manifest.Id);

        List<string> serverFiles = manifest.SharedScripts.Concat(manifest.ServerScripts).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (serverFiles.Count == 0) return false;

        var luaScripts = serverFiles.Where(f => f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList();
        var jsScripts = serverFiles.Where(f => f.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase)).ToList();
        var created = new List<IScriptVm>();

        try
        {
            if (luaScripts.Count > 0)
            {
                IScriptVm luaVm = _runtime.CreateVm(ScriptEngineKind.CfxLua, manifest.Id, DefaultLimits, this);
                created.Add(luaVm);
                foreach (string rel in luaScripts)
                    EvalFile(luaVm, resourceDir, rel);
            }
            if (jsScripts.Count > 0)
            {
                IScriptVm jsVm = _runtime.CreateVm(ScriptEngineKind.QuickJs, manifest.Id, DefaultLimits, this);
                created.Add(jsVm);
                foreach (string rel in jsScripts)
                    EvalFile(jsVm, resourceDir, rel);
            }

            lock (_gate) _vmsByResource[manifest.Id] = created;
            byte[] args = MessagePackCodec.Encode(new object?[] { manifest.Id });
            DispatchEvent("onResourceStart", "server", args);
            return true;
        }
        catch (Exception ex)
        {
            foreach (var vm in created) vm.Dispose();
            _logger("ERROR", manifest.Id, $"Failed starting script VM: {ex.Message}");
            return false;
        }
    }

    public void StopResource(string resourceId)
    {
        List<IScriptVm>? old = null;
        lock (_gate)
        {
            if (_vmsByResource.TryGetValue(resourceId, out old))
                _vmsByResource.Remove(resourceId);
        }
        if (old is not null)
        {
            DispatchEvent("onResourceStop", "server", MessagePackCodec.Encode(new object?[] { resourceId }));
            foreach (var vm in old) vm.Dispose();
        }
    }

    public void TickAll(ulong? nowMsOverride = null)
    {
        ulong nowMs = nowMsOverride ?? (ulong)Environment.TickCount64;
        List<IScriptVm> snapshot;
        lock (_gate) snapshot = _vmsByResource.Values.SelectMany(x => x).ToList();
        foreach (IScriptVm vm in snapshot)
        {
            if (!vm.Tick(nowMs, out string err) && !string.IsNullOrWhiteSpace(err))
                _logger("ERROR", vm.ResourceName, err);
        }
    }

    public void DispatchEvent(string eventName, string sourceId, byte[] msgpackArgs)
    {
        List<IScriptVm> snapshot;
        lock (_gate) snapshot = _vmsByResource.Values.SelectMany(x => x).ToList();
        foreach (IScriptVm vm in snapshot)
        {
            if (!vm.DispatchEvent(eventName, sourceId, msgpackArgs, out string err) && !string.IsNullOrWhiteSpace(err))
                _logger("ERROR", vm.ResourceName, $"Event '{eventName}' error: {err}");
        }
    }

    public bool TryCallExport(string targetResource, string fnName, byte[] argsMp, out byte[] outMp)
    {
        outMp = Array.Empty<byte>();
        List<IScriptVm>? vms;
        lock (_gate)
        {
            if (!_vmsByResource.TryGetValue(targetResource, out vms))
                return false;
            vms = vms.ToList();
        }
        foreach (IScriptVm vm in vms)
        {
            if (vm.CallExport(fnName, argsMp, out outMp, out _))
                return true;
        }
        return false;
    }

    public IReadOnlyList<object> GetStatsSnapshot()
    {
        lock (_gate)
        {
            return _vmsByResource.SelectMany(kv => kv.Value.Select(vm =>
            {
                ScriptVmStats st = vm.GetStats();
                return (object)new
                {
                    resource = kv.Key,
                    engine = vm.Engine.ToString(),
                    memoryBytes = st.MemoryUsedBytes,
                    peakMemoryBytes = st.PeakMemoryBytes,
                    activeThreads = st.ActiveThreads,
                    ticks = st.TicksExecuted,
                    watchdogTrips = st.WatchdogTrips,
                    cpuUs = st.TotalCpuUs,
                };
            })).ToList();
        }
    }

    public void OnLog(string resourceId, int level, string message) =>
        _logger(level switch { 1 => "WARN", 2 => "ERROR", _ => "INFO" }, $"script:{resourceId}", message);

    public void OnEmitEvent(string resourceId, string eventName, int scope, string target, byte[] msgpackArgs)
    {
        if (scope == 0) DispatchEvent(eventName, resourceId, msgpackArgs);
        else _netEventSink?.Invoke(eventName, target, msgpackArgs);
    }

    public string? OnStateBagGet(string bagName, string key) => _stateBags.Get(bagName, key)?.ValueJson;
    public void OnStateBagSet(string bagName, string key, string valueJson, bool replicated) => _stateBags.Set(bagName, key, valueJson, replicated);
    public string? OnKvpGet(string resourceId, string key) => _kvp.GetString(resourceId, key);
    public void OnKvpSet(string resourceId, string key, string value) => _kvp.SetString(resourceId, key, value);
    public bool OnAceCheck(string principal, string aceObject) => _ace.IsAllowed(principal, aceObject);

    private void EvalFile(IScriptVm vm, string resourceDir, string relPath)
    {
        string full = Path.Combine(resourceDir, relPath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return;
        string code = File.ReadAllText(full);
        if (!vm.Eval(relPath, code, out string err))
            _logger("ERROR", $"script:{vm.ResourceName}", $"{relPath}: {err}");
    }

    public void Dispose()
    {
        StopLoop();
        List<IScriptVm> all;
        lock (_gate) { all = _vmsByResource.Values.SelectMany(x => x).ToList(); _vmsByResource.Clear(); }
        foreach (var vm in all) vm.Dispose();
    }
}
