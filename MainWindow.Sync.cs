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
        _suppressUiEvents = false;
        RefreshWorldSyncSummary();
    }

    private void RefreshWorldSyncSummary()
    {
        if (TxtWorldSyncSummary is null) return;
        WorldStateSnapshot snap = _apiHost.WorldSync.GetSnapshot();
        string scopeLabel = snap.ScopeRadiusMeters <= 0 ? "∞" : $"{snap.ScopeRadiusMeters:0}m";
        TxtWorldSyncSummary.Text = I18n.F(
            "str.srv.sync_summary_fmt",
            snap.Weather.ToUpperInvariant(),
            $"{snap.GameHour:00}:{snap.GameMinute:00}",
            snap.TimeScale,
            snap.Entities.Count) + $" · {snap.GameMode.ToUpperInvariant()} · FF:{(snap.FriendlyFire ? "ON" : "OFF")} · Scope:{scopeLabel}";

        if (BtnToggleBot is not null && TxtBotStatus is not null)
        {
            bool running = _apiHost.Bot.IsRunning;
            BtnToggleBot.Content = I18n.T(running ? "str.srv.bot_stop_btn" : "str.srv.bot_start_btn");
            TxtBotStatus.Text = running
                ? I18n.F(
                    "str.srv.bot_running_fmt",
                    _apiHost.Bot.BotName,
                    string.IsNullOrWhiteSpace(_apiHost.Bot.FollowingPlayerId) ? "origin" : _apiHost.Bot.FollowingPlayerId,
                    _apiHost.Bot.PacketsSent)
                : I18n.T("str.srv.bot_idle");
        }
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

        _config.Weather = weather;
        _config.GameHour = hour;
        _config.GameMinute = minute;
        _config.TimeScale = scale;
        _config.GameMode = mode;
        _config.FriendlyFire = friendlyFire;
        _config.ScopeRadiusMeters = scopeMeters <= 0 ? 0.0 : Math.Clamp(scopeMeters, 50.0, 5000.0);
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        _apiHost.WorldSync.SetEnvironment(weather, hour, minute, scale);
        _apiHost.WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        _apiHost.UdpRelay?.BroadcastRaw($"WORLD:{_apiHost.WorldSync.SerializeCompactState()}");

        RefreshWorldSyncSummary();
        AppendLog($"[world-sync] {weather} {hour:00}:{minute:00} (scale x{scale}, mode={_config.GameMode}, ff={_config.FriendlyFire}, scope={_config.ScopeRadiusMeters:0}m)");
    }

    private void OnToggleTestBot(object sender, RoutedEventArgs e)
    {
        if (_apiHost.Bot.IsRunning)
        {
            _apiHost.Bot.Stop(_apiHost);
        }
        else
        {
            if (!_apiHost.IsRunning)
            {
                MessageBox.Show(this, I18n.T("str.srv.bot_need_server"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string botName = TxtBotName?.Text.Trim() ?? "ScarlettBot";
            double radius = double.TryParse(
                TxtBotRadius?.Text.Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double r)
                ? r
                : 3.8;
            string spdStr = (CmbBotSpeed?.SelectedItem as ComboBoxItem)?.Tag as string ?? "0.022";
            double angularStep = double.TryParse(
                spdStr,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double s)
                ? s
                : 0.022;
            _apiHost.Bot.Start(_apiHost, _config, botName, radius, angularStep);
        }
        RefreshWorldSyncSummary();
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
