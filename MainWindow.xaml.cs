using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow : Window
{
    private readonly string? _configPath;
    private readonly ServerApiHost _apiHost;
    private readonly ScarlettUdpRelay _udpRelay = new();
    private readonly RelayProcess _externalRelay = new();
    private readonly StringBuilder _log = new();
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private ServerConfig _config;
    private bool _clearPasswordPending;
    private bool _suppressUiEvents;

    public MainWindow(string? configPath = null)
    {
        _configPath = configPath;
        _config = ServerConfigStore.Load(_configPath);
        if (string.IsNullOrWhiteSpace(_config.RelayExePath))
            _config.RelayExePath = ServerConfigStore.AutoDetectRelayExe() ?? string.Empty;

        _apiHost = new ServerApiHost(_configPath);

        InitializeComponent();
        SourceInitialized += (_, _) => ApplyDarkTitleBar();

        _apiHost.Log += line => Dispatcher.BeginInvoke(() => AppendLog(line));
        _apiHost.StateChanged += () => Dispatcher.BeginInvoke(() =>
        {
            RefreshUiState();
            RefreshPlayersList();
            RefreshBansList();
        });
        _udpRelay.Line += line => Dispatcher.BeginInvoke(() => AppendLog(line));
        _externalRelay.Line += line => Dispatcher.BeginInvoke(() => AppendLog($"[relay] {line}"));
        _externalRelay.Exited += code => Dispatcher.BeginInvoke(() =>
        {
            AppendLog($"[relay] proceso externo finalizado (código {code?.ToString() ?? "—"})");
            RefreshUiState();
        });

        _statsTimer.Tick += (_, _) => RefreshUiState();
        _statsTimer.Start();

        PopulateFields();
        RefreshPlayersList();
        RefreshModsList();
        RefreshBansList();
        RefreshUiState();
    }

    private void OnNavTab(object sender, RoutedEventArgs e)
    {
        if (PageDashboard is null)
            return;

        PageDashboard.Visibility = TabDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAdmin.Visibility = TabAdmin.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageServerMods.Visibility = TabServerMods.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBans.Visibility = TabBans.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageConfig.Visibility = TabConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (TabAdmin.IsChecked == true) RefreshPlayersList();
        if (TabServerMods.IsChecked == true) RefreshModsList();
        if (TabBans.IsChecked == true) RefreshBansList();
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
        PwdServerPassword.Clear();
        _clearPasswordPending = false;
        UpdatePasswordLabel();
        _suppressUiEvents = false;
    }

    private void UpdatePasswordLabel()
    {
        TxtPasswordStatus.Text = _config.HasPassword && !_clearPasswordPending
            ? "Contraseña activa (deja vacío para conservarla o escribe una nueva)"
            : "Sin contraseña (acceso libre)";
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
            MessageBox.Show(this, "El puerto HTTP debe estar entre 1024 y 65535.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!int.TryParse(TxtRelayPort.Text.Trim(), out int relayPort) || relayPort is < 1024 or > 65535)
        {
            MessageBox.Show(this, "El puerto UDP debe estar entre 1024 y 65535.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!int.TryParse(TxtMaxPlayers.Text.Trim(), out int maxPlayers) || maxPlayers is < 1 or > 256)
            maxPlayers = 32;

        _config.ServerName = string.IsNullOrWhiteSpace(TxtServerName.Text) ? "Mi Servidor Scarlett" : TxtServerName.Text.Trim();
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
            ? $"Activo en {_apiHost.BoundPrefix} · Modo {_config.Visibility.ToUpperInvariant()} · {_config.TransportMode}"
            : "Detenido. Configura puertos, contraseña o mods requeridos y pulsa Iniciar servidor.";

        TxtStatPlayers.Text = $"Online: {_apiHost.PlayersOnline} / {_config.MaxPlayers}";
        TxtStatUnique.Text = $"Únicos: {_apiHost.Players.Count}";
        TxtStatBans.Text = $"Bans: {_apiHost.Moderation.ActiveCount}";
        TxtStatMods.Text = $"Mods: {_config.RequiredMods.Count} {(_config.EnforceRequiredMods ? "(oblig.)" : "")}".Trim();
        TxtStatRelay.Text = nativeUp
            ? $"Native UDP :{_config.RelayPort} ({_udpRelay.ActivePeers} peers · {_udpRelay.PacketsForwarded} pkts)"
            : (extUp ? $"Relay ext :{_config.RelayPort}" : "UDP: inactivo");
    }

    private void OnSaveConfig(object sender, RoutedEventArgs e)
    {
        if (ReadAndSaveFields())
            AppendLog("[config] Configuración guardada.");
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
                _udpRelay.Start(_config.RelayPort);

            RefreshUiState();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnStopServer(object sender, RoutedEventArgs e)
    {
        _udpRelay.Stop();
        _externalRelay.Stop();
        _apiHost.Stop();
        AppendLog("[server] Servidor detenido por el usuario.");
        RefreshUiState();
    }

    private void OnRegenRoom(object sender, RoutedEventArgs e) => TxtRoomCode.Text = ServerConfigStore.GenerateRoomCode();

    private void OnClearPassword(object sender, RoutedEventArgs e)
    {
        PwdServerPassword.Clear();
        _clearPasswordPending = true;
        UpdatePasswordLabel();
    }

    private void OnAutoDetectRelay(object sender, RoutedEventArgs e)
    {
        string? found = ServerConfigStore.AutoDetectRelayExe();
        if (found is null)
        {
            MessageBox.Show(this, "No se detectó relay externo en las rutas habituales.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        TxtRelayExePath.Text = found;
    }

    private void OnBrowseRelay(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Ejecutables|*.exe" };
        if (dlg.ShowDialog() == true) TxtRelayExePath.Text = dlg.FileName;
    }

    private void OnCopyConnectAddr(object sender, RoutedEventArgs e)
    {
        string host = string.IsNullOrWhiteSpace(TxtPublicHost.Text) ? "127.0.0.1" : TxtPublicHost.Text.Trim();
        string addr = $"{host}:{TxtInfoPort.Text.Trim()}";
        Clipboard.SetText(addr);
        AppendLog($"[ui] Copiado al portapapeles: {addr}");
    }

    private void OnCopyFirewallScript(object sender, RoutedEventArgs e)
    {
        string info = TxtInfoPort.Text.Trim();
        string relay = TxtRelayPort.Text.Trim();
        string script =
            $"netsh http add urlacl url=http://+:{info}/ user=Everyone\n" +
            $"New-NetFirewallRule -DisplayName \"ScarlettServer HTTP\" -Direction Inbound -Protocol TCP -LocalPort {info} -Action Allow\n" +
            $"New-NetFirewallRule -DisplayName \"ScarlettServer UDP\" -Direction Inbound -Protocol UDP -LocalPort {relay} -Action Allow";
        Clipboard.SetText(script);
        AppendLog("[ui] Script PowerShell de URLACL + Firewall copiado.");
    }

    private void OnOpenConfigFolder(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(ServerConfigStore.BaseDirectoryOf(_configPath)) { UseShellExecute = true });

    private void OnClearLog(object sender, RoutedEventArgs e)
    {
        _log.Clear();
        ServerLogBox.Clear();
    }

    private void AppendLog(string line)
    {
        _log.AppendLine($"[{DateTime.Now:HH:mm:ss}] {line}");
        if (_log.Length > 40_000)
        {
            string s = _log.ToString();
            _log.Clear();
            _log.Append(s[^20_000..]);
        }
        ServerLogBox.Text = _log.ToString();
        ServerLogBox.ScrollToEnd();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _statsTimer.Stop();
        _udpRelay.Dispose();
        _externalRelay.Dispose();
        _apiHost.Dispose();
    }

    private void ApplyDarkTitleBar()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = 1;
        if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
