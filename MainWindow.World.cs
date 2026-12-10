using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void PopulateWorldFields()
    {
        if (TxtBannerUrl is null) return;
        _suppressUiEvents = true;
        TxtBannerUrl.Text = _config.BannerUrl;
        TxtDiscordUrl.Text = _config.DiscordUrl;
        TxtWebsiteUrl.Text = _config.WebsiteUrl;
        TxtRulesText.Text = _config.RulesText;

        ChkAutoAnnounce.IsChecked = _config.AutoAnnounceEnabled;
        TxtAutoAnnounceMins.Text = _config.AutoAnnounceIntervalMinutes.ToString(CultureInfo.InvariantCulture);
        TxtScheduledRestartMins.Text = _config.ScheduledRestartMinutes.ToString(CultureInfo.InvariantCulture);
        TxtAutoAnnounceMsgs.Text = string.Join(Environment.NewLine, _config.AutoAnnounceMessages ?? []);

        TxtWebhookUrl.Text = _config.DiscordWebhookUrl;
        ChkWebhookJoin.IsChecked = _config.WebhookOnJoin;
        ChkWebhookMod.IsChecked = _config.WebhookOnModeration;
        PopulateSyncFields();
        _suppressUiEvents = false;
    }

    private void RefreshWorldViews()
    {
        RefreshItemsCatalog();
        RefreshWaypointsList();
        PopulateAdminCatalogCombo();
        PopulateVehicleSpawnerCombo();
        RefreshResourcesList();
        RefreshWorldSyncSummary();
    }

    private void PopulateAdminCatalogCombo()
    {
        if (CmbCatalogItem is null) return;
        _suppressUiEvents = true;
        CmbCatalogItem.Items.Clear();
        CmbCatalogItem.Items.Add(new ComboBoxItem { Content = I18n.T("str.srv.world_pick_item"), Tag = "" });

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ItemDefinition preset in WorldCatalogService.GetBuiltInPresets())
        {
            if (seen.Add(preset.Id))
            {
                CmbCatalogItem.Items.Add(new ComboBoxItem
                {
                    Content = $"{preset.Name} ({preset.Id})",
                    Tag = preset.Id,
                });
            }
        }
        foreach (ItemDefinition item in _apiHost.World.GetItems())
        {
            if (seen.Add(item.Id))
            {
                CmbCatalogItem.Items.Add(new ComboBoxItem
                {
                    Content = $"{item.Name} ({item.Id})",
                    Tag = item.Id,
                });
            }
        }
        CmbCatalogItem.SelectedIndex = 0;
        _suppressUiEvents = false;
    }

    private void OnAdminCatalogItemSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || CmbCatalogItem?.SelectedItem is not ComboBoxItem item) return;
        if (item.Tag is string id && !string.IsNullOrWhiteSpace(id))
            TxtGiveItemName.Text = id;
    }

    private void RefreshItemsCatalog()
    {
        if (ListItemsCards is null) return;
        ListItemsCards.Children.Clear();

        foreach (ItemDefinition item in _apiHost.World.GetItems())
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = $"{item.Name}  [{item.Id}]",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
            });
            left.Children.Add(new TextBlock
            {
                Text = $"{item.Category} · {item.Weight:0.##} kg · max {item.MaxStack}",
                FontSize = 11,
                Foreground = (Brush)FindResource("Muted"),
            });

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var delBtn = new Button
            {
                Content = "✕",
                Style = (Style)FindResource("Btn"),
                Padding = new Thickness(8, 3, 8, 3),
            };
            delBtn.Click += (_, _) =>
            {
                _apiHost.World.RemoveItem(item.Id);
                RefreshWorldViews();
            };
            actions.Children.Add(delBtn);

            var dock = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            dock.Children.Add(left);

            ListItemsCards.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"),
                BorderBrush = (Brush)FindResource("Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Child = dock,
            });
        }
    }

    private void RefreshWaypointsList()
    {
        if (ListWaypointsCards is null) return;
        ListWaypointsCards.Children.Clear();

        foreach (WaypointEntry wp in _apiHost.World.GetWaypoints())
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = wp.Name, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            left.Children.Add(new TextBlock
            {
                Text = $"{wp.Category} · X:{wp.X:0.#} Y:{wp.Y:0.#} Z:{wp.Z:0.#}",
                FontSize = 11,
                Foreground = (Brush)FindResource("Muted"),
            });

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var tpOneBtn = new Button
            {
                Content = I18n.T("str.srv.world_tp_selected"),
                Style = (Style)FindResource("Btn"),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
            };
            tpOneBtn.Click += (_, _) => TeleportSelectedToWaypoint(wp);

            var tpAllBtn = new Button
            {
                Content = I18n.T("str.srv.world_tp_all"),
                Style = (Style)FindResource("BtnAccent"),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
            };
            tpAllBtn.Click += (_, _) =>
            {
                int count = _apiHost.TeleportAllOnline(wp);
                AppendLog($"[world] Mass teleport -> {wp.Name} ({count} online)");
            };

            var delBtn = new Button
            {
                Content = "✕",
                Style = (Style)FindResource("Btn"),
                Padding = new Thickness(8, 3, 8, 3),
            };
            delBtn.Click += (_, _) =>
            {
                _apiHost.World.RemoveWaypoint(wp.Id);
                RefreshWaypointsList();
            };

            actions.Children.Add(tpOneBtn);
            actions.Children.Add(tpAllBtn);
            actions.Children.Add(delBtn);

            var dock = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            dock.Children.Add(actions);
            dock.Children.Add(left);

            ListWaypointsCards.Children.Add(new Border
            {
                Background = (Brush)FindResource("Panel"),
                BorderBrush = (Brush)FindResource("Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Child = dock,
            });
        }
    }

    private void TeleportSelectedToWaypoint(WaypointEntry wp)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;

        _apiHost.ExecuteAdminAction(rec.PlayerId, "teleport", new Dictionary<string, string>
        {
            ["x"] = wp.X.ToString("0.##", CultureInfo.InvariantCulture),
            ["y"] = wp.Y.ToString("0.##", CultureInfo.InvariantCulture),
            ["z"] = wp.Z.ToString("0.##", CultureInfo.InvariantCulture),
            ["waypoint"] = wp.Name,
        });
        SelectPlayer(rec.PlayerId);
    }

    private void OnSaveItem(object sender, RoutedEventArgs e)
    {
        string name = TxtItemName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return;

        double.TryParse(TxtItemWeight.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double weight);
        if (!int.TryParse(TxtItemMaxStack.Text.Trim(), out int maxStack)) maxStack = 1;
        _apiHost.World.UpsertItem(TxtItemId.Text, name, TxtItemCategory.Text, weight, maxStack);

        TxtItemId.Clear();
        TxtItemName.Clear();
        RefreshWorldViews();
    }

    private void OnSaveWaypoint(object sender, RoutedEventArgs e)
    {
        string name = TxtWpName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return;

        double.TryParse(TxtWpX.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double x);
        double.TryParse(TxtWpY.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double y);
        double.TryParse(TxtWpZ.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double z);
        _apiHost.World.UpsertWaypoint(null, name, x, y, z);

        TxtWpName.Clear();
        RefreshWaypointsList();
    }

    private void OnSaveWorldConfig(object sender, RoutedEventArgs e)
    {
        _config.BannerUrl = TxtBannerUrl.Text.Trim();
        _config.DiscordUrl = TxtDiscordUrl.Text.Trim();
        _config.WebsiteUrl = TxtWebsiteUrl.Text.Trim();
        _config.RulesText = TxtRulesText.Text.Trim();

        _config.AutoAnnounceEnabled = ChkAutoAnnounce.IsChecked == true;
        _config.AutoAnnounceIntervalMinutes = int.TryParse(TxtAutoAnnounceMins.Text.Trim(), out int mins) ? Math.Clamp(mins, 1, 240) : 15;
        _config.ScheduledRestartMinutes = int.TryParse(TxtScheduledRestartMins.Text.Trim(), out int rest) ? Math.Clamp(rest, 0, 1440) : 0;
        _config.AutoAnnounceMessages = (TxtAutoAnnounceMsgs.Text ?? "")
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        _config.DiscordWebhookUrl = TxtWebhookUrl.Text.Trim();
        _config.WebhookOnJoin = ChkWebhookJoin.IsChecked == true;
        _config.WebhookOnModeration = ChkWebhookMod.IsChecked == true;

        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        AppendLog("[world] Identity, announcements & webhook config saved.");
    }

    private async void OnTestWebhook(object sender, RoutedEventArgs e)
    {
        _config.DiscordWebhookUrl = TxtWebhookUrl.Text.Trim();
        (bool ok, string msg) = await DiscordWebhookService.SendTestAsync(_config);
        MessageBox.Show(this, msg, Title, MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
