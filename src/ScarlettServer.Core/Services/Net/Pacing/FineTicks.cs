using System.Runtime.InteropServices;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Timers of one millisecond while it is in use. Without it, Windows wakes the program every 15.6 ms, so a turn of 12 ms
/// lasts 16 or 31. The other systems already have fine timers.
/// </summary>
public sealed class FineTicks : IDisposable
{
    private const uint PeriodMs = 1;
    private bool _active;

    public FineTicks() => _active = OperatingSystem.IsWindows() && TimeBeginPeriod(PeriodMs) == 0;

    public void Dispose()
    {
        if (!_active) return;
        _active = false;
        _ = TimeEndPeriod(PeriodMs);
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint periodMs);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint periodMs);
}
