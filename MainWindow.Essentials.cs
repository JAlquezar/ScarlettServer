using System.Windows;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void OnToggleEssentialsMode(object sender, RoutedEventArgs e)
    {
        _config.UiEssentialsMode = !_config.UiEssentialsMode;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        ApplyEssentialsModeLayout();
        ShowToast(I18n.T(_config.UiEssentialsMode ? "str.srv.essentials_on_toast" : "str.srv.essentials_off_toast"));
    }

    private void ApplyEssentialsModeLayout()
    {
        bool essentials = _config.UiEssentialsMode;
        Visibility advancedVis = essentials ? Visibility.Collapsed : Visibility.Visible;

        if (TabBots is not null) TabBots.Visibility = advancedVis;
        if (TabBans is not null) TabBans.Visibility = advancedVis;
        if (TabSecurity is not null) TabSecurity.Visibility = advancedVis;

        if (essentials && ((TabBots?.IsChecked == true) || (TabBans?.IsChecked == true) || (TabSecurity?.IsChecked == true)))
        {
            if (TabDashboard is not null) TabDashboard.IsChecked = true;
        }

        if (TxtEssentialsMode is not null)
            TxtEssentialsMode.Text = I18n.T(essentials ? "str.srv.mode_essentials" : "str.srv.mode_full");
    }
}
