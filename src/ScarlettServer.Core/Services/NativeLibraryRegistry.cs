using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ScarlettServer.Services;

/// <summary>
/// Single assembly-wide DllImportResolver dispatcher for ScarlettServer.Core so multiple
/// zero-NuGet P/Invoke modules (SQLite3, scarlett_script) share one resolver cleanly.
/// </summary>
internal static class NativeLibraryRegistry
{
    private static readonly ConcurrentDictionary<string, Func<Assembly, DllImportSearchPath?, IntPtr>> Handlers =
        new(StringComparer.Ordinal);
    private static int _registered;

    public static void Register(string libraryName, Func<Assembly, DllImportSearchPath?, IntPtr> handler)
    {
        Handlers[libraryName] = handler;
        if (Interlocked.CompareExchange(ref _registered, 1, 0) == 0)
            NativeLibrary.SetDllImportResolver(typeof(NativeLibraryRegistry).Assembly, Dispatch);
    }

    private static IntPtr Dispatch(string libraryName, Assembly assembly, DllImportSearchPath? searchPath) =>
        Handlers.TryGetValue(libraryName, out var handler) ? handler(assembly, searchPath) : IntPtr.Zero;
}
