using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace ScarlettServer.Services;

public static partial class ServerUpdater
{
    /// <summary>The update that the panel makes before opening.</summary>
    public static StartupUpdateFlow StartupFlow(string? hubUrl) => new(
        ct => CheckAsync(hubUrl, ct),
        (release, progress, ct) => DownloadAndApplyAsync(release, log: null, progress, ct),
        OtherInstanceRunning);

    /// <summary>--check-update: writes the answer and gives the exit code, 1 if nobody could answer.</summary>
    public static async Task<(int Code, HostReleaseInfo? Newer)> CheckFromConsoleAsync(string? hubUrl)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        HostUpdateCheck found;
        try { found = await CheckAsync(hubUrl, limit.Token); }
        catch (OperationCanceledException) { found = new HostUpdateCheck(UpdateCheckState.Unreachable, null, TimeoutReason); }

        switch (found.State)
        {
            case UpdateCheckState.Unreachable:
                Console.Error.WriteLine($"[updater] could not check for updates ({found.Reason}).");
                return (1, null);
            case UpdateCheckState.Available:
                Console.WriteLine($"[updater] Update available: {found.Release!.Tag} (current {CurrentTag}). {found.Release.HtmlUrl}");
                return (0, found.Release);
            default:
                Console.WriteLine($"[updater] ScarlettServer {CurrentTag} is up to date.");
                return (0, null);
        }
    }

    /// <summary>Another server open from this same folder may have players: its files are not touched.</summary>
    public static bool OtherInstanceRunning()
    {
        if (Environment.ProcessPath is not { } mine)
            return false;

        bool found = false;
        foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(mine)))
        {
            using (process)
            {
                if (found || process.Id == Environment.ProcessId) continue;
                try { found = string.Equals(process.MainModule?.FileName, mine, StringComparison.OrdinalIgnoreCase); }
                catch (InvalidOperationException) { /* it has just closed */ }
                catch (Win32Exception) { found = true; }  // it does not let us look: better not to touch anything
            }
        }
        return found;
    }
}
