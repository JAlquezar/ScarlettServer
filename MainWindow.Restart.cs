using System.IO;
using System.Windows;
using ScarlettServer.Services;
using ScarlettServer.Services.Restart;

namespace ScarlettServer;

/// <summary>Opening and closing the server from the panel, and the restart that does both with a warning to the players.</summary>
public partial class MainWindow
{
    private bool _restarting;

    private void OpenServer()
    {
        _apiHost.Start(_config);
        if (_config.TransportMode == "external-relay" && !string.IsNullOrWhiteSpace(_config.RelayExePath) && File.Exists(_config.RelayExePath))
            _externalRelay.Start(_config.RelayExePath, _config.RelayPort);
        else
            _udpRelay.Start(_config.RelayPort, _apiHost.WorldSync, _apiHost.BaseDirectory);
    }

    private void CloseServer()
    {
        _udpRelay.Stop();
        _externalRelay.Stop();
        _apiHost.Stop();
    }

    private async void OnRestartServer(object sender, RoutedEventArgs e)
    {
        if (_restarting || !ReadAndSaveFields()) return;
        BtnRestartServer.IsEnabled = false;
        await _apiHost.SayRestartNowAsync();
        await RestartServerAsync();
    }

    /// <summary>It may be four in the morning: nothing here waits for somebody to press a button.</summary>
    private async Task RestartServerAsync()
    {
        if (_restarting || !_apiHost.IsRunning) return;
        _restarting = true;
        try
        {
            AppendLog("[server] Restarting...");
            bool open = await RestartSteps.RunAsync(CloseServer, OpenServer, AppendLog, TimeSpan.FromSeconds(3));
            ShowToast(I18n.T(open ? "str.srv.toast_restarted" : "str.srv.restart_failed"), isError: !open);
        }
        finally
        {
            _restarting = false;
            RefreshUiState();
        }
    }
}
