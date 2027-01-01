using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ScarlettServer.Services;

namespace ScarlettServer;

public partial class MainWindow
{
    private void OnCopyInvite(object sender, RoutedEventArgs e)
    {
        if (_apiHost.InviteText is not { Length: > 0 } code) { ShowToast(_apiHost.InviteAdvice, isError: true); return; }
        try { Clipboard.SetText(code); ShowToast($"{code}: {_apiHost.InviteAdvice}"); }
        catch (System.Runtime.InteropServices.ExternalException) { ShowToast(code); } // another program has the clipboard
    }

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
            MessageBox.Show(this, I18n.T("str.srv.relay_not_found"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        TxtRelayExePath.Text = found;
    }

    private void OnBrowseRelay(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Executables|*.exe" };
        if (dlg.ShowDialog() == true) TxtRelayExePath.Text = dlg.FileName;
    }

    private void OnCopyConnectAddr(object sender, RoutedEventArgs e)
    {
        string host = string.IsNullOrWhiteSpace(TxtPublicHost.Text) ? "127.0.0.1" : TxtPublicHost.Text.Trim();
        string addr = $"{host}:{TxtInfoPort.Text.Trim()}";
        TrySetClipboardText(addr);
        AppendLog($"[ui] Copied: {addr}");
        ShowToast(I18n.F("str.srv.toast_copied_fmt", addr));
    }

    private void OnCopyFirewallScript(object sender, RoutedEventArgs e)
    {
        string info = TxtInfoPort.Text.Trim();
        string relay = TxtRelayPort.Text.Trim();
        string script =
            $"netsh http add urlacl url=http://+:{info}/ \"sddl=D:(A;;GX;;;WD)\"\n" +
            $"New-NetFirewallRule -DisplayName \"ScarlettServer HTTP\" -Direction Inbound -Protocol TCP -LocalPort {info} -Action Allow\n" +
            $"New-NetFirewallRule -DisplayName \"ScarlettServer UDP\" -Direction Inbound -Protocol UDP -LocalPort {relay} -Action Allow";
        TrySetClipboardText(script);
        AppendLog("[ui] PowerShell URLACL + Firewall script copied.");
        ShowToast(I18n.T("str.srv.toast_fw_copied"));
    }

    private void OnOpenConfigFolder(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(ServerConfigStore.BaseDirectoryOf(_configPath)) { UseShellExecute = true });
}
