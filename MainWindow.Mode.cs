using System.Windows;
using System.Windows.Threading;

namespace ScarlettServer;

/// <summary>Free or roleplay: asked once, to a server that is new. After that it is the "Game mode" of the World page, or /mode.</summary>
public partial class MainWindow
{
    private void AskMode()
    {
        ModeOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => BtnModeFree.Focus(), DispatcherPriority.ApplicationIdle);
    }

    private void OnChooseFree(object sender, RoutedEventArgs e) => ChooseMode("freeroam");
    private void OnChooseRoleplay(object sender, RoutedEventArgs e) => ChooseMode("roleplay");

    private void ChooseMode(string mode)
    {
        (_config.GameMode, _config.ModeChosen) = (mode, true);
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        FollowMode();
        PopulateSyncFields();
        RefreshUiState();
        ModeOverlay.Visibility = Visibility.Collapsed;
        StartTourIfNew();
    }

    private void ChooseModule(string id, bool on)
    {
        _apiHost.SetBaseResource(id, on, change =>
        {
            change();
            ServerConfigStore.Save(_config, _configPath);
            _apiHost.UpdateConfig(_config);
        });
        PopulateSyncFields();
        RefreshUiState();
    }

    private void FollowMode()
    {
        _apiHost.FollowGameMode();
        PageResources.Refresh();
    }

    private void StartTourIfNew()
    {
        if (!_forceTour && _config.OnboardingTourCompleted && _config.OnboardingTourVersion >= ServerTourVersion) return;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(320);
            if (IsLoaded) StartServerTour();
        }, DispatcherPriority.ApplicationIdle);
    }
}
