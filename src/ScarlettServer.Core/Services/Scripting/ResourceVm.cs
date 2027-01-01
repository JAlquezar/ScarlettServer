using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>What a machine asks of its host. Same numbers as ScarlettHostCall in scarlett_script_abi.h.</summary>
public enum HostCall : uint
{
    Log = 1, Emit, EmitNet, Listen, CallExport, CallRef, Resolve, Hold, Find, Invoke, BagGet, BagSet, BagWatch, Command,
}

/// <summary>What the host asks of a machine. Same numbers as ScarlettResourceEntry.</summary>
public enum VmEntry : uint { Event = 1, Export, Ref, Resolve, Command, Bag }

/// <summary>Result of a call between resources. Same numbers as ScarlettCallState.</summary>
public enum CallState { Missing, Done, Waiting, Failed }

/// <summary>An error that the script that called sees as its own.</summary>
public sealed class ScriptCallException(string message) : Exception(message);

public interface IResourceVmHost
{
    /// <summary>Receives and returns lists in MessagePack.</summary>
    byte[] OnHostCall(ResourceVm vm, HostCall call, byte[] args);
}

public sealed record ResourceVmLimits(ulong MemoryBytes = 256UL << 20, uint SliceMs = 500, uint LoadMs = 5000, uint Threads = 2048);

[StructLayout(LayoutKind.Sequential)]
public struct ResourceVmStats
{
    public ulong MemoryBytes, PeakMemoryBytes, CpuUs, Ticks;
    public uint Threads, Cuts, Functions, Errors;
}

/// <summary>One resource in its own Lua machine (version 2 of scarlett_script). Everything must be called from the same thread.</summary>
public sealed class ResourceVm : IDisposable
{
    private const string Lib = "scarlett_script";
    private const uint AbiVersion = 2;

    private static readonly DHost HostThunk = OnHost;        // these must outlive every machine
    private static readonly DReply ReplyThunk = OnReply;
    /// <summary>The engine answers with more than one function, and each server of the process has its own thread: one place for "the last one" mixed them up.</summary>
    private static readonly ConcurrentDictionary<IntPtr, DReply> NativeReplies = new();

    private readonly IResourceVmHost _host;
    private GCHandle _self;
    private IntPtr _vm;

    public ResourceVm(string name, uint instance, bool isServer, ResourceVmLimits limits, IResourceVmHost host)
    {
        if (!Available(out string why)) throw new InvalidOperationException(why);
        Name = name;
        Instance = instance;
        _host = host;
        _self = GCHandle.Alloc(this);
        var setup = new Setup
        {
            StructSize = (uint)Marshal.SizeOf<Setup>(), IsServer = isServer ? 1u : 0u, MaxMemoryBytes = limits.MemoryBytes, SliceMs = limits.SliceMs,
            LoadMs = limits.LoadMs, MaxThreads = limits.Threads, Instance = instance, Host = Marshal.GetFunctionPointerForDelegate(HostThunk), User = GCHandle.ToIntPtr(_self),
        };
        byte[] err = new byte[1024];
        _vm = Native.scarlett_resource_create(Z(name), ref setup, err, (uint)err.Length);
        if (_vm != IntPtr.Zero) return;
        _self.Free();
        throw new InvalidOperationException(Text(err));
    }

    public string Name { get; }
    public uint Instance { get; }
    /// <summary>In which units it expects what the functions of the host give.</summary>
    public ScriptDialect Dialect { get; set; }

    /// <summary>False with a library from before this version: the rest of the server goes on as always.</summary>
    public static bool Available(out string why)
    {
        why = "";
        if (!NativeScriptRuntime.EnsureLoaded(out why)) return false;
        try
        {
            uint abi = Native.scarlett_resource_abi();
            why = abi == AbiVersion ? "" : $"scarlett_script has version {abi} of the resource engine and {AbiVersion} is needed";
        }
        catch (EntryPointNotFoundException) { why = "scarlett_script is older than this server and has no resource engine"; }
        return why.Length == 0;
    }

    public bool Load(string file, byte[] code, ulong now, out string error)
    {
        byte[] err = new byte[2048];
        int rc = Native.scarlett_resource_load(Open(), Z(file), code, (uint)code.Length, now, err, (uint)err.Length);
        error = Text(err);
        return rc == 0;
    }

    /// <summary>Runs what is due and says when it wants to run again.</summary>
    public ulong Tick(ulong now, uint budgetUs)
    {
        _ = Native.scarlett_resource_tick(Open(), now, budgetUs, out ulong next);
        return next;
    }

    /// <summary>The list that the machine answers with, or null with the reason.</summary>
    public byte[]? Enter(VmEntry entry, byte[] args, ulong now, out string error)
    {
        var box = new ReplyBox();
        GCHandle handle = GCHandle.Alloc(box);
        try
        {
            byte[] err = new byte[2048];
            int rc = Native.scarlett_resource_enter(Open(), (uint)entry, args, (uint)args.Length, now, ReplyThunk, GCHandle.ToIntPtr(handle), err, (uint)err.Length);
            error = Text(err);
            return rc == 0 ? box.Data : null;
        }
        finally { handle.Free(); }
    }

    public void Hold(uint function, int delta) => Native.scarlett_resource_hold(Open(), function, delta);

    public ResourceVmStats Stats() { _ = Native.scarlett_resource_stats(Open(), out ResourceVmStats s); return s; }

    public void Dispose()
    {
        if (_vm == IntPtr.Zero) return;
        IntPtr vm = _vm;
        _vm = IntPtr.Zero;
        Native.scarlett_resource_destroy(vm);
        _self.Free();
    }

    private IntPtr Open() => _vm != IntPtr.Zero ? _vm : throw new ObjectDisposedException(Name);

    private sealed class ReplyBox { public byte[] Data = MpWriter.Nothing; }

    private static void OnReply(IntPtr ctx, IntPtr data, uint length)
    {
        if (GCHandle.FromIntPtr(ctx).Target is ReplyBox box) box.Data = Copy(data, length);
    }

    /// <summary>No exception may cross to the native side: it becomes an error of the script.</summary>
    private static int OnHost(IntPtr user, uint call, IntPtr args, uint length, IntPtr reply, IntPtr ctx)
    {
        byte[] answer;
        int rc = 0;
        try
        {
            var vm = (ResourceVm)GCHandle.FromIntPtr(user).Target!;
            answer = vm._host.OnHostCall(vm, (HostCall)call, Copy(args, length));
        }
        catch (ScriptCallException ex) { answer = MpWriter.One(ex.Message); rc = -1; }
        catch (FormatException ex) { answer = MpWriter.One($"wrong arguments: {ex.Message}"); rc = -1; }
        catch (Exception ex) { answer = MpWriter.One($"the server could not do it ({ex.GetType().Name}: {ex.Message})"); rc = -1; }

        DReply native = NativeReplies.GetOrAdd(reply, static p => Marshal.GetDelegateForFunctionPointer<DReply>(p));
        GCHandle pin = GCHandle.Alloc(answer, GCHandleType.Pinned);
        try { native(ctx, pin.AddrOfPinnedObject(), (uint)answer.Length); }
        finally { pin.Free(); }
        return rc;
    }

    private static byte[] Copy(IntPtr p, uint n) { byte[] b = new byte[n]; if (n > 0) Marshal.Copy(p, b, 0, (int)n); return b; }
    private static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
    private static string Text(byte[] b) { int end = Array.IndexOf(b, (byte)0); return Encoding.UTF8.GetString(b, 0, end < 0 ? b.Length : end); }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DReply(IntPtr ctx, IntPtr mp, uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DHost(IntPtr user, uint call, IntPtr args, uint length, IntPtr reply, IntPtr ctx);

    [StructLayout(LayoutKind.Sequential)]
    private struct Setup
    {
        public uint StructSize, IsServer;
        public ulong MaxMemoryBytes;
        public uint SliceMs, LoadMs, MaxThreads, Instance;
        public IntPtr Host, User;
    }

    private static class Native
    {
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern uint scarlett_resource_abi();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr scarlett_resource_create(byte[] name, ref Setup setup, byte[] err, uint cap);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void scarlett_resource_destroy(IntPtr vm);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_resource_load(IntPtr vm, byte[] file, byte[] code, uint length, ulong now, byte[] err, uint cap);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_resource_tick(IntPtr vm, ulong now, uint budgetUs, out ulong next);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_resource_enter(IntPtr vm, uint entry, byte[] args, uint length, ulong now, DReply reply, IntPtr ctx, byte[] err, uint cap);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void scarlett_resource_hold(IntPtr vm, uint function, int delta);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int scarlett_resource_stats(IntPtr vm, out ResourceVmStats stats);
    }
}
