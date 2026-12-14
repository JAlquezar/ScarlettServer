namespace ScarlettServer.Services.Scripting;

public enum ScriptEngineKind
{
    CfxLua = 1,
    QuickJs = 2,
}

public sealed record ScriptVmLimits(
    ulong MaxMemoryBytes = 32UL * 1024 * 1024,
    uint MaxTickMs = 25,
    uint MaxInstructionsPerTick = 500_000,
    bool SandboxStrict = true);

public sealed record ScriptVmStats(
    ulong MemoryUsedBytes,
    ulong PeakMemoryBytes,
    uint ActiveThreads,
    ulong TicksExecuted,
    uint WatchdogTrips,
    ulong TotalCpuUs);

public interface IScriptHostSink
{
    void OnLog(string resourceId, int level, string message);
    void OnEmitEvent(string resourceId, string eventName, int scope, string target, byte[] msgpackArgs);
    bool TryCallExport(string targetResource, string fnName, byte[] argsMp, out byte[] outMp);
    string? OnStateBagGet(string bagName, string key);
    void OnStateBagSet(string bagName, string key, string valueJson, bool replicated);
    string? OnKvpGet(string resourceId, string key);
    void OnKvpSet(string resourceId, string key, string value);
    bool OnAceCheck(string principal, string aceObject);
}

public interface IScriptVm : IDisposable
{
    ScriptEngineKind Engine { get; }
    string ResourceName { get; }
    bool Eval(string chunkName, string code, out string error);
    bool Tick(ulong nowMs, out string error);
    bool DispatchEvent(string eventName, string sourceId, byte[] msgpackArgs, out string error);
    bool CallExport(string fnName, byte[] argsMp, out byte[] outMp, out string error);
    ScriptVmStats GetStats();
}

public interface IScriptRuntime
{
    bool IsAvailable { get; }
    string RuntimeVersion { get; }
    IScriptVm CreateVm(ScriptEngineKind engine, string resourceName, ScriptVmLimits limits, IScriptHostSink sink);
}
