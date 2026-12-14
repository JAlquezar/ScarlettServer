using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Zero-NuGet P/Invoke bridge to native cross-platform scarlett_script (.dll/.so/.dylib)
/// hosting isolated CfxLua 5.4 (MIT) and QuickJS-ng (MIT) VMs.
/// </summary>
public sealed class NativeScriptRuntime : IScriptRuntime
{
    private const string LibName = "scarlett_script";
    private static int _resolverRegistered;
    private static IntPtr _libHandle;

    public NativeScriptRuntime() => EnsureResolver();

    public bool IsAvailable => EnsureLoaded(out _);

    public string RuntimeVersion
    {
        get
        {
            if (!EnsureLoaded(out _)) return "unavailable";
            try { return Marshal.PtrToStringUTF8(Native.scarlett_script_version()) ?? "scarlett_script"; }
            catch { return "unavailable"; }
        }
    }

    public IScriptVm CreateVm(ScriptEngineKind engine, string resourceName, ScriptVmLimits limits, IScriptHostSink sink)
    {
        if (!EnsureLoaded(out string reason))
            throw new InvalidOperationException($"Native script runtime unavailable: {reason}");
        return new NativeScriptVm(engine, resourceName, limits, sink);
    }

    public static bool EnsureLoaded(out string pathOrError)
    {
        EnsureResolver();
        if (_libHandle != IntPtr.Zero) { pathOrError = "loaded"; return true; }

        foreach (string candidate in EnumerateCandidates())
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out IntPtr h))
            {
                _libHandle = h;
                pathOrError = candidate;
                return true;
            }
            if (!Path.IsPathRooted(candidate) && NativeLibrary.TryLoad(candidate, out IntPtr h2))
            {
                _libHandle = h2;
                pathOrError = candidate;
                return true;
            }
        }
        pathOrError = "scarlett_script native binary not found";
        return false;
    }

    private static void EnsureResolver()
    {
        if (Interlocked.CompareExchange(ref _resolverRegistered, 1, 0) == 0)
            NativeLibraryRegistry.Register(LibName, (asm, sp) => ResolveLibrary(LibName, asm, sp));
    }

    private static IntPtr ResolveLibrary(string name, Assembly asm, DllImportSearchPath? sp)
    {
        if (!string.Equals(name, LibName, StringComparison.Ordinal)) return IntPtr.Zero;
        if (_libHandle != IntPtr.Zero) return _libHandle;
        foreach (string c in EnumerateCandidates())
        {
            if (NativeLibrary.TryLoad(c, asm, sp, out IntPtr h)) { _libHandle = h; return h; }
        }
        return IntPtr.Zero;
    }

    private static IEnumerable<string> EnumerateCandidates()
    {
        string? envPath = Environment.GetEnvironmentVariable("SCARLETT_SCRIPT_LIB");
        if (!string.IsNullOrWhiteSpace(envPath)) yield return envPath.Trim();

        string fileName = OperatingSystem.IsWindows() ? "scarlett_script.dll"
            : (OperatingSystem.IsMacOS() ? "libscarlett_script.dylib" : "libscarlett_script.so");

        yield return Path.Combine(AppContext.BaseDirectory, fileName);

        string? cur = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && cur is not null; i++)
        {
            yield return Path.Combine(cur, "native", "ScarlettScript", "out", fileName);
            cur = Directory.GetParent(cur)?.FullName;
        }
        yield return fileName;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeLimits { public ulong MaxMem; public uint MaxTickMs; public uint MaxInstr; public int Sandbox; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeStats { public ulong MemUsed; public ulong PeakMem; public uint Threads; public ulong Ticks; public uint Watchdog; public ulong CpuUs; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void DLog(IntPtr user, int level, IntPtr msg);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void DEmit(IntPtr user, IntPtr ev, int scope, IntPtr target, IntPtr mp, uint len);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DExport(IntPtr user, IntPtr res, IntPtr fn, IntPtr args, uint len, IntPtr outMp, ref uint outLen);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DBagGet(IntPtr user, IntPtr bag, IntPtr key, IntPtr outJson, uint cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void DBagSet(IntPtr user, IntPtr bag, IntPtr key, IntPtr valJson, int rep);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DKvpGet(IntPtr user, IntPtr key, IntPtr outVal, uint cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void DKvpSet(IntPtr user, IntPtr key, IntPtr val);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DAceCheck(IntPtr user, IntPtr principal, IntPtr obj);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int DInvokeNative(IntPtr user, ulong hash, IntPtr args, uint len, IntPtr outMp, ref uint outLen);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeCallbacks
    {
        public DLog? OnLog;
        public DEmit? OnEmit;
        public DExport? OnCallExport;
        public DBagGet? OnBagGet;
        public DBagSet? OnBagSet;
        public DKvpGet? OnKvpGet;
        public DKvpSet? OnKvpSet;
        public DAceCheck? OnAce;
        public DInvokeNative? OnNative;
    }

    internal static class Native
    {
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr scarlett_script_version();
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr scarlett_vm_create(int kind, byte[] resNameUtf8, ref NativeLimits lim, ref NativeCallbacks cbs, IntPtr user);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern void scarlett_vm_destroy(IntPtr vm);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_vm_eval(IntPtr vm, byte[] chunkUtf8, byte[] codeUtf8, uint codeLen, byte[] errBuf, uint errCap);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_vm_tick(IntPtr vm, ulong nowMs, byte[] errBuf, uint errCap);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_vm_dispatch_event(IntPtr vm, byte[] evUtf8, byte[] srcUtf8, byte[] mp, uint mpLen, byte[] errBuf, uint errCap);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_vm_call_export(IntPtr vm, byte[] fnUtf8, byte[] argsMp, uint argsLen, byte[] outMp, ref uint outLen, byte[] errBuf, uint errCap);
        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_vm_get_stats(IntPtr vm, out NativeStats stats);
    }

    private sealed class NativeScriptVm : IScriptVm
    {
        private readonly object _vmLock = new();
        private readonly IScriptHostSink _sink;
        private readonly NativeCallbacks _cbs; // keep delegates rooted for VM lifetime
        private IntPtr _vm;

        public ScriptEngineKind Engine { get; }
        public string ResourceName { get; }

        public NativeScriptVm(ScriptEngineKind engine, string resName, ScriptVmLimits limits, IScriptHostSink sink)
        {
            Engine = engine;
            ResourceName = resName;
            _sink = sink;
            _cbs = new NativeCallbacks
            {
                OnLog = (_, lvl, msg) => _sink.OnLog(ResourceName, lvl, ReadUtf8(msg)),
                OnEmit = (_, ev, sc, tgt, mp, len) => _sink.OnEmitEvent(ResourceName, ReadUtf8(ev), sc, ReadUtf8(tgt), CopyBytes(mp, len)),
                OnCallExport = (IntPtr _, IntPtr r, IntPtr f, IntPtr args, uint alen, IntPtr outMp, ref uint olen) =>
                {
                    if (!_sink.TryCallExport(ReadUtf8(r), ReadUtf8(f), CopyBytes(args, alen), out byte[] ret)) { olen = 0; return -1; }
                    int n = (int)Math.Min((uint)ret.Length, olen);
                    Marshal.Copy(ret, 0, outMp, n);
                    olen = (uint)n;
                    return 0;
                },
                OnBagGet = (_, b, k, outPtr, cap) => WriteOutString(_sink.OnStateBagGet(ReadUtf8(b), ReadUtf8(k)), outPtr, cap),
                OnBagSet = (_, b, k, v, rep) => _sink.OnStateBagSet(ReadUtf8(b), ReadUtf8(k), ReadUtf8(v), rep != 0),
                OnKvpGet = (_, k, outPtr, cap) => WriteOutString(_sink.OnKvpGet(ResourceName, ReadUtf8(k)), outPtr, cap),
                OnKvpSet = (_, k, v) => _sink.OnKvpSet(ResourceName, ReadUtf8(k), ReadUtf8(v)),
                OnAce = (_, p, o) => _sink.OnAceCheck(ReadUtf8(p), ReadUtf8(o)) ? 1 : 0,
            };

            var natLim = new NativeLimits { MaxMem = limits.MaxMemoryBytes, MaxTickMs = limits.MaxTickMs, MaxInstr = limits.MaxInstructionsPerTick, Sandbox = limits.SandboxStrict ? 1 : 0 };
            NativeCallbacks cbCopy = _cbs;
            _vm = Native.scarlett_vm_create((int)engine, ToUtf8Z(resName), ref natLim, ref cbCopy, IntPtr.Zero);
            if (_vm == IntPtr.Zero) throw new InvalidOperationException($"Failed to initialize {engine} VM for '{resName}'.");
        }

        public bool Eval(string chunkName, string code, out string error)
        {
            lock (_vmLock)
            {
                if (_vm == IntPtr.Zero) { error = "vm_disposed"; return false; }
                byte[] err = new byte[512];
                byte[] codeBytes = Encoding.UTF8.GetBytes(code);
                int rc = Native.scarlett_vm_eval(_vm, ToUtf8Z(chunkName), codeBytes, (uint)codeBytes.Length, err, (uint)err.Length);
                error = ReadNullTerm(err);
                return rc == 0;
            }
        }

        public bool Tick(ulong nowMs, out string error)
        {
            lock (_vmLock)
            {
                if (_vm == IntPtr.Zero) { error = "vm_disposed"; return false; }
                byte[] err = new byte[512];
                int rc = Native.scarlett_vm_tick(_vm, nowMs, err, (uint)err.Length);
                error = ReadNullTerm(err);
                return rc == 0;
            }
        }

        public bool DispatchEvent(string eventName, string sourceId, byte[] msgpackArgs, out string error)
        {
            lock (_vmLock)
            {
                if (_vm == IntPtr.Zero) { error = "vm_disposed"; return false; }
                byte[] err = new byte[512];
                int rc = Native.scarlett_vm_dispatch_event(_vm, ToUtf8Z(eventName), ToUtf8Z(sourceId), msgpackArgs, (uint)msgpackArgs.Length, err, (uint)err.Length);
                error = ReadNullTerm(err);
                return rc == 0;
            }
        }

        public bool CallExport(string fnName, byte[] argsMp, out byte[] outMp, out string error)
        {
            lock (_vmLock)
            {
                if (_vm == IntPtr.Zero) { outMp = Array.Empty<byte>(); error = "vm_disposed"; return false; }
                byte[] err = new byte[512];
                byte[] buf = new byte[65536];
                uint outLen = (uint)buf.Length;
                int rc = Native.scarlett_vm_call_export(_vm, ToUtf8Z(fnName), argsMp, (uint)argsMp.Length, buf, ref outLen, err, (uint)err.Length);
                error = ReadNullTerm(err);
                outMp = rc == 0 && outLen > 0 ? buf.AsSpan(0, (int)outLen).ToArray() : Array.Empty<byte>();
                return rc == 0;
            }
        }

        public ScriptVmStats GetStats()
        {
            lock (_vmLock)
            {
                if (_vm == IntPtr.Zero) return new ScriptVmStats(0, 0, 0, 0, 0, 0);
                Native.scarlett_vm_get_stats(_vm, out NativeStats s);
                return new ScriptVmStats(s.MemUsed, s.PeakMem, s.Threads, s.Ticks, s.Watchdog, s.CpuUs);
            }
        }

        public void Dispose()
        {
            lock (_vmLock)
            {
                if (_vm != IntPtr.Zero) { Native.scarlett_vm_destroy(_vm); _vm = IntPtr.Zero; }
            }
        }

        private static byte[] ToUtf8Z(string s) => Encoding.UTF8.GetBytes((s ?? "") + "\0");
        private static string ReadUtf8(IntPtr p) => p == IntPtr.Zero ? "" : (Marshal.PtrToStringUTF8(p) ?? "");
        private static byte[] CopyBytes(IntPtr p, uint len) { if (p == IntPtr.Zero || len == 0) return Array.Empty<byte>(); byte[] b = new byte[len]; Marshal.Copy(p, b, 0, (int)len); return b; }
        private static int WriteOutString(string? val, IntPtr outPtr, uint cap)
        {
            if (val is null || outPtr == IntPtr.Zero || cap == 0) return -1;
            byte[] bytes = Encoding.UTF8.GetBytes(val + "\0");
            int n = Math.Min(bytes.Length, (int)cap);
            Marshal.Copy(bytes, 0, outPtr, n);
            Marshal.WriteByte(outPtr, n - 1, 0);
            return 0;
        }
        private static string ReadNullTerm(byte[] buf)
        {
            int end = Array.IndexOf(buf, (byte)0);
            return end <= 0 ? "" : Encoding.UTF8.GetString(buf, 0, end);
        }
    }
}
