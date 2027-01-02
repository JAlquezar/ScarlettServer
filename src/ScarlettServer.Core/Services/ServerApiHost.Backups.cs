namespace ScarlettServer.Services;

/// <summary>The copies of what the server keeps: each so many minutes, from the panel or from the API.</summary>
public sealed partial class ServerApiHost
{
    private Func<string, string>? SettingsToTakeAway => Hosted is { } hosted ? hosted.ForElsewhere : null;

    public ServerBackupEntry MakeBackup(string note, string actor)
    {
        ServerBackupEntry made = ServerBackupService.CreateBackup(BaseDirectory, ConfigFilePath, note, _config.BackupRetentionCount, SettingsToTakeAway);
        Logs.WriteAudit(actor, "backup_create", made.FileName, made.Note);
        EmitLog("INFO", "backup", $"Backup made: {made.FileName}");
        foreach (string problem in made.Problems)
            EmitLog("ERROR", "backup", $"{made.FileName} has a damaged database ({problem}). The backups of before are kept: restore one of them.");
        foreach (string folder in made.TooBig)
            EmitLog("WARN", "backup", I18n.F("str.backup.too_big_fmt", made.FileName, folder, ServerBackupService.MostContentBytes >> 20));
        StateChanged?.Invoke();
        return made;
    }

    /// <summary>Also with the server open. What gives back is what could not be restored.</summary>
    public IReadOnlyList<string> RestoreBackup(string zipPath, string actor)
    {
        IReadOnlyList<string> problems = ServerBackupService.RestoreBackup(zipPath, BaseDirectory, ConfigFilePath, mods: Hosted is null, SettingsToTakeAway);
        Players.Load();
        Moderation.Load();
        Access.Load();
        World.Load();
        RulesGate.Load();
        Webhooks.Load();
        Staff.Load();
        VoiceBlocks.Load();
        WhitelistRequests.Load();
        Ace.Load();
        Resources.ScanAndReload();
        Logs.WriteAudit(actor, "backup_restore", System.IO.Path.GetFileName(zipPath));
        TellDamagedFiles();
        foreach (string problem in problems) EmitLog("ERROR", "backup", $"Not restored: {problem}");
        return problems;
    }

    private async Task AutoBackupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            int mins = Math.Clamp(_config.AutoBackupIntervalMinutes, 5, 1440);
            try { await Task.Delay(TimeSpan.FromMinutes(mins), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }

            if (!_config.AutoBackupEnabled) continue;
            try { MakeBackup(I18n.T("str.backup.note_auto"), "server"); }
            catch (Exception ex) { EmitLog("WARN", "backup", $"Auto-backup error: {ex.Message}"); }
        }
    }
}
