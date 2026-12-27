using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ScarlettServer.Services;

namespace ScarlettServer;

/// <summary>What is seen while the program updates itself before opening. The decisions are in <see cref="StartupUpdateFlow"/>.</summary>
public partial class StartupUpdateWindow : Window
{
    private readonly CancellationTokenSource _skip = new();
    private bool _finished;

    private StartupUpdateWindow()
    {
        InitializeComponent();
        TxtVersion.Text = ServerUpdater.CurrentTag;
        Draw(new StartupUpdateStep(StartupUpdateStage.Checking, "", 0));
    }

    /// <summary>Shows the window until the update ends, well or badly, and says how it ended.</summary>
    public static async Task<StartupUpdateResult> RunAsync(StartupUpdateFlow flow)
    {
        var window = new StartupUpdateWindow();
        window.Show();
        var steps = new Progress<StartupUpdateStep>(window.Draw);
        // Out of the thread of the window: changing the files takes a while and the bar would freeze.
        StartupUpdateResult result = await Task.Run(() => flow.RunAsync(steps, window._skip.Token));
        window._finished = true;
        window.Close();
        window._skip.Dispose();
        return result;
    }

    private void Draw(StartupUpdateStep step)
    {
        if (_finished) return;
        bool downloading = step.Stage == StartupUpdateStage.Downloading;
        TxtStatus.Text = step.Stage switch
        {
            StartupUpdateStage.Checking => I18n.T("str.srv.update_win_checking"),
            StartupUpdateStage.Downloading => I18n.F("str.srv.update_win_downloading_fmt", step.Tag),
            _ => I18n.F("str.srv.update_win_installing_fmt", step.Tag),
        };
        Bar.Value = step.Fraction;
        TxtPercent.Text = downloading ? $"{step.Fraction * 100:0} %" : "";
        Sweep.Visibility = downloading ? Visibility.Collapsed : Visibility.Visible;
        BtnSkip.IsEnabled = step.Stage != StartupUpdateStage.Installing && !_skip.IsCancellationRequested;
    }

    private void Skip()
    {
        if (_finished || !BtnSkip.IsEnabled) return;
        BtnSkip.IsEnabled = false;
        _skip.Cancel();
    }

    private void OnSkip(object sender, RoutedEventArgs e) => Skip();

    /// <summary>Alt+F4 opens the program too: whoever starts a server wants the server.</summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_finished) return;
        e.Cancel = true;
        Skip();
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
