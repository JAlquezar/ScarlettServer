using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void PopulateSyncFields()
    {
        if (CmbWorldWeather is null) return;
        _suppressUiEvents = true;
        foreach (ComboBoxItem item in CmbWorldWeather.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, _config.Weather, StringComparison.OrdinalIgnoreCase))
            {
                CmbWorldWeather.SelectedItem = item;
                break;
            }
        }
        TxtWorldHour.Text = _config.GameHour.ToString();
        TxtWorldMinute.Text = _config.GameMinute.ToString();
        TxtWorldTimeScale.Text = _config.TimeScale.ToString();
        if (CmbGameMode is not null)
        {
            foreach (ComboBoxItem item in CmbGameMode.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Tag as string, _config.GameMode, StringComparison.OrdinalIgnoreCase))
                {
                    CmbGameMode.SelectedItem = item;
                    break;
                }
            }
        }
        if (ChkFriendlyFire is not null) ChkFriendlyFire.IsChecked = _config.FriendlyFire;
        if (TxtScopeMeters is not null) TxtScopeMeters.Text = ((int)_config.ScopeRadiusMeters).ToString(CultureInfo.InvariantCulture);
        if (TxtTrafficDensity is not null) TxtTrafficDensity.Text = _config.TrafficDensity.ToString("0.0", CultureInfo.InvariantCulture);
        if (TxtPedDensity is not null) TxtPedDensity.Text = _config.PedDensity.ToString("0.0", CultureInfo.InvariantCulture);
        if (ChkRandomCops is not null) ChkRandomCops.IsChecked = _config.RandomCopsEnabled;
        if (ChkSharedAmbient is not null) ChkSharedAmbient.IsChecked = _config.SharedAmbientSync;
        if (ChkVoiceEnabled is not null) ChkVoiceEnabled.IsChecked = _config.VoiceEnabled;
        if (ChkRequireCreator is not null) ChkRequireCreator.IsChecked = _config.RequireInitialCharacterCreator;
        _suppressUiEvents = false;
        RefreshWorldSyncSummary();
    }

    private void RefreshWorldSyncSummary()
    {
        if (TxtWorldSyncSummary is null) return;
        WorldStateSnapshot snap = _apiHost.WorldSync.GetSnapshot();
        string scopeLabel = snap.ScopeRadiusMeters <= 0 ? "∞" : $"{snap.ScopeRadiusMeters:0}m";
        (int clusters, int _, int _) = _udpRelay.AreaHost.GetClusterStats();
        string ambSuffix = snap.SharedAmbient ? $"AreaHost:ON({clusters})" : "AreaHost:OFF";
        TxtWorldSyncSummary.Text = I18n.F(
            "str.srv.sync_summary_fmt",
            snap.Weather.ToUpperInvariant(),
            $"{snap.GameHour:00}:{snap.GameMinute:00}",
            snap.TimeScale,
            snap.Entities.Count) + $" · {snap.GameMode.ToUpperInvariant()} · FF:{(snap.FriendlyFire ? "ON" : "OFF")} · Scope:{scopeLabel} · Trf:{snap.TrafficDensity:0%} · Peds:{snap.PedDensity:0%} · Cops:{(snap.RandomCops ? "ON" : "OFF")} · {ambSuffix} · Voice:{(snap.VoiceEnabled ? "ON" : "OFF")}";
    }

    private void RefreshResourcesList()
    {
        if (ListResourcesCards is null) return;
        ListResourcesCards.Children.Clear();

        IReadOnlyList<ResourceInfo> list = _apiHost.Resources.GetAll();
        if (list.Count == 0)
        {
            ListResourcesCards.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.res_empty"),
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Muted"),
            });
            return;
        }

        foreach (ResourceInfo res in list)
        {
            var left = new StackPanel();
            string stateLabel = res.Running ? I18n.T("str.srv.res_running") : I18n.T("str.srv.res_stopped");
            left.Children.Add(new TextBlock
            {
                Text = $"{res.Name} v{res.Version} [{stateLabel}]",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Foreground = (Brush)FindResource(res.Running ? "Ok" : "Muted"),
            });
            string shaShort = string.IsNullOrEmpty(res.Sha256) ? "no-entry" : res.Sha256[..Math.Min(12, res.Sha256.Length)];
            left.Children.Add(new TextBlock
            {
                Text = $"{res.EntryFile} · {shaShort}… · {res.SizeBytes} B",
                FontSize = 11,
                Foreground = (Brush)FindResource("Muted"),
            });

            var btnToggle = new Button
            {
                Content = I18n.T(res.Running ? "str.srv.res_stop_btn" : "str.srv.res_start_btn"),
                Style = (Style)FindResource(res.Running ? "Btn" : "BtnAccent"),
                Padding = new Thickness(9, 3, 9, 3),
                VerticalAlignment = VerticalAlignment.Center,
            };
            string resId = res.Id;
            bool nextState = !res.Running;
            btnToggle.Click += (_, _) =>
            {
                _apiHost.Resources.SetRunning(resId, nextState);
                AppendLog($"[resources] {resId} -> {(nextState ? "started" : "stopped")}");
                RefreshResourcesList();
            };

            var dock = new DockPanel();
            DockPanel.SetDock(btnToggle, Dock.Right);
            dock.Children.Add(btnToggle);
            dock.Children.Add(left);

            ListResourcesCards.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"),
                BorderBrush = (Brush)FindResource("Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Child = dock,
            });
        }
    }

    private void OnApplyWorldState(object sender, RoutedEventArgs e)
    {
        string weather = (CmbWorldWeather.SelectedItem as ComboBoxItem)?.Tag as string ?? "clear";
        int hour = int.TryParse(TxtWorldHour.Text.Trim(), out int h) ? Math.Clamp(h, 0, 23) : 12;
        int minute = int.TryParse(TxtWorldMinute.Text.Trim(), out int m) ? Math.Clamp(m, 0, 59) : 0;
        int scale = int.TryParse(TxtWorldTimeScale.Text.Trim(), out int ts) ? Math.Clamp(ts, 0, 60) : 1;

        string mode = (CmbGameMode?.SelectedItem as ComboBoxItem)?.Tag as string ?? "freeroam";
        bool friendlyFire = ChkFriendlyFire?.IsChecked == true;
        double scopeMeters = double.TryParse(TxtScopeMeters?.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double sc) ? sc : 350.0;
        double trafficDens = double.TryParse(TxtTrafficDensity?.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double td) ? td : 1.0;
        double pedDens = double.TryParse(TxtPedDensity?.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double pd) ? pd : 1.0;
        bool randomCops = ChkRandomCops?.IsChecked != false;
        bool sharedAmbient = ChkSharedAmbient?.IsChecked != false;
        bool voiceEnabled = ChkVoiceEnabled?.IsChecked != false;
        bool requireCreator = ChkRequireCreator?.IsChecked != false;

        _config.Weather = weather;
        _config.GameHour = hour;
        _config.GameMinute = minute;
        _config.TimeScale = scale;
        _config.GameMode = mode;
        _config.FriendlyFire = friendlyFire;
        _config.ScopeRadiusMeters = scopeMeters <= 0 ? 0.0 : Math.Clamp(scopeMeters, 50.0, 5000.0);
        _config.TrafficDensity = Math.Clamp(double.IsFinite(trafficDens) ? trafficDens : 1.0, 0.0, 1.5);
        _config.PedDensity = Math.Clamp(double.IsFinite(pedDens) ? pedDens : 1.0, 0.0, 1.5);
        _config.RandomCopsEnabled = randomCops;
        _config.SharedAmbientSync = sharedAmbient;
        _config.VoiceEnabled = voiceEnabled;
        _config.RequireInitialCharacterCreator = requireCreator;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.WorldSync.SetEnvironment(weather, hour, minute, scale);
        _apiHost.WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        _apiHost.WorldSync.SetPopulation(_config.TrafficDensity, _config.PedDensity, _config.RandomCopsEnabled, _config.SharedAmbientSync);
        _apiHost.WorldSync.SetVoice(_config.VoiceEnabled, _config.VoiceProximityMeters);
        _apiHost.UdpRelay?.BroadcastRaw($"WORLD:{_apiHost.WorldSync.SerializeCompactState()}");

        RefreshWorldSyncSummary();
        AppendLog($"[world-sync] {weather} {hour:00}:{minute:00} (scale x{scale}, mode={_config.GameMode}, ff={_config.FriendlyFire}, scope={_config.ScopeRadiusMeters:0}m, trf={_config.TrafficDensity:0.00}, peds={_config.PedDensity:0.00}, cops={_config.RandomCopsEnabled}, sharedAmb={_config.SharedAmbientSync}, voice={_config.VoiceEnabled})");
    }

    private void OnToggleVoiceMute(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        bool isMuted = _udpRelay.IsVoiceMuted(rec.PlayerId);
        if (isMuted)
        {
            _udpRelay.UnmuteVoice(rec.PlayerId);
            _apiHost.Logs.WriteAudit("Host", "unmute_voice", rec.PlayerId, rec.Username);
            ShowToast(I18n.F("str.srv.toast_voice_unmuted_fmt", rec.Username));
        }
        else
        {
            _udpRelay.MuteVoice(rec.PlayerId);
            _apiHost.Logs.WriteAudit("Host", "mute_voice", rec.PlayerId, rec.Username);
            ShowToast(I18n.F("str.srv.toast_voice_muted_fmt", rec.Username));
        }
    }

    private void OnRulePresetFreeroam(object sender, RoutedEventArgs e) => ApplyRulePreset("freeroam", true, 350);
    private void OnRulePresetDeathmatch(object sender, RoutedEventArgs e) => ApplyRulePreset("deathmatch", true, 500);
    private void OnRulePresetRace(object sender, RoutedEventArgs e) => ApplyRulePreset("race", false, 800);
    private void OnPopPresetNormal(object sender, RoutedEventArgs e) => ApplyPopulationPreset(1.0, 1.0, true);
    private void OnPopPresetLow(object sender, RoutedEventArgs e) => ApplyPopulationPreset(0.4, 0.4, true);
    private void OnPopPresetZero(object sender, RoutedEventArgs e) => ApplyPopulationPreset(0.0, 0.0, false);

    private void ApplyPopulationPreset(double traffic, double peds, bool randomCops)
    {
        _config.TrafficDensity = Math.Clamp(traffic, 0.0, 1.5);
        _config.PedDensity = Math.Clamp(peds, 0.0, 1.5);
        _config.RandomCopsEnabled = randomCops;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.WorldSync.SetPopulation(_config.TrafficDensity, _config.PedDensity, _config.RandomCopsEnabled);
        _apiHost.UdpRelay?.BroadcastRaw($"WORLD:{_apiHost.WorldSync.SerializeCompactState()}");
        PopulateSyncFields();
        RefreshUiState();
        ShowToast(I18n.F("str.srv.toast_pop_preset_fmt", _config.TrafficDensity, _config.PedDensity));
    }

    private void ApplyRulePreset(string mode, bool friendlyFire, double scopeMeters)
    {
        _config.GameMode = mode;
        _config.FriendlyFire = friendlyFire;
        _config.ScopeRadiusMeters = scopeMeters;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.WorldSync.SetRules(mode, friendlyFire, scopeMeters);
        _apiHost.UdpRelay?.BroadcastRaw($"WORLD:{_apiHost.WorldSync.SerializeCompactState()}");
        PopulateSyncFields();
        RefreshUiState();
        ShowToast(I18n.F("str.srv.toast_rule_preset_fmt", mode.ToUpperInvariant()));
    }

    private void OnReloadResources(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<ResourceInfo> reloaded = _apiHost.Resources.ScanAndReload();
        RefreshResourcesList();
        AppendLog($"[resources] Hot-reloaded ({reloaded.Count}).");
    }

    private void OnCreateSampleResource(object sender, RoutedEventArgs e)
    {
        ResourceInfo sample = _apiHost.Resources.CreateSampleResource();
        RefreshResourcesList();
        AppendLog($"[resources] Created sample resource '{sample.Name}'.");
    }

    private void OnOpenResourcesDir(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_apiHost.Resources.DirectoryPath);
        Process.Start(new ProcessStartInfo(_apiHost.Resources.DirectoryPath) { UseShellExecute = true });
    }

    private void OnGenerateDeployScripts(object sender, RoutedEventArgs e)
    {
        string exePath = Process.GetCurrentProcess().MainModule?.FileName
            ?? Path.Combine(AppContext.BaseDirectory, "ScarlettServer.exe");
        string deployDir = DeploymentTools.WriteDeploymentScripts(
            ServerConfigStore.BaseDirectoryOf(_configPath),
            exePath,
            _configPath,
            _profileName);

        AppendLog($"[deploy] Watchdog + Windows Service scripts -> {deployDir}");
        Process.Start(new ProcessStartInfo(deployDir) { UseShellExecute = true });
    }

    private void OnOpenWebAdmin(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_config.AdminApiKey))
            MessageBox.Show(this, I18n.T("str.srv.web_admin_no_key"), Title, MessageBoxButton.OK, MessageBoxImage.Information);

        string url = $"http://localhost:{_config.InfoPort}/admin";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private async void OnCheckHostUpdate(object sender, RoutedEventArgs e)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            HostReleaseInfo? release = await ServerUpdater.CheckLatestAsync(cts.Token);
            if (release is null || !release.IsNewer)
            {
                MessageBox.Show(this, I18n.F("str.srv.update_up_to_date_fmt", ServerUpdater.CurrentTag),
                    Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(this, I18n.F("str.srv.update_avail_fmt", release.Tag, ServerUpdater.CurrentTag),
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                await ServerUpdater.DownloadVerifyAndRestartAsync(release, cts.Token);
                Close();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static bool TrySetClipboardText(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, false);
                return true;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Thread.Sleep(30);
            }
        }
        return false;
    }
}
