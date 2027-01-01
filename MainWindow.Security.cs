using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private int _consoleQueued;

    /// <summary>Lines come in bursts, and each one painted the whole text again. One time for all of those of a moment is enough.</summary>
    private void QueueConsoleRebuild()
    {
        if (Interlocked.Exchange(ref _consoleQueued, 1) != 0) return;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(250);
            Volatile.Write(ref _consoleQueued, 0);
            if (TabConsole.IsChecked == true) RebuildConsoleText();
            else RefreshRecentEvents();
        });
    }

    private void RebuildConsoleText()
    {
        RefreshRecentEvents();
        if (ServerLogBox is null) return;
        ServerLogBox.Text = _apiHost.Logs.GetFilteredText(_activeLogFilter);
        ServerLogBox.ScrollToEnd();
    }

    private void OnLogLevelChipChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string level)
        {
            _activeLogFilter = level;
            RebuildConsoleText();
        }
    }

    private void OnOpenLogsFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_apiHost.Logs.LogsDirectory);
        Process.Start(new ProcessStartInfo(_apiHost.Logs.LogsDirectory) { UseShellExecute = true });
    }

    private void OnClearLog(object sender, RoutedEventArgs e)
    {
        _apiHost.Logs.ClearBuffer();
        ServerLogBox.Clear();
    }

    private void OnSavePlayerRole(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        string role = (CmbPlayerRole.SelectedItem as ComboBoxItem)?.Tag as string ?? "player";
        string saved = _apiHost.Access.SetRole(rec.PlayerId, role);
        _apiHost.Logs.WriteAudit("HostUI", "set_role", rec.PlayerId, saved);
        RefreshPlayersList();
        RefreshSecurityViews();
    }

    private void OnWhitelistSelectedPlayer(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.Access.AddToWhitelist(rec.PlayerId, rec.Username);
        _apiHost.Logs.WriteAudit("HostUI", "whitelist_add", rec.PlayerId, rec.Username);
        RefreshSecurityViews();
    }

    private void RefreshSecurityViews()
    {
        if (ListWhitelistCards is null || ListServerBackupsCards is null)
            return;

        _suppressUiEvents = true;
        ChkEnableWhitelist.IsChecked = _config.EnableWhitelist;
        ChkEnableQueue.IsChecked = _config.EnableQueue;
        TxtRateLimit.Text = _config.RateLimitPerMinute.ToString();
        TxtAdminApiKey.Text = _config.AdminApiKey;
        ChkAutoBackup.IsChecked = _config.AutoBackupEnabled;
        TxtBackupInterval.Text = _config.AutoBackupIntervalMinutes.ToString();
        TxtBackupRetention.Text = _config.BackupRetentionCount.ToString();
        _suppressUiEvents = false;

        RenderWhitelist();
        RenderServerBackups();
        TxtAuditLog.Text = _apiHost.Logs.ReadRecentAudit();
        TxtAuditLog.ScrollToEnd();
    }

    private void RenderWhitelist()
    {
        ListWhitelistCards.Children.Clear();
        IReadOnlyList<WhitelistEntry> items = _apiHost.Access.GetWhitelist();
        if (items.Count == 0)
        {
            ListWhitelistCards.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.sec_wl_empty"),
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("Muted"),
            });
            return;
        }

        foreach (WhitelistEntry w in items)
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = w.PlayerId, FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
            if (!string.IsNullOrWhiteSpace(w.Note))
                left.Children.Add(new TextBlock { Text = w.Note, FontSize = 11, Foreground = (System.Windows.Media.Brush)FindResource("Muted") });

            var btn = new Button { Content = I18n.T("str.srv.mod_remove"), Style = (Style)FindResource("Btn") };
            string pid = w.PlayerId;
            btn.Click += (_, _) =>
            {
                _apiHost.Access.RemoveFromWhitelist(pid);
                _apiHost.Logs.WriteAudit("HostUI", "whitelist_remove", pid);
                RenderWhitelist();
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(left);
            Grid.SetColumn(btn, 1);
            row.Children.Add(btn);

            ListWhitelistCards.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 6),
                Child = row,
            });
        }
    }

    private void RenderServerBackups()
    {
        ListServerBackupsCards.Children.Clear();
        IReadOnlyList<ServerBackupEntry> list = ServerBackupService.ListBackups(_apiHost.BaseDirectory);
        if (list.Count == 0)
        {
            ListServerBackupsCards.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.sec_backup_empty"),
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("Muted"),
            });
            return;
        }

        foreach (ServerBackupEntry b in list)
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = b.FileName, FontWeight = FontWeights.SemiBold, FontSize = 12 });
            string note = string.IsNullOrWhiteSpace(b.Note) ? "" : $" · {b.Note}";
            left.Children.Add(new TextBlock
            {
                Text = $"{b.CreatedLocal:g} · {b.SizeBytes / 1024.0:0.#} KB{note}",
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("Muted"),
            });

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var btnRes = new Button { Content = I18n.T("str.srv.sec_backup_restore"), Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 6, 0) };
            btnRes.Click += (_, _) =>
            {
                if (MessageBox.Show(this, I18n.F("str.srv.sec_backup_confirm_fmt", b.FileName), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                try
                {
                    ServerBackupService.RestoreBackup(b.FilePath, _apiHost.BaseDirectory, _configPath);
                    _config = ServerConfigStore.Load(_configPath);
                    _apiHost.UpdateConfig(_config);
                    _apiHost.Players.Load();
                    _apiHost.Moderation.Load();
                    _apiHost.Access.Load();
                    _apiHost.TellDamagedFiles();
                    _apiHost.Logs.WriteAudit("HostUI", "backup_restore", b.FileName);
                    PopulateFields();
                    RefreshSecurityViews();
                    RefreshPlayersList();
                    RefreshBansList();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            actions.Children.Add(btnRes);

            var btnDel = new Button { Content = I18n.T("str.srv.mod_remove"), Style = (Style)FindResource("Btn") };
            btnDel.Click += (_, _) =>
            {
                ServerBackupService.DeleteBackup(b.FilePath);
                RenderServerBackups();
            };
            actions.Children.Add(btnDel);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(left);
            Grid.SetColumn(actions, 1);
            row.Children.Add(actions);

            ListServerBackupsCards.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 6),
                Child = row,
            });
        }
    }

    private void OnSaveSecuritySettings(object sender, RoutedEventArgs e)
    {
        _config.EnableWhitelist = ChkEnableWhitelist.IsChecked == true;
        _config.EnableQueue = ChkEnableQueue.IsChecked == true;
        _config.RateLimitPerMinute = int.TryParse(TxtRateLimit.Text.Trim(), out int rl) ? Math.Clamp(rl, 0, 600) : 15;
        _config.AdminApiKey = TxtAdminApiKey.Text.Trim();
        _config.AutoBackupEnabled = ChkAutoBackup.IsChecked == true;
        _config.AutoBackupIntervalMinutes = int.TryParse(TxtBackupInterval.Text.Trim(), out int mins) ? Math.Clamp(mins, 5, 1440) : 60;
        _config.BackupRetentionCount = int.TryParse(TxtBackupRetention.Text.Trim(), out int keep) ? Math.Clamp(keep, 1, 100) : 14;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.Logs.WriteAudit("HostUI", "security_settings", "config", $"wl={_config.EnableWhitelist},queue={_config.EnableQueue}");
        RefreshSecurityViews();
    }

    private void OnGenerateApiKey(object sender, RoutedEventArgs e)
    {
        TxtAdminApiKey.Text = ServerConfigStore.GenerateApiKey();
        OnSaveSecuritySettings(sender, e);
    }

    private void OnCopyApiKey(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(TxtAdminApiKey.Text))
            TrySetClipboardText(TxtAdminApiKey.Text);
    }

    private void OnClearApiKey(object sender, RoutedEventArgs e)
    {
        TxtAdminApiKey.Clear();
        OnSaveSecuritySettings(sender, e);
    }

    private void OnAddWhitelist(object sender, RoutedEventArgs e)
    {
        string pid = TxtWlPlayerId.Text.Trim();
        if (string.IsNullOrWhiteSpace(pid)) return;
        _apiHost.Access.AddToWhitelist(pid, TxtWlNote.Text);
        _apiHost.Logs.WriteAudit("HostUI", "whitelist_add", pid, TxtWlNote.Text.Trim());
        TxtWlPlayerId.Clear();
        TxtWlNote.Clear();
        RenderWhitelist();
        TxtAuditLog.Text = _apiHost.Logs.ReadRecentAudit();
    }

    private void OnCreateServerBackup(object sender, RoutedEventArgs e)
    {
        try
        {
            ServerBackupEntry bk = ServerBackupService.CreateBackup(_apiHost.BaseDirectory, _configPath, "Manual UI", _config.BackupRetentionCount);
            _apiHost.Logs.WriteAudit("HostUI", "backup_create", bk.FileName);
            RefreshSecurityViews();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnOpenServerBackups(object sender, RoutedEventArgs e)
    {
        string dir = ServerBackupService.BackupsDir(_apiHost.BaseDirectory);
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }

    private void OnRefreshAudit(object sender, RoutedEventArgs e)
    {
        TxtAuditLog.Text = _apiHost.Logs.ReadRecentAudit();
        TxtAuditLog.ScrollToEnd();
    }

    private static void SelectComboTag(ComboBox box, string tag)
    {
        foreach (object item in box.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedItem = cbi;
                return;
            }
        }
        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }
}
