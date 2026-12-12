using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void OnToggleEnforceMods(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _config.EnforceRequiredMods = ChkEnforceMods.IsChecked == true;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        RefreshUiState();
    }

    private void OnOpenModsFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_apiHost.ModsDirectory);
        Process.Start(new ProcessStartInfo(_apiHost.ModsDirectory) { UseShellExecute = true });
    }

    private void OnScanModsFolder(object sender, RoutedEventArgs e)
    {
        _config.RequiredMods = ServerModsService.ScanLocalModsFolder(_apiHost.ModsDirectory, _config.RequiredMods);
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        RefreshModsList();
        RefreshUiState();
        AppendLog($"[mods] Scanned server-mods\\: {_config.RequiredMods.Count} mod(s).");
    }

    private async void OnSyncModsFromBackend(object sender, RoutedEventArgs e)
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
            IReadOnlyList<ServerModEntry> catalog = await MasterBackendClient.FetchBackendModsCatalogAsync(backend, cts.Token);
            int added = 0;
            foreach (ServerModEntry candidate in catalog)
            {
                if (_config.RequiredMods.Any(m => m.Id.Equals(candidate.Id, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _config.RequiredMods.Add(candidate);
                added++;
            }
            if (added > 0)
            {
                ServerConfigStore.Save(_config, _configPath);
                _apiHost.UpdateConfig(_config);
                RefreshModsList();
                RefreshUiState();
            }
            AppendLog($"[mods] Backend catalog sync -> {added} added ({catalog.Count} total).");
            ShowToast(I18n.F("str.srv.toast_mods_synced_fmt", added, catalog.Count));
        }
        catch (Exception ex)
        {
            ShowToast(ex.Message, isError: true);
        }
    }

    private void OnAddUrlMod(object sender, RoutedEventArgs e)
    {
        string name = TxtUrlModName.Text.Trim();
        string url = TxtUrlModUrl.Text.Trim();
        string sha = TxtUrlModSha.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
        {
            MessageBox.Show(this, I18n.T("str.srv.mod_invalid"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string id = name.ToLowerInvariant().Replace(' ', '-');
        _config.RequiredMods.Add(new ServerModEntry
        {
            Id = id,
            Name = name,
            Version = "1.0.0",
            DownloadUrl = url,
            Sha256 = sha,
            Required = true,
        });
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        TxtUrlModName.Clear();
        TxtUrlModUrl.Clear();
        TxtUrlModSha.Clear();
        RefreshModsList();
        RefreshUiState();
    }

    private void OnPickServerSaveTemplate(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Online Save Template (*.zip)|*.zip" };
        if (dlg.ShowDialog(this) != true) return;
        (bool ok, string msg, _) = _apiHost.SaveTemplate.SetTemplateFromFile(dlg.FileName);
        RefreshSaveTemplateStatus();
        AppendLog($"[save-tpl] {msg}");
        ShowToast(msg);
        if (!ok) MessageBox.Show(this, msg, "Scarlett Server", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnClearServerSaveTemplate(object sender, RoutedEventArgs e)
    {
        _apiHost.SaveTemplate.ClearTemplate();
        RefreshSaveTemplateStatus();
        ShowToast(I18n.T("str.srv.save_tpl_cleared"));
    }

    private void RefreshSaveTemplateStatus()
    {
        if (TxtServerSaveTemplateStatus is null) return;
        SaveTemplateInfo info = _apiHost.SaveTemplate.GetInfo();
        if (info.HasTemplate)
        {
            string sha = info.Sha256.Length >= 10 ? info.Sha256[..10] : info.Sha256;
            TxtServerSaveTemplateStatus.Text = $"{info.FileName} ({info.SizeBytes / 1024} KB · sha:{sha})";
            if (BtnClearServerSaveTemplate is not null) BtnClearServerSaveTemplate.IsEnabled = true;
        }
        else
        {
            TxtServerSaveTemplateStatus.Text = I18n.T("str.srv.save_tpl_none");
            if (BtnClearServerSaveTemplate is not null) BtnClearServerSaveTemplate.IsEnabled = false;
        }
    }

    private void RefreshModsList()
    {
        RefreshSaveTemplateStatus();
        if (ListServerModsCards is null)
            return;

        ListServerModsCards.Children.Clear();
        if (_config.RequiredMods.Count == 0)
        {
            ListServerModsCards.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(18),
                Child = new TextBlock
                {
                    Text = I18n.T("str.srv.mods_empty"),
                    FontSize = 12.5,
                    Foreground = (Brush)FindResource("Muted"),
                    TextAlignment = TextAlignment.Center,
                },
            });
            return;
        }
        foreach (ServerModEntry mod in _config.RequiredMods)
        {
            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = $"{mod.Name}  ({mod.Id})",
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
            });
            string src = !string.IsNullOrWhiteSpace(mod.FileName)
                ? I18n.F("str.srv.mod_local_fmt", mod.FileName, $"{mod.SizeBytes / 1024.0:0.#}")
                : I18n.F("str.srv.mod_url_fmt", mod.DownloadUrl);
            string shaText = string.IsNullOrWhiteSpace(mod.Sha256)
                ? I18n.T("str.srv.mod_nosha")
                : $"SHA-256: {mod.Sha256[..Math.Min(16, mod.Sha256.Length)]}…";
            left.Children.Add(new TextBlock
            {
                Text = $"{src} · {shaText}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Muted"),
                Margin = new Thickness(0, 3, 0, 0),
            });

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chkReq = new CheckBox
            {
                Content = I18n.T("str.srv.mod_required"),
                IsChecked = mod.Required,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            chkReq.Checked += (_, _) => SaveModRequiredState(mod, true);
            chkReq.Unchecked += (_, _) => SaveModRequiredState(mod, false);
            actions.Children.Add(chkReq);

            var btnDel = new Button { Content = I18n.T("str.srv.mod_remove"), Style = (Style)FindResource("Btn") };
            btnDel.Click += (_, _) =>
            {
                _config.RequiredMods.Remove(mod);
                ServerConfigStore.Save(_config, _configPath);
                _apiHost.UpdateConfig(_config);
                RefreshModsList();
                RefreshUiState();
            };
            actions.Children.Add(btnDel);

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(left);
            Grid.SetColumn(actions, 1);
            row.Children.Add(actions);

            ListServerModsCards.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 8),
                Child = row,
            });
        }
    }

    private void SaveModRequiredState(ServerModEntry mod, bool required)
    {
        mod.Required = required;
        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        RefreshUiState();
    }
}
