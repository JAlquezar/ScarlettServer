using System.IO;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Generates multi-instance profile paths, auto-restart headless watchdog scripts,
/// and 2nd-PC Windows startup Scheduled Task/Service installers.
/// </summary>
public static class DeploymentTools
{
    public static string SanitizeProfileName(string raw)
    {
        string clean = new string((raw ?? string.Empty).Trim()
            .Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_')
            .ToArray());
        return string.IsNullOrWhiteSpace(clean) ? "default" : clean.ToLowerInvariant();
    }

    public static string ResolveProfileConfigPath(string profileName)
    {
        string safe = SanitizeProfileName(profileName);
        string dir = Path.Combine(AppContext.BaseDirectory, "profiles", safe);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "server-config.json");
    }

    public static string BuildWatchdogScript(string exePath, string? configPath, string? profileName)
    {
        string args = BuildHeadlessArgs(configPath, profileName);
        var sb = new StringBuilder();
        sb.AppendLine("# Scarlett Server Host v0.5.0 - Auto-Restart Watchdog");
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine("$env:SCARLETT_SUPERVISED = '1'");  // to restart it only has to end
        sb.AppendLine($"$exe = '{EscapePs(exePath)}'");
        sb.AppendLine($"$args = @({args})");
        sb.AppendLine("$logDir = Join-Path (Split-Path -Parent $exe) 'logs'");
        sb.AppendLine("New-Item -ItemType Directory -Path $logDir -Force | Out-Null");
        sb.AppendLine("$watchdogLog = Join-Path $logDir 'watchdog.log'");
        sb.AppendLine("while ($true) {");
        sb.AppendLine("    $ts = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'");
        sb.AppendLine("    Add-Content $watchdogLog \"[$ts] Starting ScarlettServer ($($args -join ' '))\"");
        sb.AppendLine("    $proc = Start-Process -FilePath $exe -ArgumentList $args -NoNewWindow -PassThru");
        sb.AppendLine("    $proc.WaitForExit()");
        sb.AppendLine("    $ts2 = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'");
        sb.AppendLine("    Add-Content $watchdogLog \"[$ts2] Exited with code $($proc.ExitCode). Restarting in 5s...\"");
        sb.AppendLine("    Start-Sleep -Seconds 5");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public static string BuildWindowsServiceScript(string taskName, string exePath, string? configPath, string? profileName)
    {
        string cleanTask = SanitizeProfileName(taskName);
        string watchdogFile = $"start-watchdog-{cleanTask}.ps1";
        var sb = new StringBuilder();
        sb.AppendLine("# Run as Administrator on your 2nd PC to register ScarlettServer auto-start at boot");
        sb.AppendLine("param([switch]$Uninstall)");
        sb.AppendLine($"$taskName = 'ScarlettServerHost-{cleanTask}'");
        sb.AppendLine("if ($Uninstall) {");
        sb.AppendLine("    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue");
        sb.AppendLine("    Write-Output \"Removed scheduled service task: $taskName\"");
        sb.AppendLine("    exit 0");
        sb.AppendLine("}");
        sb.AppendLine($"$scriptPath = Join-Path $PSScriptRoot '{watchdogFile}'");
        sb.AppendLine("$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument \"-NoProfile -ExecutionPolicy Bypass -File `\"$scriptPath`\"\"");
        sb.AppendLine("$trigger = New-ScheduledTaskTrigger -AtStartup");
        sb.AppendLine("$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest");
        sb.AppendLine("$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1)");
        sb.AppendLine("Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null");
        sb.AppendLine("Write-Output \"Installed boot service task: $taskName (use -Uninstall to remove)\"");
        return sb.ToString();
    }

    public static string WriteDeploymentScripts(string baseDir, string exePath, string? configPath, string? profileName)
    {
        string deployDir = Path.Combine(baseDir, "deploy");
        Directory.CreateDirectory(deployDir);
        string tag = string.IsNullOrWhiteSpace(profileName) ? "default" : SanitizeProfileName(profileName);

        File.WriteAllText(
            Path.Combine(deployDir, $"start-watchdog-{tag}.ps1"),
            BuildWatchdogScript(exePath, configPath, profileName),
            new UTF8Encoding(false));

        File.WriteAllText(
            Path.Combine(deployDir, $"install-service-{tag}.ps1"),
            BuildWindowsServiceScript(tag, exePath, configPath, profileName),
            new UTF8Encoding(false));

        return deployDir;
    }

    private static string BuildHeadlessArgs(string? configPath, string? profileName)
    {
        if (!string.IsNullOrWhiteSpace(profileName))
            return $"'--headless', '--profile', '{EscapePs(profileName)}'";
        if (!string.IsNullOrWhiteSpace(configPath))
            return $"'--headless', '--config', '{EscapePs(configPath)}'";
        return "'--headless'";
    }

    private static string EscapePs(string s) => (s ?? string.Empty).Replace("'", "''");
}
