using System.Net.Http;
using System.Text.Json;

namespace ScarlettServer.Services;

public static partial class ConsoleCommandProcessor
{
    /// <summary>/ports check. The answer is written by the server itself, as the one that comes alone.</summary>
    private static async Task CheckPortsAsync(ServerApiHost apiHost)
    {
        if (!apiHost.IsRunning)
        {
            apiHost.EmitLog("WARN", "cmd", I18n.T("str.ports.stopped"));
            return;
        }
        apiHost.EmitLog("ADMIN", "cmd", I18n.T("str.ports.asking"));
        try { await apiHost.CheckPortsAsync(CancellationToken.None); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or UriFormatException or InvalidOperationException)
        {
            apiHost.EmitLog("WARN", "cmd", I18n.F("str.ports.nohub", ex.Message));
        }
    }
}
