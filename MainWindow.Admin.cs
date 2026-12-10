using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private string? _selectedPlayerId;

    private void OnPlayerFilterChanged(object sender, RoutedEventArgs e) => RefreshPlayersList();

    private void OnRefreshAdminClick(object sender, RoutedEventArgs e)
    {
        RefreshPlayersList();
        RefreshBansList();
    }

    private void RefreshPlayersList()
    {
        if (ListPlayersCards is null)
            return;

        string query = (TxtPlayerSearch.Text ?? string.Empty).Trim();
        bool onlyOnline = ChkOnlyOnline.IsChecked == true;
        IReadOnlyList<PlayerRecord> all = _apiHost.Players.GetAll();

        ListPlayersCards.Children.Clear();
        foreach (PlayerRecord rec in all)
        {
            bool online = _apiHost.IsPlayerOnline(rec.PlayerId);
            if (onlyOnline && !online) continue;
            if (!string.IsNullOrEmpty(query)
                && !rec.Username.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !rec.PlayerId.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool selected = string.Equals(_selectedPlayerId, rec.PlayerId, StringComparison.OrdinalIgnoreCase);
            var row = new StackPanel();
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = (Brush)FindResource(online ? "Ok" : "Muted"),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            string role = _apiHost.Access.GetRole(rec.PlayerId);
            header.Children.Add(new TextBlock { Text = $"{rec.Username} [{role}]", FontWeight = FontWeights.SemiBold, FontSize = 13 });
            row.Children.Add(header);
            EntitySyncState? live = online
                ? _apiHost.WorldSync.GetSnapshot().Entities.FirstOrDefault(
                    e => e.PlayerId.Equals(rec.PlayerId, StringComparison.OrdinalIgnoreCase))
                : null;
            string coordSuffix = live is not null
                ? $" · ({live.X:0.#}, {live.Y:0.#}, {live.Z:0.#})"
                : string.Empty;
            row.Children.Add(new TextBlock
            {
                Text = $"Lv.{rec.Stats.Level} · ${rec.Stats.Money + rec.Stats.Bank:N0} · {rec.LastIp}{coordSuffix}",
                FontSize = 11,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 2, 0, 0),
            });

            var card = new Border
            {
                Background = (Brush)FindResource(selected ? "Panel2" : "Panel"),
                BorderBrush = (Brush)FindResource(selected ? "Scarlet" : "Stroke"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = row,
            };
            card.MouseLeftButtonUp += (_, _) => SelectPlayer(rec.PlayerId);
            ListPlayersCards.Children.Add(card);
        }
    }

    private void SelectPlayer(string playerId)
    {
        _selectedPlayerId = playerId;
        PlayerRecord? rec = _apiHost.Players.GetById(playerId);
        if (rec is null)
            return;

        TxtSelectedPlayerHeader.Text = $"{rec.Username} ({rec.PlayerId[..Math.Min(8, rec.PlayerId.Length)]})";
        TxtSelectedPlayerMeta.Text = I18n.F("str.srv.player_meta_fmt", rec.LastIp, rec.ConnectionsCount, rec.LastSeenUtc.LocalDateTime.ToString("g"));
        TxtEditCash.Text = rec.Stats.Money.ToString(CultureInfo.InvariantCulture);
        TxtEditBank.Text = rec.Stats.Bank.ToString(CultureInfo.InvariantCulture);
        TxtEditLevel.Text = rec.Stats.Level.ToString(CultureInfo.InvariantCulture);
        TxtEditPosX.Text = rec.Stats.PosX.ToString("0.##", CultureInfo.InvariantCulture);
        TxtEditPosY.Text = rec.Stats.PosY.ToString("0.##", CultureInfo.InvariantCulture);
        TxtEditPosZ.Text = rec.Stats.PosZ.ToString("0.##", CultureInfo.InvariantCulture);
        TxtPlayerInventory.Text = rec.Stats.Inventory.Count == 0
            ? I18n.T("str.srv.inventory_empty")
            : I18n.F("str.srv.inventory_fmt", string.Join(", ", rec.Stats.Inventory.Select(i => $"{i.Name} x{i.Quantity}")));
        SelectComboTag(CmbPlayerRole, _apiHost.Access.GetRole(rec.PlayerId));

        RefreshPlayersList();
    }

    private PlayerRecord? RequireSelectedPlayer()
    {
        PlayerRecord? rec = string.IsNullOrWhiteSpace(_selectedPlayerId) ? null : _apiHost.Players.GetById(_selectedPlayerId);
        if (rec is null)
            MessageBox.Show(this, I18n.T("str.srv.select_player_first"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
        return rec;
    }

    private void OnSavePlayerStats(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;

        if (!long.TryParse(TxtEditCash.Text.Trim(), out long cash)) cash = rec.Stats.Money;
        if (!long.TryParse(TxtEditBank.Text.Trim(), out long bank)) bank = rec.Stats.Bank;
        if (!int.TryParse(TxtEditLevel.Text.Trim(), out int lvl)) lvl = rec.Stats.Level;
        double.TryParse(TxtEditPosX.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double px);
        double.TryParse(TxtEditPosY.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double py);
        double.TryParse(TxtEditPosZ.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double pz);

        PlayerStats next = rec.Stats;
        next.Money = Math.Max(0, cash);
        next.Bank = Math.Max(0, bank);
        next.Level = Math.Max(1, lvl);
        next.PosX = px;
        next.PosY = py;
        next.PosZ = pz;
        _apiHost.Players.UpdateStats(rec.PlayerId, next);
        _apiHost.ExecuteAdminAction(rec.PlayerId, "set_money", new Dictionary<string, string>
        {
            ["cash"] = next.Money.ToString(CultureInfo.InvariantCulture),
            ["bank"] = next.Bank.ToString(CultureInfo.InvariantCulture),
        });
        SelectPlayer(rec.PlayerId);
    }

    private void OnTeleportPlayer(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;

        _apiHost.ExecuteAdminAction(rec.PlayerId, "teleport", new Dictionary<string, string>
        {
            ["x"] = TxtEditPosX.Text.Trim(),
            ["y"] = TxtEditPosY.Text.Trim(),
            ["z"] = TxtEditPosZ.Text.Trim(),
        });
        SelectPlayer(rec.PlayerId);
    }

    private void OnGiveItem(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        string item = TxtGiveItemName.Text.Trim();
        if (string.IsNullOrWhiteSpace(item)) return;
        int qty = int.TryParse(TxtGiveItemQty.Text.Trim(), out int q) ? Math.Max(1, q) : 1;

        _apiHost.ExecuteAdminAction(rec.PlayerId, "give_item", new Dictionary<string, string>
        {
            ["itemId"] = item.ToLowerInvariant().Replace(' ', '_'),
            ["name"] = item,
            ["quantity"] = qty.ToString(CultureInfo.InvariantCulture),
        });
        TxtGiveItemName.Clear();
        SelectPlayer(rec.PlayerId);
    }

    private void OnSpawnEntity(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        string entity = TxtSpawnEntity.Text.Trim();
        if (string.IsNullOrWhiteSpace(entity)) return;

        bool warp = ChkSpawnWarpInto?.IsChecked == true;
        _apiHost.ExecuteAdminAction(rec.PlayerId, "spawn_entity", new Dictionary<string, string>
        {
            ["entity"] = entity,
            ["warpInto"] = warp ? "true" : "false",
        });
        TxtSpawnEntity.Clear();
    }

    private void OnSendAnnounce(object sender, RoutedEventArgs e)
    {
        string msg = TxtAnnounceMsg.Text.Trim();
        if (string.IsNullOrWhiteSpace(msg)) return;
        var ids = _apiHost.GetOnlineSessions().Select(s => s.PlayerId).Distinct(StringComparer.OrdinalIgnoreCase);
        _apiHost.Commands.Broadcast(ids, "announce", new Dictionary<string, string> { ["text"] = msg });
        AppendLog($"[admin] {msg}");
        TxtAnnounceMsg.Clear();
    }

    private void OnKickSelected(object sender, RoutedEventArgs e)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.KickPlayer(rec.PlayerId, TxtModReason.Text.Trim());
        RefreshPlayersList();
    }

    private void OnBanSelected1h(object sender, RoutedEventArgs e) => ApplyBanSelected(TimeSpan.FromHours(1), false);
    private void OnBanSelected24h(object sender, RoutedEventArgs e) => ApplyBanSelected(TimeSpan.FromHours(24), false);
    private void OnBanSelectedPerm(object sender, RoutedEventArgs e) => ApplyBanSelected(null, false);
    private void OnBanSelectedIp(object sender, RoutedEventArgs e) => ApplyBanSelected(null, true);

    private void ApplyBanSelected(TimeSpan? duration, bool includeIp)
    {
        PlayerRecord? rec = RequireSelectedPlayer();
        if (rec is null) return;
        _apiHost.BanPlayer(rec.PlayerId, rec.Username, rec.LastIp, TxtModReason.Text.Trim(), duration, includeIp);
        RefreshBansList();
        RefreshPlayersList();
        RefreshUiState();
    }

    private void OnBanIpQuick(object sender, RoutedEventArgs e)
    {
        string ip = TxtBanIpInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(ip)) return;
        string tag = (CmbBanIpDuration.SelectedItem as ComboBoxItem)?.Tag as string ?? "perm";
        TimeSpan? duration = tag switch
        {
            "1h" => TimeSpan.FromHours(1),
            "24h" => TimeSpan.FromHours(24),
            _ => null,
        };
        _apiHost.Moderation.BanIp(ip, TxtBanIpReason.Text.Trim(), duration);
        TxtBanIpInput.Clear();
        RefreshBansList();
        RefreshUiState();
    }

    private void RefreshBansList()
    {
        if (ListBansCards is null)
            return;

        ListBansCards.Children.Clear();
        foreach (BanRecord ban in _apiHost.Moderation.GetActiveBans())
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = $"{ban.Username ?? "(IP)"}  ·  IP: {ban.IpAddress ?? "—"}",
                FontWeight = FontWeights.SemiBold,
            });
            string exp = ban.ExpiresUtc.HasValue
                ? I18n.F("str.srv.ban_exp_fmt", ban.ExpiresUtc.Value.LocalDateTime.ToString("g"))
                : I18n.T("str.srv.dur_perm");
            left.Children.Add(new TextBlock
            {
                Text = $"{ban.Reason} · {exp}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 3, 0, 0),
            });

            var btn = new Button { Content = I18n.T("str.srv.unban"), Style = (Style)FindResource("Btn") };
            string banId = ban.Id;
            btn.Click += (_, _) =>
            {
                _apiHost.Moderation.Unban(banId);
                RefreshBansList();
                RefreshUiState();
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(left);
            Grid.SetColumn(btn, 1);
            row.Children.Add(btn);

            ListBansCards.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 8),
                Child = row,
            });
        }
    }
}
