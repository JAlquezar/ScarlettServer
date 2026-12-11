using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private string _activeLogFilter = "ALL";
    private long _lastPktCount;
    private DateTimeOffset _lastPktSampleUtc = DateTimeOffset.UtcNow;
    private double _smoothedPktRate;

    private void InitChromeHelpers()
    {
        Title = $"Scarlett Server Host {ServerUpdater.CurrentTag}";
        StateChanged += OnWindowStateChanged;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            if (ToastBanner is not null)
                ToastBanner.Visibility = Visibility.Collapsed;
        };
    }

    private void OnWinMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnWinMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnWinClose(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (BorderWindowFrame is null || BtnWinMax is null) return;
        bool maximized = WindowState == WindowState.Maximized;
        BorderWindowFrame.Padding = maximized ? new Thickness(7) : new Thickness(0);
        BtnWinMax.Content = maximized ? "\uE923" : "\uE922";
    }

    private void OnToggleQuickLanguage(object sender, RoutedEventArgs e)
    {
        string next = I18n.CurrentCode.Equals("es", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
        _config.Language = next;
        ServerConfigStore.Save(_config, _configPath);
        I18n.Apply(next, ExtraLocalesDir);
        PopulateLanguageSelector();
        ShowToast(I18n.T("str.srv.lang_reloaded"));
    }

    private void OnGoToConsole(object sender, RoutedEventArgs e)
    {
        if (TabConsole is not null)
            TabConsole.IsChecked = true;
    }

    private void OnRestartServer(object sender, RoutedEventArgs e)
    {
        if (!ReadAndSaveFields())
            return;

        _udpRelay.Stop();
        _externalRelay.Stop();
        _apiHost.Stop();
        AppendLog("[server] Restarting host...");
        OnStartServer(sender, e);
        ShowToast(I18n.T("str.srv.toast_restarted"));
    }

    public void ShowToast(string message, bool isError = false)
    {
        if (ToastBanner is null || TxtToastMsg is null || ToastDot is null) return;
        TxtToastMsg.Text = message;
        ToastDot.Fill = (Brush)FindResource(isError ? "Err" : "Ok");
        ToastBanner.BorderBrush = (Brush)FindResource(isError ? "Err" : "ScarletBorder");
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void UpdateOverviewTelemetry(bool apiUp, bool nativeUp, bool extUp)
    {
        string tag = ServerUpdater.CurrentTag;
        if (TxtTitleVersion is not null) TxtTitleVersion.Text = tag;
        if (TxtRailVersion is not null) TxtRailVersion.Text = tag;
        if (TxtHeaderLang is not null) TxtHeaderLang.Text = I18n.CurrentCode.ToUpperInvariant();
        if (TxtTitleStatus is not null)
        {
            TxtTitleStatus.Text = apiUp ? $"{_config.Visibility.ToUpperInvariant()} · :{_config.InfoPort}" : I18n.T("str.srv.gauge_off");
            TxtTitleStatus.Foreground = (Brush)FindResource(apiUp ? "Ok" : "Muted");
        }

        if (BtnRestartServer is not null) BtnRestartServer.IsEnabled = apiUp;
        if (TxtHeroServerName is not null) TxtHeroServerName.Text = _config.ServerName;
        if (TxtHeroMetaBadge is not null) TxtHeroMetaBadge.Text = $"{_config.Visibility.ToUpperInvariant()} · {_config.Region.ToUpperInvariant()}";
        if (TxtRailRoomCode is not null) TxtRailRoomCode.Text = $"ROOM: {_config.RoomCode}";
        if (TxtRailPorts is not null) TxtRailPorts.Text = $"HTTP :{_config.InfoPort} · UDP :{_config.RelayPort}";

        string host = string.IsNullOrWhiteSpace(_config.PublicHost) ? "127.0.0.1" : _config.PublicHost.Trim();
        if (TxtOverviewEndpoint is not null) TxtOverviewEndpoint.Text = $"{host}:{_config.InfoPort}";

        // Uptime & circular telemetry ring
        TimeSpan uptime = apiUp ? (DateTimeOffset.UtcNow - _apiHost.StartedAtUtc) : TimeSpan.Zero;
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        int online = _apiHost.PlayersOnline;
        int maxPlayers = Math.Max(1, _config.MaxPlayers);

        if (TxtGaugeState is not null)
        {
            TxtGaugeState.Text = apiUp ? I18n.T("str.srv.gauge_live") : I18n.T("str.srv.gauge_off");
            TxtGaugeState.Foreground = (Brush)FindResource(apiUp ? "Ok" : "Muted");
        }
        if (TxtGaugeUptime is not null)
            TxtGaugeUptime.Text = apiUp ? uptime.ToString(@"hh\:mm\:ss") : "00:00:00";

        double gaugeFraction = apiUp ? Math.Clamp(Math.Max(0.22, (double)online / maxPlayers), 0.22, 0.999) : 0.0;
        UpdateGaugeRing(gaugeFraction, apiUp);

        // KPI tiles
        if (TxtTilePlayers is not null) TxtTilePlayers.Text = $"{online} / {_config.MaxPlayers}";
        if (TxtTilePlayersSub is not null)
            TxtTilePlayersSub.Text = I18n.F("str.srv.kpi_players_sub_fmt", _apiHost.Players.Count, _apiHost.Gate.QueueCount);

        WorldStateSnapshot snap = _apiHost.WorldSync.GetSnapshot();
        string clock = $"{snap.GameHour:00}:{snap.GameMinute:00}";
        if (TxtTileWorld is not null) TxtTileWorld.Text = $"{snap.Weather.ToUpperInvariant()} · {clock}";
        if (TxtTileWorldSub is not null)
        {
            string scopeTxt = snap.ScopeRadiusMeters <= 0 ? "∞" : $"{snap.ScopeRadiusMeters:0}m";
            TxtTileWorldSub.Text = $"{snap.GameMode.ToUpperInvariant()} · FF {(snap.FriendlyFire ? "ON" : "OFF")} · {scopeTxt}";
        }
        if (TxtOverviewWorldPill is not null)
            TxtOverviewWorldPill.Text = $"{snap.Weather.ToUpperInvariant()} {clock}";

        DateTimeOffset now = DateTimeOffset.UtcNow;
        long pkts = _apiHost.UdpRelay?.PacketsForwarded ?? 0;
        double dt = Math.Max(0.25, (now - _lastPktSampleUtc).TotalSeconds);
        if (dt >= 0.8)
        {
            long delta = Math.Max(0, pkts - _lastPktCount);
            _smoothedPktRate = delta / dt;
            _lastPktCount = pkts;
            _lastPktSampleUtc = now;
        }
        if (TxtTileRelay is not null)
            TxtTileRelay.Text = nativeUp ? $"UDP :{_config.RelayPort}" : (extUp ? $"EXT :{_config.RelayPort}" : I18n.T("str.srv.gauge_off"));
        if (TxtTileRelaySub is not null)
            TxtTileRelaySub.Text = nativeUp
                ? I18n.F("str.srv.kpi_relay_sub_fmt", _udpRelay.ActivePeers, $"{_smoothedPktRate:0.#}")
                : I18n.T("str.srv.stat_udp_off");

        int bansCount = _apiHost.Moderation.ActiveCount;
        int modsCount = _config.RequiredMods.Count;
        if (TxtTileSecurity is not null)
            TxtTileSecurity.Text = I18n.F("str.srv.kpi_mods_fmt", modsCount);
        if (TxtTileSecuritySub is not null)
            TxtTileSecuritySub.Text = I18n.F("str.srv.kpi_guard_sub_fmt", bansCount, _config.EnableWhitelist ? "ON" : "OFF");

        // Rail badges
        UpdateRailBadge(BadgePlayersWrap, BadgePlayersCount, online);
        UpdateRailBadge(BadgeModsWrap, BadgeModsCount, modsCount);
        UpdateRailBadge(BadgeBansWrap, BadgeBansCount, bansCount);

        // Quick 3D bot chip on Overview
        bool botOn = _apiHost.Bot.IsRunning;
        if (DotOverviewBot is not null) DotOverviewBot.Fill = (Brush)FindResource(botOn ? "Ok" : "Muted");
        if (TxtOverviewBot is not null)
        {
            TxtOverviewBot.Text = botOn
                ? $"Bot: {_apiHost.Bot.BotName} ({_apiHost.Bot.PacketsSent} pkts)"
                : I18n.T("str.srv.bot_off_short");
        }
        if (BtnOverviewBot is not null)
            BtnOverviewBot.Content = I18n.T(botOn ? "str.srv.bot_stop_btn" : "str.srv.bot_start_btn");

        RefreshRecentEvents();
    }

    private static void UpdateRailBadge(Border? wrap, TextBlock? text, int count)
    {
        if (wrap is null || text is null) return;
        text.Text = count.ToString();
        wrap.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateGaugeRing(double fraction, bool isLive)
    {
        if (GaugeArcPath is null) return;
        GaugeArcPath.Stroke = (Brush)FindResource(isLive ? "Ok" : "Dim");
        if (fraction <= 0.001)
        {
            GaugeArcPath.Data = null;
            return;
        }

        const double cx = 74.0;
        const double cy = 74.0;
        const double r = 67.5;
        double clamped = Math.Clamp(fraction, 0.01, 0.9995);
        double endAngleRad = (clamped * 360.0 - 90.0) * Math.PI / 180.0;

        var startPt = new Point(cx, cy - r);
        var endPt = new Point(cx + r * Math.Cos(endAngleRad), cy + r * Math.Sin(endAngleRad));
        bool largeArc = clamped > 0.5;

        var fig = new PathFigure { StartPoint = startPt, IsClosed = false, IsFilled = false };
        fig.Segments.Add(new ArcSegment(endPt, new Size(r, r), 0, largeArc, SweepDirection.Clockwise, true));
        var geom = new PathGeometry();
        geom.Figures.Add(fig);
        GaugeArcPath.Data = geom;
    }

    private void RefreshRecentEvents()
    {
        if (ListRecentEvents is null) return;
        ListRecentEvents.Children.Clear();
        IReadOnlyList<LogEntry> entries = _apiHost.Logs.GetRecentEntries(8);
        if (entries.Count == 0)
        {
            ListRecentEvents.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.recent_empty"),
                FontSize = 12,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 6, 0, 0),
            });
            return;
        }

        foreach (LogEntry e in entries)
        {
            string brushKey = e.Level switch
            {
                "ERROR" => "Err",
                "WARN" => "Warn",
                "ADMIN" => "Scarlet",
                _ => "Muted",
            };

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var timeTb = new TextBlock
            {
                Text = $"{e.Timestamp:HH:mm:ss}",
                FontFamily = new FontFamily("Cascadia Code, Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Dim"),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(timeTb, Dock.Left);
            row.Children.Add(timeTb);

            var lvlTb = new TextBlock
            {
                Text = e.Level,
                FontFamily = new FontFamily("Bahnschrift, Segoe UI"),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Width = 44,
                Foreground = (Brush)FindResource(brushKey),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(lvlTb, Dock.Left);
            row.Children.Add(lvlTb);

            row.Children.Add(new TextBlock
            {
                Text = e.Message,
                FontFamily = new FontFamily("Cascadia Code, Consolas"),
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Text"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            ListRecentEvents.Children.Add(row);
        }
    }
}
