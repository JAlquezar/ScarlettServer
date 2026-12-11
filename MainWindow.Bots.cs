using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void PopulateBotBuilderCombos()
    {
        if (CmbBotVehicle is null || CmbBotWeapon is null) return;
        _suppressUiEvents = true;

        CmbBotVehicle.Items.Clear();
        foreach ((string id, string label) in WorldCatalogService.VerifiedVehicles)
            CmbBotVehicle.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        if (CmbBotVehicle.Items.Count > 0) CmbBotVehicle.SelectedIndex = 0;

        CmbBotWeapon.Items.Clear();
        foreach ((string id, string label) in RageHashHelper.WeaponPresets)
            CmbBotWeapon.Items.Add(new ComboBoxItem { Content = label, Tag = id });
        if (CmbBotWeapon.Items.Count > 0) CmbBotWeapon.SelectedIndex = 0;

        _suppressUiEvents = false;
    }

    private bool EnsureServerRunningForBots()
    {
        if (_apiHost.IsRunning) return true;
        MessageBox.Show(this, I18n.T("str.srv.bot_need_server"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private void OnSpawnCustomBots(object sender, RoutedEventArgs e)
    {
        if (!EnsureServerRunningForBots()) return;

        string baseName = TxtBotName?.Text.Trim() ?? "ScarlettBot";
        string behTag = (CmbBotBehavior?.SelectedItem as ComboBoxItem)?.Tag as string ?? "FootOrbit";
        if (!Enum.TryParse(behTag, out BotBehavior behavior)) behavior = BotBehavior.FootOrbit;
        string vehId = (CmbBotVehicle?.SelectedItem as ComboBoxItem)?.Tag as string ?? "banshee";
        string wpnId = (CmbBotWeapon?.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
        double radius = double.TryParse(TxtBotRadius?.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double r) ? r : 4.2;
        string spdStr = (CmbBotSpeed?.SelectedItem as ComboBoxItem)?.Tag as string ?? "0.022";
        double step = double.TryParse(spdStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double s) ? s : 0.022;
        int count = int.TryParse(TxtBotSpawnCount?.Text.Trim(), out int c) ? Math.Clamp(c, 1, 8) : 1;

        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            string? name = count == 1 ? baseName : $"{(string.IsNullOrWhiteSpace(baseName) ? "ScarlettBot" : baseName)}-{i + 1}";
            var req = new BotSpawnRequest(name, behavior, vehId, wpnId, radius + i * 1.4, step, "0x0", (i % 3) + 1);
            if (_apiHost.Bot.SpawnBot(_apiHost, _config, req) is not null)
                spawned++;
        }

        RefreshBotsView();
        RefreshUiState();
        ShowToast(I18n.F("str.srv.toast_bots_spawned_fmt", spawned));
    }

    private void OnQuickBotFoot(object sender, RoutedEventArgs e)
    {
        if (!EnsureServerRunningForBots()) return;
        _apiHost.Bot.SpawnBot(_apiHost, _config, new BotSpawnRequest(null, BotBehavior.FootOrbit, "banshee", "none", 4.2, 0.022));
        RefreshBotsView();
        RefreshUiState();
    }

    private void OnQuickBotDriver(object sender, RoutedEventArgs e)
    {
        if (!EnsureServerRunningForBots()) return;
        string vehId = (CmbBotVehicle?.SelectedItem as ComboBoxItem)?.Tag as string ?? "banshee";
        _apiHost.Bot.SpawnBot(_apiHost, _config, new BotSpawnRequest("DriverBot", BotBehavior.DriveVehicle, vehId, "none", 16.0, 0.022));
        RefreshBotsView();
        RefreshUiState();
    }

    private void OnQuickBotPassenger(object sender, RoutedEventArgs e)
    {
        if (!EnsureServerRunningForBots()) return;
        _apiHost.Bot.SpawnBot(_apiHost, _config, new BotSpawnRequest("CoPilotBot", BotBehavior.RidePlayerVehicle, "banshee", "WEAPON_PISTOL_M1899", 3.5, 0.022, "0x0", 1));
        RefreshBotsView();
        RefreshUiState();
    }

    private void OnQuickBotSquad(object sender, RoutedEventArgs e)
    {
        if (!EnsureServerRunningForBots()) return;
        for (int i = 0; i < 4; i++)
        {
            _apiHost.Bot.SpawnBot(_apiHost, _config, new BotSpawnRequest($"Squad-{i + 1}", BotBehavior.CombatDuel, "banshee", "WEAPON_RIFLE_CARBINE", 6.5 + i * 1.5, 0.022));
        }
        RefreshBotsView();
        RefreshUiState();
    }

    private void OnRetireAllBots(object sender, RoutedEventArgs e)
    {
        _apiHost.Bot.Stop(_apiHost);
        RefreshBotsView();
        RefreshUiState();
        ShowToast(I18n.T("str.srv.toast_bots_retired"));
    }

    private void RefreshBotsView()
    {
        if (ListActiveBotsCards is null || TxtBotsSummary is null) return;
        IReadOnlyList<BotInstanceInfo> bots = _apiHost.Bot.GetActiveBots();
        TxtBotsSummary.Text = I18n.F("str.srv.bot_summary_fmt", bots.Count, BotSimulatorService.MaxActiveBots);

        ListActiveBotsCards.Children.Clear();
        if (bots.Count == 0)
        {
            ListActiveBotsCards.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"),
                BorderBrush = (Brush)FindResource("Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18),
                Child = new TextBlock
                {
                    Text = I18n.T("str.srv.bots_empty"),
                    FontSize = 12.5,
                    Foreground = (Brush)FindResource("Muted"),
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                },
            });
            return;
        }

        foreach (BotInstanceInfo b in bots)
        {
            var left = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = (Brush)FindResource(b.IsDowned ? "Warn" : "Ok"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            titleRow.Children.Add(new TextBlock { Text = b.Name, FontWeight = FontWeights.SemiBold, FontSize = 13.5 });
            titleRow.Children.Add(CreatePill(b.Behavior.ToString().ToUpperInvariant(), "ScarletTint", "ScarletBorder"));
            if (b.ActiveSeat >= 0)
                titleRow.Children.Add(CreatePill($"SEAT {b.ActiveSeat} · {b.VehicleId}", "Panel2", "Stroke"));
            if (b.IsDowned)
                titleRow.Children.Add(CreatePill("DOWNED", "WarnTint", "Warn"));
            left.Children.Add(titleRow);

            string targetTxt = string.IsNullOrWhiteSpace(b.FollowingPlayerId) ? "origin" : b.FollowingPlayerId;
            string coordsTxt = string.IsNullOrWhiteSpace(b.LastCoordsSummary) ? "—" : b.LastCoordsSummary;
            left.Children.Add(new TextBlock
            {
                Text = $"{b.BotId} · target={targetTxt} · ({coordsTxt}) · {b.PacketsSent} pkts",
                FontFamily = new FontFamily("Cascadia Code, Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 4, 0, 0),
            });

            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            string botId = b.BotId;
            actions.Children.Add(MakeBotActionBtn(I18n.T("str.srv.bot_ev_hit"), () => TriggerAndRefreshBot(botId, "shoot")));
            actions.Children.Add(MakeBotActionBtn(I18n.T("str.srv.bot_ev_down"), () => TriggerAndRefreshBot(botId, "downed")));
            actions.Children.Add(MakeBotActionBtn(I18n.T("str.srv.bot_ev_outfit"), () => TriggerAndRefreshBot(botId, "outfit")));
            actions.Children.Add(MakeBotActionBtn(I18n.T("str.srv.bot_ev_morph"), () => TriggerAndRefreshBot(botId, "morph")));
            actions.Children.Add(MakeBotActionBtn(I18n.T("str.srv.bot_ev_kill"), () => TriggerAndRefreshBot(botId, "kill")));

            var retireBtn = new Button
            {
                Content = I18n.T("str.srv.mod_remove"),
                Style = (Style)FindResource("BtnDanger"),
                Padding = new Thickness(9, 4, 9, 4),
                FontSize = 11.5,
            };
            retireBtn.Click += (_, _) =>
            {
                _apiHost.Bot.StopBot(botId, _apiHost);
                RefreshBotsView();
                RefreshUiState();
            };
            actions.Children.Add(retireBtn);

            var dock = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            dock.Children.Add(left);

            ListActiveBotsCards.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"),
                BorderBrush = (Brush)FindResource("Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Child = dock,
            });
        }
    }

    private void TriggerAndRefreshBot(string botId, string kind)
    {
        _apiHost.Bot.TriggerBotEvent(botId, kind, _apiHost);
        RefreshBotsView();
        RefreshUiState();
    }

    private Border CreatePill(string text, string bgKey, string borderKey) => new()
    {
        Background = (Brush)FindResource(bgKey),
        BorderBrush = (Brush)FindResource(borderKey),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(7, 1, 7, 1),
        Margin = new Thickness(7, 0, 0, 0),
        Child = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"),
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
        },
    };

    private Button MakeBotActionBtn(string label, Action onClick)
    {
        var btn = new Button
        {
            Content = label,
            Style = (Style)FindResource("BtnSm"),
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 6, 0),
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }
}
