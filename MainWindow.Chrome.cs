using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private const int SparklineCapacity = 36;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private readonly Queue<double> _pktRateHistory = new();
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
        _toastTimer.Interval = TimeSpan.FromSeconds(isError ? 9 : 3.5);  // an error takes longer to read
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
        if (TxtHeroMasterBadge is not null && BorderHeroMasterBadge is not null)
        {
            bool isPub = string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase);
            if (!isPub)
            {
                TxtHeroMasterBadge.Text = I18n.T("str.srv.master_private");
                TxtHeroMasterBadge.Foreground = (Brush)FindResource("Muted");
                BorderHeroMasterBadge.BorderBrush = (Brush)FindResource("Stroke");
            }
            else if (!apiUp)
            {
                TxtHeroMasterBadge.Text = I18n.T("str.srv.master_offline");
                TxtHeroMasterBadge.Foreground = (Brush)FindResource("Muted");
                BorderHeroMasterBadge.BorderBrush = (Brush)FindResource("Stroke");
            }
            else if (_apiHost.MasterHeartbeatOk)
            {
                TxtHeroMasterBadge.Text = I18n.T(_apiHost.MasterHeartbeatVerified ? "str.srv.master_verified" : "str.srv.master_listed");
                TxtHeroMasterBadge.Foreground = (Brush)FindResource(_apiHost.MasterHeartbeatVerified ? "Ok" : "Warn");
                BorderHeroMasterBadge.BorderBrush = (Brush)FindResource(_apiHost.MasterHeartbeatVerified ? "Ok" : "Warn");
            }
            else
            {
                TxtHeroMasterBadge.Text = I18n.T("str.srv.master_pending");
                TxtHeroMasterBadge.Foreground = (Brush)FindResource("Warn");
                BorderHeroMasterBadge.BorderBrush = (Brush)FindResource("Warn");
            }
        }
        if (TxtRailRoomCode is not null) TxtRailRoomCode.Text = $"ROOM: {_config.RoomCode}";
        if (TxtRailPorts is not null) TxtRailPorts.Text = $"HTTP :{_config.InfoPort} · UDP :{_config.RelayPort}";

        string host = string.IsNullOrWhiteSpace(_config.PublicHost) ? "127.0.0.1" : _config.PublicHost.Trim();
        if (TxtOverviewEndpoint is not null) TxtOverviewEndpoint.Text = $"{host}:{_config.InfoPort}";

        // 100% green LIVE gauge ring + real-time uptime
        TimeSpan uptime = apiUp ? (DateTimeOffset.UtcNow - _apiHost.StartedAtUtc) : TimeSpan.Zero;
        if (uptime < TimeSpan.Zero) uptime = TimeSpan.Zero;
        if (TxtGaugeState is not null)
        {
            TxtGaugeState.Text = apiUp ? I18n.T("str.srv.gauge_live") : I18n.T("str.srv.gauge_off");
            TxtGaugeState.Foreground = (Brush)FindResource(apiUp ? "Ok" : "Muted");
        }
        if (TxtGaugeUptime is not null)
            TxtGaugeUptime.Text = apiUp ? uptime.ToString(@"hh\:mm\:ss") : "00:00:00";
        if (GaugeLiveRing is not null)
            GaugeLiveRing.Visibility = apiUp ? Visibility.Visible : Visibility.Collapsed;

        // Players KPI & load bar
        int online = _apiHost.PlayersOnline;
        int maxPlayers = Math.Max(1, _config.MaxPlayers);
        if (TxtTilePlayers is not null) TxtTilePlayers.Text = $"{online} / {_config.MaxPlayers}";
        if (TxtTilePlayersSub is not null)
            TxtTilePlayersSub.Text = I18n.F("str.srv.kpi_players_sub_fmt", _apiHost.Players.Count, _apiHost.Gate.QueueCount);
        if (BarPlayerLoad is not null)
            BarPlayerLoad.Value = Math.Clamp(online * 100.0 / maxPlayers, 0, 100);

        // World & Rules KPI
        WorldStateSnapshot snap = _apiHost.WorldSync.GetSnapshot();
        string clock = $"{snap.GameHour:00}:{snap.GameMinute:00}";
        if (TxtTileWorld is not null) TxtTileWorld.Text = $"{snap.Weather.ToUpperInvariant()} · {clock}";
        if (TxtTileWorldSub is not null)
        {
            string scopeTxt = snap.ScopeRadiusMeters <= 0 ? "∞" : $"{snap.ScopeRadiusMeters:0}m";
            TxtTileWorldSub.Text = $"{snap.GameMode.ToUpperInvariant()} · FF {(snap.FriendlyFire ? "ON" : "OFF")} · {scopeTxt}";
        }

        // UDP Relay rate + sparkline sample
        DateTimeOffset now = DateTimeOffset.UtcNow;
        long pkts = _apiHost.UdpRelay?.PacketsForwarded ?? 0;
        double dt = Math.Max(0.25, (now - _lastPktSampleUtc).TotalSeconds);
        if (dt >= 0.8)
        {
            long delta = Math.Max(0, pkts - _lastPktCount);
            _smoothedPktRate = delta / dt;
            _lastPktCount = pkts;
            _lastPktSampleUtc = now;
            _pktRateHistory.Enqueue(apiUp ? _smoothedPktRate : 0);
            while (_pktRateHistory.Count > SparklineCapacity)
                _pktRateHistory.Dequeue();
        }
        if (TxtTileRelay is not null)
            TxtTileRelay.Text = nativeUp ? $"UDP :{_config.RelayPort}" : (extUp ? $"EXT :{_config.RelayPort}" : I18n.T("str.srv.gauge_off"));
        if (TxtTileRelaySub is not null)
            TxtTileRelaySub.Text = nativeUp
                ? I18n.F("str.srv.kpi_relay_sub_fmt", _udpRelay.ActivePeers, $"{_smoothedPktRate:0.#}")
                : I18n.T("str.srv.stat_udp_off");

        if (TxtSparkPeak is not null) TxtSparkPeak.Text = $"{_smoothedPktRate:0.#} pkt/s";
        if (TxtHealthRam is not null)
        {
            double ramMb = Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0);
            TxtHealthRam.Text = $"RAM: {ramMb:0} MB";
        }
        if (TxtHealthPeers is not null) TxtHealthPeers.Text = $"Peers: {_udpRelay.ActivePeers}";
        if (TxtHealthTotalPkts is not null) TxtHealthTotalPkts.Text = $"Total: {pkts:N0} pkts";
        RenderTrafficSparkline();

        int bansCount = _apiHost.Moderation.ActiveCount;
        int modsCount = _config.RequiredMods.Count;
        if (TxtTileSecurity is not null) TxtTileSecurity.Text = I18n.F("str.srv.kpi_mods_fmt", modsCount);
        if (TxtTileSecuritySub is not null)
            TxtTileSecuritySub.Text = I18n.F("str.srv.kpi_guard_sub_fmt", bansCount, _config.EnableWhitelist ? "ON" : "OFF");

        // Rail badges
        UpdateRailBadge(BadgePlayersWrap, BadgePlayersCount, online);
        UpdateRailBadge(BadgeBotsWrap, BadgeBotsCount, _apiHost.Bot.ActiveCount);
        UpdateRailBadge(BadgeModsWrap, BadgeModsCount, modsCount);
        UpdateRailBadge(BadgeBansWrap, BadgeBansCount, bansCount);

        RefreshOverviewScoreboard();
        RefreshRecentEvents();
        if (TabBots?.IsChecked == true) RefreshBotsView();
    }

    private void OnTrafficCanvasSizeChanged(object sender, SizeChangedEventArgs e) => RenderTrafficSparkline();

    private void RenderTrafficSparkline()
    {
        if (CanvasTrafficSpark is null || PolyTrafficLine is null || PolyTrafficFill is null) return;
        double w = CanvasTrafficSpark.ActualWidth;
        double h = CanvasTrafficSpark.ActualHeight;
        if (w <= 8 || h <= 8) return;

        double[] samples = _pktRateHistory.Count >= 2 ? _pktRateHistory.ToArray() : [0.0, 0.0];
        double maxVal = Math.Max(5.0, samples.Max() * 1.15);

        var linePts = new PointCollection(samples.Length);
        var fillPts = new PointCollection(samples.Length + 2) { new Point(0, h) };
        double step = w / Math.Max(1, samples.Length - 1);

        for (int i = 0; i < samples.Length; i++)
        {
            double px = i * step;
            double py = h - Math.Clamp(samples[i] / maxVal, 0.0, 1.0) * (h - 6.0) - 2.0;
            var pt = new Point(px, py);
            linePts.Add(pt);
            fillPts.Add(pt);
        }
        fillPts.Add(new Point(w, h));
        PolyTrafficLine.Points = linePts;
        PolyTrafficFill.Points = fillPts;
    }

    private void RefreshOverviewScoreboard()
    {
        if (ListOverviewScoreboard is null) return;
        ListOverviewScoreboard.Children.Clear();

        IReadOnlyList<PlayerScore> scores = _apiHost.WorldSync.GetScoreboardSummary();
        IReadOnlyList<ActiveSession> sessions = _apiHost.GetOnlineSessions();

        if (scores.Count == 0 && sessions.Count == 0)
        {
            ListOverviewScoreboard.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.roster_empty"),
                FontSize = 12,
                Foreground = (Brush)FindResource("Muted"),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        if (scores.Count > 0)
        {
            foreach (PlayerScore sc in scores.Take(5))
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var kd = new TextBlock
                {
                    Text = $"{sc.Kills}K / {sc.Deaths}D",
                    FontFamily = new FontFamily("Cascadia Code, Consolas"),
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("Scarlet"),
                };
                DockPanel.SetDock(kd, Dock.Right);
                row.Children.Add(kd);
                row.Children.Add(new TextBlock { Text = sc.Player, FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
                ListOverviewScoreboard.Children.Add(row);
            }
            return;
        }

        foreach (ActiveSession s in sessions.Take(5))
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var ip = new TextBlock
            {
                Text = s.Ip,
                FontFamily = new FontFamily("Cascadia Code, Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Dim"),
            };
            DockPanel.SetDock(ip, Dock.Right);
            row.Children.Add(ip);
            row.Children.Add(new TextBlock { Text = s.Username, FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
            ListOverviewScoreboard.Children.Add(row);
        }
    }

    private void OnUseLocalMasterBackend(object sender, RoutedEventArgs e)
    {
        if (TxtMasterServerUrl is not null)
            TxtMasterServerUrl.Text = "http://127.0.0.1:27050";
        ShowToast("http://127.0.0.1:27050");
    }

    private async void OnCheckPortsViaBackend(object sender, RoutedEventArgs e)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            string backend = await MasterBackendClient.ResolveEffectiveBackendUrlAsync(_config.MasterServerUrl, cts.Token);
            if (string.IsNullOrWhiteSpace(backend))
            {
                ShowToast(I18n.T("str.srv.master_none_err"), isError: true);
                return;
            }
            BackendPortProbeResult res = await MasterBackendClient.CheckPortsViaBackendAsync(
                backend, _config.PublicHost, _config.InfoPort, _config.RelayPort, cts.Token);
            AppendLog($"[ports-check] {res.TestedHost}:{res.InfoPort} -> {res.Message}");
            ShowToast(res.Message, isError: !res.Ok);
        }
        catch (Exception ex)
        {
            ShowToast(ex.Message, isError: true);
        }
    }

    private static void UpdateRailBadge(Border? wrap, TextBlock? text, int count)
    {
        if (wrap is null || text is null) return;
        text.Text = count.ToString();
        wrap.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshRecentEvents()
    {
        if (ListRecentEvents is null) return;
        ListRecentEvents.Children.Clear();
        IReadOnlyList<LogEntry> entries = _apiHost.Logs.GetRecentEntries(7);
        if (entries.Count == 0)
        {
            ListRecentEvents.Children.Add(new TextBlock
            {
                Text = I18n.T("str.srv.recent_empty"),
                FontSize = 12,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 4, 0, 0),
            });
            return;
        }

        foreach (LogEntry e in entries)
        {
            string brushKey = e.Level switch { "ERROR" => "Err", "WARN" => "Warn", "ADMIN" => "Scarlet", _ => "Muted" };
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
