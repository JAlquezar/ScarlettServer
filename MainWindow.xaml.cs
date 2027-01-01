using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ScarlettServer.Services;
using ScarlettServer.Services.Ports;

namespace ScarlettServer;

public partial class MainWindow : Window
{
    private readonly string? _configPath;
    private readonly string? _profileName;
    private readonly ServerApiHost _apiHost;
    private readonly ScarlettUdpRelay _udpRelay = new();
    private readonly RelayProcess _externalRelay = new();
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly bool _forceTour;
    private readonly bool _startServer;
    private ServerConfig _config;
    private bool _clearPasswordPending;
    private bool _suppressUiEvents;

    public MainWindow(string? configPath = null, string? profileName = null, bool forceTour = false, bool startServer = false)
    {
        _configPath = configPath;
        _profileName = profileName;
        _forceTour = forceTour;
        _startServer = startServer;
        _config = ServerConfigStore.Load(_configPath);
        if (string.IsNullOrWhiteSpace(_config.RelayExePath))
            _config.RelayExePath = ServerConfigStore.AutoDetectRelayExe() ?? string.Empty;

        HubIntegrationService.BringKey(AppContext.BaseDirectory, ServerConfigStore.DataDirectory(_configPath));
        _apiHost = new ServerApiHost(_configPath);
        _apiHost.AttachUdpRelay(_udpRelay);
        _apiHost.Ports.Ways = NetworkWay.OfThisComputer;
        _apiHost.UpdateConfig(_config);  // the same object, so what one changes the other does not lose

        InitializeComponent();
        InitChromeHelpers();
        I18n.LanguageChanged += OnLanguageChanged;

        _apiHost.Log += _ => QueueConsoleRebuild();
        _apiHost.StateChanged += () => Dispatcher.BeginInvoke(() =>
        {
            RefreshUiState();
            RefreshPlayersList();
            RefreshBansList();
            if (PageResources.IsVisible) PageResources.Refresh();
        });
        _udpRelay.Line += line => Dispatcher.BeginInvoke(() => AppendLog(line));
        _externalRelay.Line += line => Dispatcher.BeginInvoke(() => AppendLog($"[relay] {line}"));
        _externalRelay.Exited += code => Dispatcher.BeginInvoke(() =>
        {
            AppendLog($"[relay] external process exited ({code?.ToString() ?? "—"})");
            RefreshUiState();
        });

        _statsTimer.Tick += (_, _) => RefreshUiState();
        _statsTimer.Start();

        PopulateFields();
        PopulateWorldFields();
        PopulateBotBuilderCombos();
        PopulateLanguageSelector();
        RefreshPlayersList();
        RefreshBotsView();
        RefreshModsList();
        RefreshBansList();
        RefreshSecurityViews();
        RefreshWorldViews();
        PageResources.UpdatesKnown += ShowResourceUpdates;
        PageResources.ModuleChosen += ChooseModule;
        PageResources.Attach(_apiHost);
        ApplyEssentialsModeLayout();
        RefreshUiState();
        Loaded += OnMainWindowLoaded;
        SizeChanged += OnMainWindowSizeChanged;
    }

    private void OnMainWindowLoaded(object sender, RoutedEventArgs e)
    {
        StartUpdateChecks();
        _ = PageResources.LookForUpdatesAsync();
        if (_startServer)
            OnStartServer(sender, e);

        if (!_config.ModeChosen) AskMode(); else StartTourIfNew();
    }

    private void ShowResourceUpdates(int count)
    {
        BadgeResourcesCount.Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        BadgeResourcesWrap.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private string? ExtraLocalesDir =>
        _configPath is null ? null : Path.Combine(ServerConfigStore.BaseDirectoryOf(_configPath), "locales");

    private void OnLanguageChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(OnLanguageChanged);
            return;
        }

        UpdatePasswordLabel();
        RefreshUiState();
        RefreshPlayersList();
        RefreshModsList();
        RefreshBansList();
        RefreshSecurityViews();
        RefreshWorldViews();
        PageResources.Refresh();
        ApplyEssentialsModeLayout();
        RefreshServerTourLocalization();
        if (!string.IsNullOrWhiteSpace(_selectedPlayerId))
            SelectPlayer(_selectedPlayerId);
        else
            TxtSelectedPlayerHeader.Text = I18n.T("str.srv.player_select_hdr");
    }

    private void PopulateLanguageSelector()
    {
        _suppressUiEvents = true;
        CmbUiLanguage.Items.Clear();
        CmbUiLanguage.Items.Add(new ComboBoxItem { Content = I18n.T("str.srv.lang_auto"), Tag = "auto" });

        foreach (LocaleDescriptor loc in I18n.DiscoverLocales(ExtraLocalesDir))
            CmbUiLanguage.Items.Add(new ComboBoxItem { Content = loc.DisplayLabel, Tag = loc.Code });

        string selected = string.IsNullOrWhiteSpace(_config.Language) ? "auto" : _config.Language;
        CmbUiLanguage.SelectedIndex = 0;
        foreach (object item in CmbUiLanguage.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, selected, StringComparison.OrdinalIgnoreCase))
            {
                CmbUiLanguage.SelectedItem = cbi;
                break;
            }
        }
        _suppressUiEvents = false;
    }

    private void OnLanguageSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        string code = (CmbUiLanguage.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
        _config.Language = code;
        ServerConfigStore.Save(_config, _configPath);
        I18n.Apply(code, ExtraLocalesDir);
        PopulateLanguageSelector();
    }

    private void OnOpenLocales(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(I18n.AppLocalesDir);
        Process.Start(new ProcessStartInfo(I18n.AppLocalesDir) { UseShellExecute = true });
    }
    private void OnExportLocaleTemplate(object sender, RoutedEventArgs e)
        => MessageBox.Show(this, I18n.F("str.srv.lang_exported_fmt", I18n.ExportTemplate(I18n.AppLocalesDir)), Title, MessageBoxButton.OK, MessageBoxImage.Information);
    private void OnReloadLocales(object sender, RoutedEventArgs e)
    {
        I18n.Apply(_config.Language, ExtraLocalesDir);
        PopulateLanguageSelector();
        AppendLog($"[i18n] {I18n.T("str.srv.lang_reloaded")}");
    }

    private void OnNavTab(object sender, RoutedEventArgs e)
    {
        if (PageDashboard is null) return;
        PageDashboard.Visibility = TabDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAdmin.Visibility = TabAdmin.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBots.Visibility = TabBots.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageWorld.Visibility = TabWorld.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageResources.Visibility = TabResources.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageServerMods.Visibility = TabServerMods.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBans.Visibility = TabBans.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSecurity.Visibility = TabSecurity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageConsole.Visibility = TabConsole.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageConfig.Visibility = TabConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (TabAdmin.IsChecked == true) RefreshPlayersList();
        if (TabBots.IsChecked == true) RefreshBotsView();
        if (TabResources.IsChecked == true) PageResources.Open();
        if (TabServerMods.IsChecked == true) RefreshModsList();
        if (TabBans.IsChecked == true) RefreshBansList();
        if (TabSecurity.IsChecked == true) RefreshSecurityViews();
        if (TabWorld.IsChecked == true) RefreshWorldViews();
        if (TabConsole.IsChecked == true) RebuildConsoleText();
    }

    private void PopulateFields()
    {
        _suppressUiEvents = true;
        TxtServerName.Text = _config.ServerName;
        TxtMotd.Text = _config.Motd;
        TxtDescription.Text = _config.Description;
        TxtRegion.Text = _config.Region;
        TxtTags.Text = _config.Tags;
        TxtMaxPlayers.Text = _config.MaxPlayers.ToString();
        CmbVisibility.SelectedIndex = string.Equals(_config.Visibility, "public", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        TxtPublicHost.Text = _config.PublicHost;
        TxtInfoPort.Text = _config.InfoPort.ToString();
        TxtRelayPort.Text = _config.RelayPort.ToString();
        TxtRoomCode.Text = _config.RoomCode;

        bool external = string.Equals(_config.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase);
        CmbTransportMode.SelectedIndex = external ? 1 : 0;
        PanelExternalRelay.Visibility = external ? Visibility.Visible : Visibility.Collapsed;

        ChkEnableMasterDirectory.IsChecked = _config.EnableMasterDirectory;
        TxtMasterServerUrl.Text = _config.MasterServerUrl;
        TxtRelayExePath.Text = _config.RelayExePath;
        ChkEnforceMods.IsChecked = _config.EnforceRequiredMods;
        if (ChkAutoCheckHostUpdates is not null) ChkAutoCheckHostUpdates.IsChecked = _config.AutoCheckUpdates;
        if (TxtHostVersionInfo is not null)
            TxtHostVersionInfo.Text = $"{ServerUpdater.CurrentTag} · github.com/{ServerUpdater.RepoOwner}/{ServerUpdater.RepoName}";
        TxtModReason.Text = I18n.T("str.srv.mod_reason_default");
        TxtBanIpReason.Text = I18n.T("str.srv.ban_ip_default");
        PwdServerPassword.Clear();
        _clearPasswordPending = false;
        UpdatePasswordLabel();
        _suppressUiEvents = false;
    }

    private void UpdatePasswordLabel()
    {
        TxtPasswordStatus.Text = _config.HasPassword && !_clearPasswordPending
            ? I18n.T("str.srv.cfg_pass_active")
            : I18n.T("str.srv.cfg_pass_none");
    }

    private void OnTransportChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PanelExternalRelay is null)
            return;
        string mode = (CmbTransportMode.SelectedItem as ComboBoxItem)?.Tag as string ?? "native-udp";
        PanelExternalRelay.Visibility = mode == "external-relay" ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool ReadAndSaveFields()
    {
        if (!int.TryParse(TxtInfoPort.Text.Trim(), out int infoPort) || infoPort is < 1024 or > 65535)
        {
            MessageBox.Show(this, I18n.T("str.srv.port_http_invalid"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!int.TryParse(TxtRelayPort.Text.Trim(), out int relayPort) || relayPort is < 1024 or > 65535)
        {
            MessageBox.Show(this, I18n.T("str.srv.port_udp_invalid"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!int.TryParse(TxtMaxPlayers.Text.Trim(), out int maxPlayers) || maxPlayers is < 1 or > 256)
            maxPlayers = 32;

        _config.ServerName = string.IsNullOrWhiteSpace(TxtServerName.Text) ? "Scarlett Server" : TxtServerName.Text.Trim();
        _config.Motd = TxtMotd.Text.Trim();
        _config.Description = TxtDescription.Text.Trim();
        _config.Region = string.IsNullOrWhiteSpace(TxtRegion.Text) ? "EU" : TxtRegion.Text.Trim();
        _config.Tags = TxtTags.Text.Trim();
        _config.MaxPlayers = maxPlayers;
        _config.Visibility = (CmbVisibility.SelectedItem as ComboBoxItem)?.Tag as string ?? "private";

        _config.PublicHost = TxtPublicHost.Text.Trim();
        _config.InfoPort = infoPort;
        _config.RelayPort = relayPort;
        _config.RoomCode = string.IsNullOrWhiteSpace(TxtRoomCode.Text) ? ServerConfigStore.GenerateRoomCode() : TxtRoomCode.Text.Trim();
        _config.TransportMode = (CmbTransportMode.SelectedItem as ComboBoxItem)?.Tag as string ?? "native-udp";
        _config.EnableMasterDirectory = ChkEnableMasterDirectory.IsChecked == true;
        _config.MasterServerUrl = TxtMasterServerUrl.Text.Trim();
        _config.RelayExePath = TxtRelayExePath.Text.Trim();
        _config.EnforceRequiredMods = ChkEnforceMods.IsChecked == true;
        if (ChkAutoCheckHostUpdates is not null)
            _config.AutoCheckUpdates = ChkAutoCheckHostUpdates.IsChecked == true;

        string newPass = PwdServerPassword.Password;
        if (_clearPasswordPending)
        {
            _config.PasswordSalt = string.Empty;
            _config.PasswordHash = string.Empty;
            _clearPasswordPending = false;
        }
        else if (!string.IsNullOrEmpty(newPass))
        {
            (_config.PasswordSalt, _config.PasswordHash) = PasswordHasher.CreateHash(newPass);
            PwdServerPassword.Clear();
        }

        ServerConfigStore.Save(_config, _configPath);
        _apiHost.UpdateConfig(_config);
        UpdatePasswordLabel();
        return true;
    }

    private void RefreshUiState()
    {
        bool apiUp = _apiHost.IsRunning;
        bool nativeUp = _udpRelay.IsRunning;
        bool extUp = _externalRelay.IsRunning;

        BtnStartServer.IsEnabled = !apiUp;
        BtnStopServer.IsEnabled = apiUp;

        DotServerState.Fill = (Brush)FindResource(apiUp ? "Ok" : "Muted");
        TxtServerStatus.Text = apiUp
            ? I18n.F("str.srv.status_active_fmt", _apiHost.BoundPrefix, _config.Visibility.ToUpperInvariant(), _config.TransportMode)
            : I18n.T("str.srv.status_stopped");

        UpdateOverviewTelemetry(apiUp, nativeUp, extUp);
    }

    private void OnSaveConfig(object sender, RoutedEventArgs e)
    {
        if (ReadAndSaveFields())
        {
            AppendLog("[config] Saved.");
            RefreshUiState();
            ShowToast(I18n.T("str.srv.toast_saved"));
        }
    }

    private void OnStartServer(object sender, RoutedEventArgs e)
    {
        if (!ReadAndSaveFields())
            return;

        try
        {
            _apiHost.Start(_config);
            if (_config.TransportMode == "external-relay" && !string.IsNullOrWhiteSpace(_config.RelayExePath) && File.Exists(_config.RelayExePath))
                _externalRelay.Start(_config.RelayExePath, _config.RelayPort);
            else
                _udpRelay.Start(_config.RelayPort, _apiHost.WorldSync, _apiHost.BaseDirectory);

            RefreshUiState();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnStopServer(object sender, RoutedEventArgs e)
    {
        _udpRelay.Stop();
        _externalRelay.Stop();
        _apiHost.Stop();
        AppendLog("[server] Stopped by user.");
        RefreshUiState();
    }

    private void AppendLog(string line) => _apiHost.EmitLog("INFO", "host", line);

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (WaitsForTheRouter(e)) return;
        I18n.LanguageChanged -= OnLanguageChanged;
        _toastTimer.Stop();
        _statsTimer.Stop();
        _updateTimer.Stop();
        _udpRelay.Dispose();
        _externalRelay.Dispose();
        _apiHost.Dispose();
    }
}
