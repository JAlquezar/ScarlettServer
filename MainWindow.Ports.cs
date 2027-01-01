using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ScarlettServer.Services;
using ScarlettServer.Services.Ports;

namespace ScarlettServer;

/// <summary>Whether people from the Internet can enter, in the words of /ports.</summary>
public partial class MainWindow
{
    private bool _routerAsked;

    private string InviteShown => _apiHost.InviteText is { Length: > 0 } code ? code : "-";

    private void ShowPorts(bool apiUp)
    {
        if (PortsVerdict is null) return;
        PortsVerdict.Visibility = apiUp ? Visibility.Visible : Visibility.Collapsed;
        if (!apiUp) return;
        PortVerdict verdict = _apiHost.PortVerdict;
        TxtPortsTitle.Text = verdict.Title;
        TxtPortsTitle.Foreground = (Brush)FindResource(verdict.IsGood ? "Ok" : verdict.IsBad ? "Warn" : "Muted");
        TxtPortsAdvice.Text = _apiHost.PortAdvice;
        TxtPortsAdvice.Visibility = verdict.IsGood ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnCheckPortsViaBackend(object sender, RoutedEventArgs e)
    {
        if (!_apiHost.IsRunning)
        {
            ShowToast(I18n.T("str.ports.stopped"), isError: true);
            return;
        }
        ShowToast(I18n.T("str.ports.asking"));
        try
        {
            PortVerdict verdict = await _apiHost.CheckPortsAsync(CancellationToken.None);
            ShowToast(verdict.Title, isError: verdict.IsBad);
            ShowPorts(_apiHost.IsRunning);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or UriFormatException or InvalidOperationException)
        {
            ShowToast(I18n.F("str.ports.nohub", ex.Message), isError: true);
        }
    }

    /// <summary>The window goes away at once, and the program stays the moment that the router needs to close the ports.</summary>
    private bool WaitsForTheRouter(CancelEventArgs e)
    {
        if (_routerAsked) return false;
        _routerAsked = true;
        if (_apiHost.Ports.StopAsync().IsCompleted) return false;
        e.Cancel = true;
        Hide();
        _ = CloseAfterTheRouterAsync();
        return true;
    }

    private async Task CloseAfterTheRouterAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.Background);
        await _apiHost.Ports.CloseAsync();
        Close();
    }
}
