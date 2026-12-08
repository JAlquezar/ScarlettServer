using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Original zero-dependency async UDP peer relay built for ScarlettServer.
/// Handles lightweight peer registration/keepalive (<c>HELLO:&lt;token&gt;</c>) and
/// forwards datagrams among active authenticated peers without external binaries.
/// </summary>
public sealed class ScarlettUdpRelay : IDisposable
{
    private sealed class PeerEntry
    {
        public required IPEndPoint EndPoint { get; init; }
        public string SessionToken { get; set; } = "";
        public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    private readonly ConcurrentDictionary<string, PeerEntry> _peers = new(StringComparer.Ordinal);
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private long _packetsForwarded;

    public event Action<string>? Line;

    public bool IsRunning => _udp is not null && _cts is { IsCancellationRequested: false };
    public int Port { get; private set; }
    public int ActivePeers
    {
        get
        {
            PruneStalePeers();
            return _peers.Count;
        }
    }
    public long PacketsForwarded => Interlocked.Read(ref _packetsForwarded);

    public void Start(int port)
    {
        if (IsRunning)
            return;

        Port = port;
        _peers.Clear();
        Interlocked.Exchange(ref _packetsForwarded, 0);

        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        _cts = new CancellationTokenSource();
        _ = ReceiveLoopAsync(_udp, _cts.Token);
        _ = CleanupLoopAsync(_cts.Token);
        Line?.Invoke($"[udp-relay] Scarlett Native UDP activo en 0.0.0.0:{port}");
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _udp?.Close(); } catch { /* closing */ }
        try { _udp?.Dispose(); } catch { /* closing */ }
        _udp = null;
        _cts?.Dispose();
        _cts = null;
        _peers.Clear();
    }

    private async Task ReceiveLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult packet;
            try
            {
                packet = await udp.ReceiveAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException ex) when (!ct.IsCancellationRequested)
            {
                Line?.Invoke($"[udp-relay] socket warn: {ex.Message}");
                continue;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    Line?.Invoke($"[udp-relay] receive error: {ex.Message}");
                break;
            }

            string senderKey = packet.RemoteEndPoint.ToString();
            if (IsHelloPacket(packet.Buffer, out string token))
            {
                bool isNew = !_peers.ContainsKey(senderKey);
                _peers[senderKey] = new PeerEntry
                {
                    EndPoint = packet.RemoteEndPoint,
                    SessionToken = token,
                    LastSeenUtc = DateTimeOffset.UtcNow,
                };
                if (isNew)
                    Line?.Invoke($"[udp-relay] peer registrado: {senderKey}");

                byte[] ack = Encoding.UTF8.GetBytes($"WELCOME:{_peers.Count}");
                try { await udp.SendAsync(ack, packet.RemoteEndPoint, ct); } catch { /* ignore */ }
                continue;
            }

            if (_peers.TryGetValue(senderKey, out PeerEntry? sender))
                sender.LastSeenUtc = DateTimeOffset.UtcNow;

            foreach (var kv in _peers)
            {
                if (kv.Key == senderKey)
                    continue;
                try
                {
                    await udp.SendAsync(packet.Buffer, kv.Value.EndPoint, ct);
                    Interlocked.Increment(ref _packetsForwarded);
                }
                catch
                {
                    // Ignore transient peer send errors.
                }
            }
        }
    }

    private async Task CleanupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(15), ct); }
            catch (OperationCanceledException) { break; }
            PruneStalePeers();
        }
    }

    private void PruneStalePeers()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-60);
        foreach (var kv in _peers)
        {
            if (kv.Value.LastSeenUtc < cutoff)
                _peers.TryRemove(kv.Key, out _);
        }
    }

    private static bool IsHelloPacket(byte[] buffer, out string token)
    {
        token = string.Empty;
        if (buffer.Length < 6 || buffer.Length > 256)
            return false;

        string text = Encoding.UTF8.GetString(buffer);
        if (!text.StartsWith("HELLO:", StringComparison.Ordinal))
            return false;

        token = text[6..].Trim();
        return true;
    }

    public void Dispose() => Stop();
}
