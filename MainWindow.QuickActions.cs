using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private readonly Dictionary<string, DateTimeOffset> _quickDebounceUtc = new(StringComparer.Ordinal);

    private bool CanDispatchQuickAction(string key)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (_quickDebounceUtc.TryGetValue(key, out DateTimeOffset last)
            && (now - last).TotalMilliseconds < 350)
        {
            return false;
        }
        _quickDebounceUtc[key] = now;
        return true;
    }
    private void PopulateVehicleSpawnerCombo()
    {
        if (CmbSpawnVehicle is null) return;
        _suppressUiEvents = true;
        CmbSpawnVehicle.Items.Clear();
        CmbSpawnVehicle.Items.Add(new ComboBoxItem { Content = I18n.T("str.srv.spawn_pick_veh"), Tag = "" });
        foreach ((string id, string label) in WorldCatalogService.VerifiedVehicles)
        {
            CmbSpawnVehicle.Items.Add(new ComboBoxItem
            {
                Content = $"{label} ({id})",
                Tag = id,
            });
        }
        CmbSpawnVehicle.SelectedIndex = 0;
        _suppressUiEvents = false;
    }

    private void OnSpawnVehicleSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbSpawnVehicle?.SelectedItem is not ComboBoxItem item) return;
        if (item.Tag is string id && !string.IsNullOrWhiteSpace(id))
            TxtSpawnEntity.Text = id;
    }

    private void OnQuickHeal(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("heal")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "heal");
    }

    private void OnQuickGodOn(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("god_on")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "godmode", new Dictionary<string, string> { ["enabled"] = "true" });
    }

    private void OnQuickGodOff(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("god_off")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "godmode", new Dictionary<string, string> { ["enabled"] = "false" });
    }

    private void OnQuickRepairVehicle(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("repair_veh")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "repair_vehicle");
    }

    private void OnQuickInfiniteAmmo(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("inf_ammo")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "give_item", new Dictionary<string, string>
        {
            ["itemId"] = "infinite_ammo",
            ["name"] = "infinite_ammo",
            ["quantity"] = "1",
        });
    }

    private void OnQuickWanted0(object sender, RoutedEventArgs e) => SendQuickWanted(0);
    private void OnQuickWanted3(object sender, RoutedEventArgs e) => SendQuickWanted(3);
    private void OnQuickWanted5(object sender, RoutedEventArgs e) => SendQuickWanted(5);

    private void SendQuickWanted(int level)
    {
        if (!CanDispatchQuickAction($"wanted_{level}")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "wanted", new Dictionary<string, string>
        {
            ["level"] = level.ToString(CultureInfo.InvariantCulture),
        });
    }

    private void OnQuickNeverWantedOn(object sender, RoutedEventArgs e) => SendNeverWanted(true);
    private void OnQuickNeverWantedOff(object sender, RoutedEventArgs e) => SendNeverWanted(false);

    private void SendNeverWanted(bool enabled)
    {
        if (!CanDispatchQuickAction($"never_wanted_{enabled}")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "never_wanted", new Dictionary<string, string>
        {
            ["enabled"] = enabled ? "true" : "false",
        });
    }

    private void OnQuickClearVehicles(object sender, RoutedEventArgs e)
    {
        if (!CanDispatchQuickAction("clear_vehicles")) return;
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "clear_vehicles");
    }

    private readonly List<string> _cmdHistory = [];
    private int _cmdHistoryIndex = -1;

    private void OnHostChatKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendChatFromBox(TxtHostChat);
            return;
        }
        if (e.Key == Key.Up && _cmdHistory.Count > 0)
        {
            e.Handled = true;
            _cmdHistoryIndex = _cmdHistoryIndex < 0 ? _cmdHistory.Count - 1 : Math.Max(0, _cmdHistoryIndex - 1);
            TxtHostChat.Text = _cmdHistory[_cmdHistoryIndex];
            TxtHostChat.CaretIndex = TxtHostChat.Text.Length;
        }
        else if (e.Key == Key.Down && _cmdHistory.Count > 0)
        {
            e.Handled = true;
            if (_cmdHistoryIndex < 0 || _cmdHistoryIndex >= _cmdHistory.Count - 1)
            {
                _cmdHistoryIndex = -1;
                TxtHostChat.Clear();
            }
            else
            {
                _cmdHistoryIndex++;
                TxtHostChat.Text = _cmdHistory[_cmdHistoryIndex];
                TxtHostChat.CaretIndex = TxtHostChat.Text.Length;
            }
        }
    }

    private void OnSendHostChat(object sender, RoutedEventArgs e) => SendChatFromBox(TxtHostChat);

    private void SendChatFromBox(TextBox? box)
    {
        if (box is null) return;
        string text = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        _cmdHistory.Add(text);
        if (_cmdHistory.Count > 40) _cmdHistory.RemoveAt(0);
        _cmdHistoryIndex = -1;
        box.Clear();

        if (ConsoleCommandProcessor.TryExecute(text, _apiHost, _config, _configPath, () =>
        {
            PopulateSyncFields();
            RefreshBotsView();
            RefreshPlayersList();
            RefreshUiState();
            RebuildConsoleText();
        }))
        {
            return;
        }

        _apiHost.SendHostChat("[Server]", text);
    }

    private void OnPullLiveCoords(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;

        WorldStateSnapshot snap = _apiHost.WorldSync.GetSnapshot();
        EntitySyncState? live = snap.Entities.FirstOrDefault(
            ent => ent.PlayerId.Equals(rec.PlayerId, StringComparison.OrdinalIgnoreCase));
        if (live is null)
        {
            MessageBox.Show(this, I18n.T("str.srv.no_live_coords"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        TxtEditPosX.Text = live.X.ToString("0.##", CultureInfo.InvariantCulture);
        TxtEditPosY.Text = live.Y.ToString("0.##", CultureInfo.InvariantCulture);
        TxtEditPosZ.Text = live.Z.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void OnWorldPresetNoon(object sender, RoutedEventArgs e) => ApplyWorldPreset("clear", 12, 0, 1);
    private void OnWorldPresetSunset(object sender, RoutedEventArgs e) => ApplyWorldPreset("sunset", 19, 30, 1);
    private void OnWorldPresetMidnight(object sender, RoutedEventArgs e) => ApplyWorldPreset("clouds", 0, 0, 1);
    private void OnWorldPresetStorm(object sender, RoutedEventArgs e) => ApplyWorldPreset("thunder", 16, 0, 1);

    private void ApplyWorldPreset(string weather, int hour, int minute, int timeScale)
    {
        _config.Weather = weather;
        _config.GameHour = hour;
        _config.GameMinute = minute;
        _config.TimeScale = timeScale;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.WorldSync.SetEnvironment(weather, hour, minute, timeScale);
        PopulateSyncFields();
        AppendLog($"[world-sync] Preset -> {weather} {hour:00}:{minute:00}");
    }

    private async void OnExportServerLogsZip(object sender, RoutedEventArgs e)
    {
        if (BtnQuickExportLogs is not null) BtnQuickExportLogs.IsEnabled = false;
        if (BtnConsoleExportLogs is not null) BtnConsoleExportLogs.IsEnabled = false;
        try
        {
            string baseDir = ServerConfigStore.BaseDirectoryOf(_configPath);
            string liveConsole = _apiHost.Logs.GetFilteredText("ALL");
            ServerLogExportResult res = await Task.Run(() =>
                ServerLogExporter.ExportServerLogsZip(baseDir, _config, liveConsole));

            if (res.Ok)
            {
                AppendLog(I18n.F("str.srv.export_logs_ok_fmt", res.FileCount, res.ZipPath));
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        "explorer.exe", $"/select,\"{res.ZipPath}\"")
                    { UseShellExecute = true });
                }
                catch { }
            }
            else
            {
                string err = I18n.F("str.srv.export_logs_failed_fmt", res.Message);
                AppendLog(err);
                MessageBox.Show(this, err, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        finally
        {
            if (BtnQuickExportLogs is not null) BtnQuickExportLogs.IsEnabled = true;
            if (BtnConsoleExportLogs is not null) BtnConsoleExportLogs.IsEnabled = true;
        }
    }
}
