using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private HostReleaseInfo? _pendingHostUpdate;
    private CancellationTokenSource? _hostUpdateCts;
    private bool _hostUpdateBusy;
    private readonly DispatcherTimer _updateTimer = new() { Interval = UpdateNoticeLoop.Every };

    /// <summary>With the program open it only tells: installing would cut the game of whoever is playing.</summary>
    private void StartUpdateChecks()
    {
        _updateTimer.Tick += (_, _) => CheckIfEnabled();
        _updateTimer.Start();
        CheckIfEnabled();
    }

    private void CheckIfEnabled()
    {
        if (_config.AutoCheckUpdates)
            _ = CheckHostUpdateAsync(silent: true);
    }

    /// <summary>How the update made before opening ended, if there is something to tell.</summary>
    public void TellStartupUpdate(StartupUpdateResult? update, bool justUpdated)
    {
        if (justUpdated)
        {
            ShowToast(I18n.F("str.srv.update_done_fmt", ServerUpdater.CurrentTag));
            AppendLog($"[updater] running {ServerUpdater.CurrentTag} after an update.");
        }
        switch (update?.Outcome)
        {
            case StartupUpdateOutcome.Unreachable:
                ShowUnreachable(update.Detail);
                break;
            case StartupUpdateOutcome.Failed:
                string text = I18n.F("str.srv.update_failed_fmt", update.Tag, update.Detail, ServerUpdater.CurrentTag);
                SetUpdateStatus(text, "Err");
                ShowToast(text, isError: true);
                AppendLog($"[updater] {update.Tag} was not installed: {update.Detail}");
                break;
            case StartupUpdateOutcome.NotifyOnly:
                AppendLog($"[updater] {update.Tag} was not installed by itself: {update.Detail}.");
                break;
        }
    }

    private void ShowUnreachable(string reason)
    {
        string text = I18n.F("str.srv.update_unreachable_fmt", reason);
        SetUpdateStatus(text, "Warn");
        ShowToast(text, isError: true);
        AppendLog($"[updater] could not check for updates ({reason}).");
    }

    private void SetUpdateStatus(string text, string brush)
    {
        if (TxtHostUpdateStatus is null) return;
        TxtHostUpdateStatus.Text = text;
        TxtHostUpdateStatus.Foreground = (Brush)FindResource(brush);
        TxtHostUpdateStatus.Visibility = Visibility.Visible;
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
        await CheckHostUpdateAsync(silent: false);
    }

    private async Task CheckHostUpdateAsync(bool silent)
    {
        if (_hostUpdateBusy)
            return;

        _hostUpdateCts?.Cancel();
        _hostUpdateCts?.Dispose();
        var mine = _hostUpdateCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));

        if (!silent)
        {
            SetUpdateStatus(I18n.T("str.srv.update_checking"), "Muted");
            if (BtnCheckHostUpdateSettings is not null)
                BtnCheckHostUpdateSettings.IsEnabled = false;
        }

        try
        {
            HostUpdateCheck found = await ServerUpdater.CheckAsync(_config.MasterServerUrl, mine.Token);
            switch (found.State)
            {
                case UpdateCheckState.Available:
                    ShowAvailable(found.Release!, silent);
                    break;
                case UpdateCheckState.Unreachable:  // a notice that is already on screen stays
                    if (!silent) ShowUnreachable(found.Reason);
                    else AppendLog($"[updater] could not check for updates ({found.Reason}).");
                    break;
                default:
                    ShowUpToDate(silent);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // Another check took its place, or this one ran out of time.
            if (ReferenceEquals(mine, _hostUpdateCts) && !silent)
                ShowUnreachable(ServerUpdater.TimeoutReason);
        }
        finally
        {
            if (BtnCheckHostUpdateSettings is not null)
                BtnCheckHostUpdateSettings.IsEnabled = !_hostUpdateBusy;
        }
    }

    private void ShowAvailable(HostReleaseInfo release, bool silent)
    {
        bool known = _pendingHostUpdate?.Tag == release.Tag;
        _pendingHostUpdate = release;
        string text = I18n.F("str.srv.update_banner_fmt", release.Tag, ServerUpdater.CurrentTag);
        if (TxtHostUpdateBanner is not null) TxtHostUpdateBanner.Text = text;
        if (BorderHostUpdate is not null) BorderHostUpdate.Visibility = Visibility.Visible;
        if (BtnHeaderHostUpdate is not null)
        {
            BtnHeaderHostUpdate.Content = I18n.F("str.srv.update_pill_fmt", release.Tag);
            BtnHeaderHostUpdate.Visibility = Visibility.Visible;
        }
        SetUpdateStatus(text, "Warn");
        if (!known) AppendLog($"[updater] New host release available: {release.Tag}");
        if (!known || !silent) ShowToast(text);
    }

    private void ShowUpToDate(bool silent)
    {
        _pendingHostUpdate = null;
        if (BorderHostUpdate is not null) BorderHostUpdate.Visibility = Visibility.Collapsed;
        if (BtnHeaderHostUpdate is not null) BtnHeaderHostUpdate.Visibility = Visibility.Collapsed;
        if (silent) return;
        string text = I18n.F("str.srv.update_up_to_date_fmt", ServerUpdater.CurrentTag);
        SetUpdateStatus(text, "Ok");
        ShowToast(text);
    }

    private async void OnApplyHostUpdate(object sender, RoutedEventArgs e)
    {
        if (_pendingHostUpdate is null || _hostUpdateBusy)
            return;

        HostReleaseInfo release = _pendingHostUpdate;
        string confirmKey = _apiHost.IsRunning ? "str.srv.update_confirm_running_fmt" : "str.srv.update_avail_fmt";
        if (MessageBox.Show(this, I18n.F(confirmKey, release.Tag, ServerUpdater.CurrentTag),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _hostUpdateBusy = true;
        _hostUpdateCts?.Cancel();
        _hostUpdateCts?.Dispose();
        _hostUpdateCts = new CancellationTokenSource();

        if (BtnHostUpdateNow is not null) BtnHostUpdateNow.IsEnabled = false;
        if (BtnHeaderHostUpdate is not null) BtnHeaderHostUpdate.IsEnabled = false;
        if (BtnCheckHostUpdateSettings is not null) BtnCheckHostUpdateSettings.IsEnabled = false;
        if (BarHostUpdate is not null)
        {
            BarHostUpdate.Visibility = Visibility.Visible;
            BarHostUpdate.Value = 0;
        }

        var steps = new Progress<StartupUpdateStep>(step =>
        {
            if (BarHostUpdate is not null)
                BarHostUpdate.Value = step.Fraction;
        });
        AppendLog($"[updater] downloading {release.Tag}...");

        try
        {
            CancellationToken ct = _hostUpdateCts.Token;
            string updatedExe = await Task.Run(() => ServerUpdater.StartupFlow(_config.MasterServerUrl).InstallAsync(release, steps, ct));
            bool wasRunning = _apiHost.IsRunning;

            if (wasRunning)
            {
                try
                {
                    var ids = _apiHost.GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase);
                    _apiHost.Commands.Broadcast(ids, "announce", new Dictionary<string, string>
                    {
                        ["text"] = $"Server updating to {release.Tag} — restarting in a moment."
                    });
                }
                catch (Exception ex) { AppendLog($"[updater] the players were not told: {ex.Message}"); }

                _udpRelay.Stop();
                _externalRelay.Stop();
                _apiHost.Stop();
            }

            ServerConfigStore.Save(_config, _configPath);
            var forwardArgs = new List<string>();
            if (!string.IsNullOrWhiteSpace(_configPath)) { forwardArgs.Add("--config"); forwardArgs.Add(_configPath); }
            if (!string.IsNullOrWhiteSpace(_profileName)) { forwardArgs.Add("--profile"); forwardArgs.Add(_profileName); }
            if (wasRunning) forwardArgs.Add("--start-server");

            ServerUpdater.LaunchUpdatedProcess(updatedExe, Environment.ProcessId, forwardArgs);
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            AppendLog("[updater] host self-update cancelled.");
        }
        catch (Exception ex)
        {
            AppendLog($"[updater] self-update failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _hostUpdateBusy = false;
            if (BarHostUpdate is not null) BarHostUpdate.Visibility = Visibility.Collapsed;
            if (BtnHostUpdateNow is not null) BtnHostUpdateNow.IsEnabled = true;
            if (BtnHeaderHostUpdate is not null) BtnHeaderHostUpdate.IsEnabled = true;
            if (BtnCheckHostUpdateSettings is not null) BtnCheckHostUpdateSettings.IsEnabled = true;
        }
    }

    private void OnOpenHostReleaseNotes(object sender, RoutedEventArgs e)
    {
        string url = _pendingHostUpdate?.HtmlUrl ?? $"{ServerUpdater.RepoUrl}/releases";
        if (string.IsNullOrWhiteSpace(url))
            url = $"{ServerUpdater.RepoUrl}/releases";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLog($"[updater] open release notes failed: {ex.Message}");
        }
    }
}
