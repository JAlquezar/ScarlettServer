using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private const int ServerTourVersion = 1;

    private sealed record ServerTourStep(
        string TitleKey,
        string BodyKey,
        Func<RadioButton?> TabSelector,
        Func<FrameworkElement?> TargetSelector);

    private IReadOnlyList<ServerTourStep>? _tourSteps;
    private int _tourIndex;
    private bool _tourActive;
    private bool _tourRestoreEssentials;

    private IReadOnlyList<ServerTourStep> GetTourSteps() =>
        _tourSteps ??=
        [
            new("str.srv.tour_step1_title", "str.srv.tour_step1_body", () => TabDashboard, () => BtnStartServer),
            new("str.srv.tour_step2_title", "str.srv.tour_step2_body", () => TabDashboard, () => TxtRailRoomCode),
            new("str.srv.tour_step3_title", "str.srv.tour_step3_body", () => TabAdmin, () => TabAdmin),
            new("str.srv.tour_step4_title", "str.srv.tour_step4_body", () => TabBots, () => TabBots),
            new("str.srv.tour_step5_title", "str.srv.tour_step5_body", () => TabWorld, () => TabWorld),
            new("str.srv.tour_step6_title", "str.srv.tour_step6_body", () => TabServerMods, () => TabServerMods),
            new("str.srv.tour_step7_title", "str.srv.tour_step7_body", () => TabDashboard, () => BtnEssentialsMode),
            new("str.srv.tour_step8_title", "str.srv.tour_step8_body", () => TabConfig, () => BtnReplayServerTour),
        ];

    private void OnReplayServerTour(object sender, RoutedEventArgs e) => StartServerTour();

    private void StartServerTour()
    {
        if (TourOverlay is null)
            return;

        _tourRestoreEssentials = _config.UiEssentialsMode;
        if (_tourRestoreEssentials)
        {
            // Temporarily show all tabs so every step can be highlighted clearly.
            if (TabBots is not null) TabBots.Visibility = Visibility.Visible;
            if (TabBans is not null) TabBans.Visibility = Visibility.Visible;
            if (TabSecurity is not null) TabSecurity.Visibility = Visibility.Visible;
        }

        _tourIndex = 0;
        _tourActive = true;
        TourOverlay.Visibility = Visibility.Visible;
        PreviewKeyDown -= OnTourPreviewKeyDown;
        PreviewKeyDown += OnTourPreviewKeyDown;
        ShowCurrentTourStep();
    }

    private void OnTourSkip(object sender, RoutedEventArgs e) => FinishServerTour();

    private void OnTourPrev(object sender, RoutedEventArgs e)
    {
        if (!_tourActive || _tourIndex <= 0)
            return;
        _tourIndex--;
        ShowCurrentTourStep();
    }

    private void OnTourNext(object sender, RoutedEventArgs e)
    {
        if (!_tourActive)
            return;

        IReadOnlyList<ServerTourStep> steps = GetTourSteps();
        if (_tourIndex + 1 >= steps.Count)
        {
            FinishServerTour();
            return;
        }

        _tourIndex++;
        ShowCurrentTourStep();
    }

    private void OnMainWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_tourActive)
            Dispatcher.BeginInvoke(PositionCurrentTourOverlay, DispatcherPriority.Loaded);
    }

    private void OnTourPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_tourActive)
            return;

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            FinishServerTour();
        }
        else if (e.Key is Key.Right or Key.Enter)
        {
            e.Handled = true;
            OnTourNext(sender, new RoutedEventArgs());
        }
        else if (e.Key == Key.Left)
        {
            e.Handled = true;
            OnTourPrev(sender, new RoutedEventArgs());
        }
    }

    private void RefreshServerTourLocalization()
    {
        if (_tourActive)
            ShowCurrentTourStep();
    }

    private void ShowCurrentTourStep()
    {
        IReadOnlyList<ServerTourStep> steps = GetTourSteps();
        _tourIndex = Math.Clamp(_tourIndex, 0, steps.Count - 1);
        ServerTourStep step = steps[_tourIndex];

        RadioButton? tab = step.TabSelector();
        if (tab is not null && tab.IsChecked != true)
            tab.IsChecked = true;

        if (TxtTourStepBadge is not null)
            TxtTourStepBadge.Text = I18n.F("str.srv.tour_step_fmt", _tourIndex + 1, steps.Count);
        if (TxtTourTitle is not null)
            TxtTourTitle.Text = I18n.T(step.TitleKey);
        if (TxtTourBody is not null)
            TxtTourBody.Text = I18n.T(step.BodyKey);
        if (BtnTourSkip is not null)
            BtnTourSkip.Content = I18n.T("str.srv.tour_skip");
        if (BtnTourPrev is not null)
        {
            BtnTourPrev.Content = I18n.T("str.srv.tour_prev");
            BtnTourPrev.Visibility = _tourIndex > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (BtnTourNext is not null)
            BtnTourNext.Content = I18n.T(_tourIndex + 1 >= steps.Count ? "str.srv.tour_finish" : "str.srv.tour_next");

        Dispatcher.BeginInvoke(PositionCurrentTourOverlay, DispatcherPriority.Loaded);
    }

    private void PositionCurrentTourOverlay()
    {
        if (!_tourActive || TourOverlay is null || TourBackdropPath is null || TourCard is null || TourSpotlightRing is null)
            return;

        double vw = TourOverlay.ActualWidth;
        double vh = TourOverlay.ActualHeight;
        if (vw < 40 || vh < 40)
            return;

        IReadOnlyList<ServerTourStep> steps = GetTourSteps();
        FrameworkElement? target = steps[_tourIndex].TargetSelector();

        TourCard.Measure(new Size(376, double.PositiveInfinity));
        double cardW = TourCard.DesiredSize.Width > 10 ? TourCard.DesiredSize.Width : 376;
        double cardH = TourCard.DesiredSize.Height > 10 ? TourCard.DesiredSize.Height : 200;

        Rect fullViewport = new(0, 0, vw, vh);
        Rect spotlight = Rect.Empty;

        if (target is not null && target.IsVisible && target.ActualWidth >= 2 && target.ActualHeight >= 2)
        {
            try
            {
                Point topLeft = target.TransformToAncestor(TourOverlay).Transform(new Point(0, 0));
                const double pad = 7;
                double left = Math.Max(4, topLeft.X - pad);
                double top = Math.Max(4, topLeft.Y - pad);
                double width = Math.Min(vw - left - 4, target.ActualWidth + pad * 2);
                double height = Math.Min(vh - top - 4, target.ActualHeight + pad * 2);
                if (width > 4 && height > 4)
                    spotlight = new Rect(left, top, width, height);
            }
            catch { spotlight = Rect.Empty; }
        }

        if (spotlight.IsEmpty)
        {
            TourBackdropPath.Data = new RectangleGeometry(fullViewport);
            TourSpotlightRing.Visibility = Visibility.Collapsed;
            Canvas.SetLeft(TourCard, Math.Max(16, (vw - cardW) / 2.0));
            Canvas.SetTop(TourCard, Math.Max(16, (vh - cardH) / 2.0));
            return;
        }

        var outer = new RectangleGeometry(fullViewport);
        var hole = new RectangleGeometry(spotlight, 10, 10);
        TourBackdropPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole);

        TourSpotlightRing.Visibility = Visibility.Visible;
        TourSpotlightRing.Width = spotlight.Width;
        TourSpotlightRing.Height = spotlight.Height;
        Canvas.SetLeft(TourSpotlightRing, spotlight.Left);
        Canvas.SetTop(TourSpotlightRing, spotlight.Top);

        (double cx, double cy) = ComputeTourCardOrigin(fullViewport, spotlight, new Size(cardW, cardH));
        Canvas.SetLeft(TourCard, cx);
        Canvas.SetTop(TourCard, cy);
    }

    private static (double X, double Y) ComputeTourCardOrigin(Rect viewport, Rect spotlight, Size card)
    {
        const double gap = 16;
        const double margin = 16;

        double x, y;
        if (spotlight.Right + gap + card.Width + margin <= viewport.Width)
        {
            x = spotlight.Right + gap;
            y = spotlight.Top;
        }
        else if (spotlight.Bottom + gap + card.Height + margin <= viewport.Height)
        {
            x = spotlight.Left;
            y = spotlight.Bottom + gap;
        }
        else if (spotlight.Top - gap - card.Height >= margin)
        {
            x = spotlight.Left;
            y = spotlight.Top - gap - card.Height;
        }
        else if (spotlight.Left - gap - card.Width >= margin)
        {
            x = spotlight.Left - gap - card.Width;
            y = spotlight.Top;
        }
        else
        {
            x = (viewport.Width - card.Width) / 2.0;
            y = (viewport.Height - card.Height) / 2.0;
        }

        x = Math.Clamp(x, margin, Math.Max(margin, viewport.Width - card.Width - margin));
        y = Math.Clamp(y, margin, Math.Max(margin, viewport.Height - card.Height - margin));
        return (x, y);
    }

    private void FinishServerTour()
    {
        _tourActive = false;
        PreviewKeyDown -= OnTourPreviewKeyDown;
        if (TourOverlay is not null)
            TourOverlay.Visibility = Visibility.Collapsed;

        if (_tourRestoreEssentials)
        {
            _tourRestoreEssentials = false;
            ApplyEssentialsModeLayout();
        }

        _config.OnboardingTourCompleted = true;
        _config.OnboardingTourVersion = ServerTourVersion;
        ServerConfigStore.Save(_config, _configPath);
    }
}
