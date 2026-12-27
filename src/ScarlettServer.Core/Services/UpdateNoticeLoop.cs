namespace ScarlettServer.Services;

/// <summary>For a server without a window: it says in the console that there is a new version, and installs nothing.</summary>
public sealed class UpdateNoticeLoop(Func<bool> enabled, Func<CancellationToken, Task<HostUpdateCheck>> check, Action<string> say)
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(30);

    private string _saidTag = "";
    private bool _saidUnreachable;

    public async Task RunAsync(TimeSpan every, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(every);
        try
        {
            do await CheckOnceAsync(ct);
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* the server is closing */ }
    }

    public async Task CheckOnceAsync(CancellationToken ct)
    {
        if (!enabled()) return;
        HostUpdateCheck found = await check(ct);
        bool unreachable = found.State == UpdateCheckState.Unreachable;
        if (unreachable && !_saidUnreachable)
            say($"[updater] could not check for updates ({found.Reason}).");
        _saidUnreachable = unreachable;

        if (found.State != UpdateCheckState.Available || found.Release is not { } release || release.Tag == _saidTag) return;
        _saidTag = release.Tag;
        say($"[updater] Scarlett Server {release.Tag} is available (installed: {ServerUpdater.CurrentTag}). {release.HtmlUrl}");
    }
}
