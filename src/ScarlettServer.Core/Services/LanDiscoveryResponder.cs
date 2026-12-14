using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

/// <summary>
/// Lightweight UDP LAN discovery responder answering SCARLETT_LAN_DISCOVER_V1 probes with server metadata.
/// </summary>
public sealed class LanDiscoveryResponder : IDisposable
{
    public const string ProbeToken = "SCARLETT_LAN_DISCOVER_V1";
    public const string ReplyPrefix = "SCARLETT_LAN_SERVER_V1:";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private Func<ServerInfoPayload>? _infoProvider;

    public int BoundPort { get; private set; }
    public bool IsRunning => _udp is not null;

    public bool Start(int port, Func<ServerInfoPayload> infoProvider)
    {
        Stop();
        _infoProvider = infoProvider;
        int cleanPort = port is <= 0 or > 65535 ? 27029 : port;
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, cleanPort));
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            BoundPort = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
            _cts = new CancellationTokenSource();
            _ = ListenLoopAsync(_cts.Token);
            return true;
        }
        catch (SocketException)
        {
            // Non-fatal if another local server instance already holds the LAN discovery port.
            Stop();
            return false;
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _udp?.Close(); } catch { }
        try { _udp?.Dispose(); } catch { }
        _udp = null;
        _cts?.Dispose();
        _cts = null;
        BoundPort = 0;
    }

    public void Dispose() => Stop();

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        UdpClient? client = _udp;
        if (client is null) return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult rx = await client.ReceiveAsync(ct);
                string text = Encoding.UTF8.GetString(rx.Buffer).Trim();
                if (!string.Equals(text, ProbeToken, StringComparison.Ordinal))
                    continue;

                ServerInfoPayload? info = _infoProvider?.Invoke();
                if (info is null) continue;

                string json = JsonSerializer.Serialize(new
                {
                    id = info.Id,
                    name = info.Name,
                    host = info.Host,
                    infoPort = info.InfoPort,
                    relayPort = info.RelayPort,
                    playersOnline = info.PlayersOnline,
                    maxPlayers = info.MaxPlayers,
                    gameVersion = info.GameVersion,
                    hasPassword = info.HasPassword,
                    region = info.Region,
                }, JsonOptions);

                byte[] reply = Encoding.UTF8.GetBytes(ReplyPrefix + json);
                await client.SendAsync(reply, reply.Length, rx.RemoteEndPoint);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                // Ignore transient UDP socket receive errors.
            }
        }
    }
}
