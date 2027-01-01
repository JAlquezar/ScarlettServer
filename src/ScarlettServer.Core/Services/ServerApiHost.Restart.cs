using System.Globalization;
using ScarlettServer.Services.Restart;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>Restarting with a warning. The players hear it, and their launchers, which then go back in without asking.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>The launcher asks each two seconds and the game each one, so with this both have heard the last word.</summary>
    private static readonly TimeSpan LastWord = TimeSpan.FromSeconds(3);

    private readonly RestartPlan _restart = new();

    /// <summary>It is time. Whoever opened this server closes it and opens it again.</summary>
    public event Action? RestartDue;

    public void RestartIn(TimeSpan wait, string actor)
    {
        _restart.In(wait, DateTimeOffset.UtcNow);
        Logs.WriteAudit(actor, "restart", "*", wait.ToString("c", CultureInfo.InvariantCulture));
    }

    public bool CancelRestart(string actor)
    {
        if (!_restart.Cancel()) return false;
        Logs.WriteAudit(actor, "restart_cancel", "*", "");
        Tell(-1, I18n.T("str.srv.restart_cancelled"));
        return true;
    }

    public string FormatRestart() => _restart.At is not { } at ? "no restart planned"
        : $"restart at {at.ToLocalTime():yyyy-MM-dd HH:mm:ss}{(_config.ScheduledRestartMinutes > 0 ? $" (each {_config.ScheduledRestartMinutes} min)" : "")}";

    /// <summary>The last word before closing to open again. With nobody inside there is nobody to wait for.</summary>
    public async Task SayRestartNowAsync()
    {
        _world?.Happened("txAdmin:events:serverShuttingDown", new() { ["delay"] = (long)LastWord.TotalMilliseconds, ["author"] = "Scarlett", ["message"] = "" });
        Tell(0, I18n.T("str.srv.restart_now"));
        if (!_sessions.IsEmpty) await Task.Delay(LastWord);
    }

    private async Task RestartLoopAsync(CancellationToken ct)
    {
        _restart.Forget();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                _restart.Every(_config.ScheduledRestartMinutes, DateTimeOffset.UtcNow);
                int? left = _restart.Tick(DateTimeOffset.UtcNow);
                if (left is null) continue;
                if (left > 0)
                {
                    _world?.Happened("txAdmin:events:scheduledRestart", new() { ["secondsRemaining"] = (long)left });
                    Tell(left.Value, I18n.F("str.srv.restart_in_fmt", left >= 120 ? $"{Math.Round(left.Value / 60.0)} min" : $"{left} s"));
                    continue;
                }
                await SayRestartNowAsync();
                if (RestartDue is null) EmitLog("WARN", "restart", "Nobody can restart this server from here.");
                else RestartDue.Invoke();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* the server is closing */ }
    }

    /// <param name="seconds">The ones left. Zero is now, and less than zero that it is not going to happen.</param>
    private void Tell(int seconds, string text)
    {
        EmitLog("WARN", "restart", text);
        // First this one: a launcher that reads both has to end with the words.
        foreach (string id in GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase))
            Commands.Enqueue(id, "restart", new Dictionary<string, string> { ["seconds"] = seconds.ToString(CultureInfo.InvariantCulture) });
        BroadcastAnnouncement(text);
    }
}
