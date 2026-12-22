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
    private HostReleaseInfo? _pendingHostUpdate;
    private CancellationTokenSource? _hostUpdateCts;
    private bool _hostUpdateBusy;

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
        _hostUpdateCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _hostUpdateCts.Token;

        if (!silent && TxtHostUpdateStatus is not null)
        {
            TxtHostUpdateStatus.Text = I18n.T("str.srv.update_checking");
            TxtHostUpdateStatus.Foreground = (System.Windows.Media.Brush)FindResource("Muted");
            TxtHostUpdateStatus.Visibility = Visibility.Visible;
        }
        if (!silent && BtnCheckHostUpdateSettings is not null)
            BtnCheckHostUpdateSettings.IsEnabled = false;

        try
        {
            HostReleaseInfo? release = await ServerUpdater.CheckLatestAsync(_config.MasterServerUrl, ct);
            if (release is not null && release.IsNewer)
            {
                _pendingHostUpdate = release;
                if (TxtHostUpdateBanner is not null)
                    TxtHostUpdateBanner.Text = I18n.F("str.srv.update_banner_fmt", release.Tag, ServerUpdater.CurrentTag);
                if (BorderHostUpdate is not null)
                    BorderHostUpdate.Visibility = Visibility.Visible;
                if (BtnHeaderHostUpdate is not null)
                {
                    BtnHeaderHostUpdate.Content = I18n.F("str.srv.update_pill_fmt", release.Tag);
                    BtnHeaderHostUpdate.Visibility = Visibility.Visible;
                }
                if (TxtHostUpdateStatus is not null)
                {
                    TxtHostUpdateStatus.Text = I18n.F("str.srv.update_banner_fmt", release.Tag, ServerUpdater.CurrentTag);
                    TxtHostUpdateStatus.Foreground = (System.Windows.Media.Brush)FindResource("Warn");
                    TxtHostUpdateStatus.Visibility = Visibility.Visible;
                }
                AppendLog($"[updater] New host release available: {release.Tag}");
                if (!silent)
                    ShowToast(I18n.F("str.srv.update_pill_fmt", release.Tag));
            }
            else
            {
                _pendingHostUpdate = null;
                if (BorderHostUpdate is not null) BorderHostUpdate.Visibility = Visibility.Collapsed;
                if (BtnHeaderHostUpdate is not null) BtnHeaderHostUpdate.Visibility = Visibility.Collapsed;

                if (!silent)
                {
                    if (TxtHostUpdateStatus is not null)
                    {
                        TxtHostUpdateStatus.Text = I18n.F("str.srv.update_up_to_date_fmt", ServerUpdater.CurrentTag);
                        TxtHostUpdateStatus.Foreground = (System.Windows.Media.Brush)FindResource("Ok");
                        TxtHostUpdateStatus.Visibility = Visibility.Visible;
                    }
                    ShowToast(I18n.F("str.srv.update_up_to_date_fmt", ServerUpdater.CurrentTag));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled by newer check or closing window.
        }
        catch (Exception ex)
        {
            AppendLog($"[updater] check failed: {ex.Message}");
            if (!silent)
            {
                if (TxtHostUpdateStatus is not null)
                {
                    TxtHostUpdateStatus.Text = ex.Message;
                    TxtHostUpdateStatus.Foreground = (System.Windows.Media.Brush)FindResource("Err");
                    TxtHostUpdateStatus.Visibility = Visibility.Visible;
                }
                ShowToast(ex.Message, isError: true);
            }
        }
        finally
        {
            if (BtnCheckHostUpdateSettings is not null)
                BtnCheckHostUpdateSettings.IsEnabled = !_hostUpdateBusy;
        }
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

        var log = new Progress<string>(AppendLog);
        var progress = new Progress<double>(v =>
        {
            if (BarHostUpdate is not null)
                BarHostUpdate.Value = Math.Clamp(v, 0.0, 1.0);
        });

        try
        {
            string updatedExe = await ServerUpdater.DownloadAndApplyAsync(release, log, progress, _hostUpdateCts.Token);

            if (_apiHost.IsRunning)
            {
                try
                {
                    var ids = _apiHost.GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase);
                    _apiHost.Commands.Broadcast(ids, "announce", new Dictionary<string, string>
                    {
                        ["text"] = $"Server updating to {release.Tag} — restarting in a moment."
                    });
                }
                catch { /* best effort */ }

                _udpRelay.Stop();
                _externalRelay.Stop();
                _apiHost.Stop();
            }

            ServerConfigStore.Save(_config, _configPath);
            var forwardArgs = new List<string>();
            if (!string.IsNullOrWhiteSpace(_configPath)) { forwardArgs.Add("--config"); forwardArgs.Add(_configPath); }
            if (!string.IsNullOrWhiteSpace(_profileName)) { forwardArgs.Add("--profile"); forwardArgs.Add(_profileName); }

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
