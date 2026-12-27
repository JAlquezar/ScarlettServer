namespace ScarlettServer.Services;

public enum StartupUpdateStage { Checking, Downloading, Installing }

public sealed record StartupUpdateStep(StartupUpdateStage Stage, string Tag, double Fraction);

public enum StartupUpdateOutcome { UpToDate, Restart, Unreachable, NotifyOnly, Failed, Skipped }

/// <summary><paramref name="ExePath"/> is the program to start, only with <see cref="StartupUpdateOutcome.Restart"/>.</summary>
public sealed record StartupUpdateResult(StartupUpdateOutcome Outcome, string Tag, string Detail, string ExePath);

/// <summary>
/// The update that is made when the program opens, without its window. It never throws: every result but
/// <see cref="StartupUpdateOutcome.Restart"/> means that the installed version opens.
/// </summary>
public sealed class StartupUpdateFlow(
    Func<CancellationToken, Task<HostUpdateCheck>> check,
    Func<HostReleaseInfo, IProgress<double>, CancellationToken, Task<string>> install,
    Func<bool> otherInstanceRunning)
{
    public TimeSpan CheckLimit { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>A slow download goes on; one that receives nothing for this long is given up.</summary>
    public TimeSpan StallLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>A program that has just been updated does not update itself again: it could go on forever.</summary>
    public static bool ShouldRun(bool autoCheck, int waitPid) => autoCheck && waitPid <= 0;

    public async Task<StartupUpdateResult> RunAsync(IProgress<StartupUpdateStep> steps, CancellationToken skip)
    {
        string tag = "";
        try
        {
            steps.Report(new StartupUpdateStep(StartupUpdateStage.Checking, "", 0));
            HostUpdateCheck found = await CheckInTimeAsync(skip);
            if (found.State == UpdateCheckState.Unreachable)
                return Opens(StartupUpdateOutcome.Unreachable, "", found.Reason);
            if (found.State != UpdateCheckState.Available || found.Release is not { } release)
                return Opens(StartupUpdateOutcome.UpToDate, "", "");

            tag = release.Tag;
            // The address of the hub is written by each owner, and its checksum comes in the same answer.
            if (release.FromHub)
                return Opens(StartupUpdateOutcome.NotifyOnly, tag, "it comes from the hub, not from GitHub");
            if (otherInstanceRunning())
                return Opens(StartupUpdateOutcome.NotifyOnly, tag, "another Scarlett Server is open from the same folder");

            return new StartupUpdateResult(StartupUpdateOutcome.Restart, tag, "", await InstallAsync(release, steps, skip));
        }
        catch (OperationCanceledException) when (skip.IsCancellationRequested)
        {
            return Opens(StartupUpdateOutcome.Skipped, tag, "");
        }
        catch (Exception ex)
        {
            return Opens(StartupUpdateOutcome.Failed, tag, ex.Message);
        }
    }

    private static StartupUpdateResult Opens(StartupUpdateOutcome outcome, string tag, string detail) => new(outcome, tag, detail, "");

    private async Task<HostUpdateCheck> CheckInTimeAsync(CancellationToken skip)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(skip);
        limit.CancelAfter(CheckLimit);
        try
        {
            return await check(limit.Token);
        }
        catch (OperationCanceledException) when (!skip.IsCancellationRequested)
        {
            return new HostUpdateCheck(UpdateCheckState.Unreachable, null, ServerUpdater.TimeoutReason);
        }
    }

    /// <summary>Downloads and installs, giving up if the download stops. Returns the program to start.</summary>
    public async Task<string> InstallAsync(HostReleaseInfo release, IProgress<StartupUpdateStep> steps, CancellationToken skip)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(skip);
        stall.CancelAfter(StallLimit);
        steps.Report(new StartupUpdateStep(StartupUpdateStage.Downloading, release.Tag, 0));
        var progress = new Now(fraction =>
        {
            bool done = fraction >= 1;
            stall.CancelAfter(done ? Timeout.InfiniteTimeSpan : StallLimit);
            steps.Report(new StartupUpdateStep(done ? StartupUpdateStage.Installing : StartupUpdateStage.Downloading, release.Tag, fraction));
        });
        try
        {
            return await install(release, progress, stall.Token);
        }
        catch (OperationCanceledException) when (!skip.IsCancellationRequested)
        {
            throw new TimeoutException(I18n.F("str.srv.update_why_stalled_fmt", (int)StallLimit.TotalSeconds));
        }
    }

    /// <summary>Progress&lt;T&gt; reports later and from another thread; the time limit needs it at once.</summary>
    private sealed class Now(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
