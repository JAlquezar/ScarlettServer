using System.Globalization;

namespace ScarlettServer.Services;

public static partial class ConsoleCommandProcessor
{
    private static void Restart(string arg, string value, ServerApiHost apiHost, ServerConfig config, string? configPath, Action? onUiRefresh)
    {
        switch (arg.ToLowerInvariant())
        {
            case "":
                break;
            case "now":
                apiHost.RestartIn(TimeSpan.Zero, "Console");
                return;
            case "cancel":
                if (!apiHost.CancelRestart("Console")) apiHost.EmitLog("WARN", "cmd", "There was no restart planned.");
                return;
            case "every" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes <= 1440:
                config.ScheduledRestartMinutes = minutes;
                ServerConfigStore.Save(config, configPath);
                apiHost.UpdateConfig(config);
                apiHost.Logs.WriteAudit("Console", "restart_every", "*", $"{minutes} min");
                onUiRefresh?.Invoke();
                apiHost.EmitLog("ADMIN", "cmd", minutes > 0 ? $"Restart -> each {minutes} min, from now" : "Restart -> OFF");
                return;
            case var _ when int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds <= ConsoleCatalog.MaxRestartWait:
                apiHost.RestartIn(TimeSpan.FromSeconds(seconds), "Console");
                break;
            default:
                // In the console of FiveM, this is how a resource is restarted.
                if (apiHost.Resources.Find(arg) is not null) TryExecute($"/resource restart {arg}", apiHost, config, configPath, onUiRefresh);
                else apiHost.EmitLog("WARN", "cmd", "Usage: /restart [seconds | now | cancel]  or  /restart every <minutes>");
                return;
        }
        apiHost.EmitLog("ADMIN", "cmd", $"Restart -> {apiHost.FormatRestart()}");
    }
}
