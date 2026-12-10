using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Original zero-dependency async UDP peer relay and real-time sync loop built for ScarlettServer.
/// Supports HELLO:&lt;token&gt;, PING -> PONG:&lt;ms&gt;, SYNC:&lt;playerId&gt;|&lt;x&gt;|&lt;y&gt;|&lt;z&gt;|&lt;hdg&gt;|&lt;veh&gt;,
/// periodic WORLD:{json} environment broadcasts, and peer-to-peer datagram forwarding.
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
    private WorldSyncService? _worldSync;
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

    public void Start(int port, WorldSyncService? worldSync = null)
    {
        if (IsRunning)
            return;

        Port = port;
        _worldSync = worldSync;
        _peers.Clear();
        Interlocked.Exchange(ref _packetsForwarded, 0);

        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        _cts = new CancellationTokenSource();
        _ = ReceiveLoopAsync(_udp, _cts.Token);
        _ = CleanupAndBroadcastLoopAsync(_cts.Token);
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
            if (IsControlPacket(packet.Buffer, out string ctrlKind, out string payload))
            {
                if (ctrlKind == "HELLO")
                {
                    bool isNew = !_peers.ContainsKey(senderKey);
                    _peers[senderKey] = new PeerEntry
                    {
                        EndPoint = packet.RemoteEndPoint,
                        SessionToken = payload,
                        LastSeenUtc = DateTimeOffset.UtcNow,
                    };
                    if (isNew)
                        Line?.Invoke($"[udp-relay] peer registrado: {senderKey}");

                    byte[] ack = Encoding.UTF8.GetBytes($"WELCOME:{_peers.Count}");
                    try { await udp.SendAsync(ack, packet.RemoteEndPoint, ct); } catch { /* ignore */ }
                    continue;
                }

                if (ctrlKind == "PING")
                {
                    if (_peers.TryGetValue(senderKey, out PeerEntry? p))
                        p.LastSeenUtc = DateTimeOffset.UtcNow;
                    byte[] pong = Encoding.UTF8.GetBytes($"PONG:{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
                    try { await udp.SendAsync(pong, packet.RemoteEndPoint, ct); } catch { /* ignore */ }
                    continue;
                }

                if (ctrlKind == "SYNC")
                    HandleSyncPacket(payload);
                else if (ctrlKind == "CHAT")
                    Line?.Invoke($"[chat] {payload.Replace('|', ':')}");
                else if (ctrlKind == "EVENT")
                    Line?.Invoke($"[event] {payload.Replace('|', ' ')}");
            }

            if (_peers.TryGetValue(senderKey, out PeerEntry? sender))
                sender.LastSeenUtc = DateTimeOffset.UtcNow;

            await ForwardToOtherPeersAsync(udp, senderKey, packet.Buffer, ct);
        }
    }

    private void HandleSyncPacket(string payload)
    {
        if (_worldSync is null || string.IsNullOrWhiteSpace(payload))
            return;

        string[] parts = payload.Split('|');
        if (parts.Length < 4)
            return;

        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            return;
        }

        double heading = parts.Length >= 5 && double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double h) ? h : 0;
        string vehicle = parts.Length >= 6 ? parts[5] : "";
        _worldSync.UpsertEntityState(parts[0], x, y, z, heading, vehicle);
    }

    private async Task ForwardToOtherPeersAsync(UdpClient udp, string senderKey, byte[] buffer, CancellationToken ct)
    {
        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey)
                continue;
            try
            {
                await udp.SendAsync(buffer, kv.Value.EndPoint, ct);
                Interlocked.Increment(ref _packetsForwarded);
            }
            catch
            {
                // Ignore transient peer send errors.
            }
        }
    }

    private async Task CleanupAndBroadcastLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { break; }

            PruneStalePeers();
            _worldSync?.AdvanceClockIfDue();

            if (_worldSync is not null && _udp is not null && !_peers.IsEmpty)
            {
                byte[] stateBytes = Encoding.UTF8.GetBytes($"WORLD:{_worldSync.SerializeCompactState()}");
                foreach (var kv in _peers)
                {
                    try
                    {
                        await _udp.SendAsync(stateBytes, kv.Value.EndPoint, ct);
                        Interlocked.Increment(ref _packetsForwarded);
                    }
                    catch { /* transient peer send error */ }
                }
            }
        }
    }

    public void BroadcastRaw(string packet)
    {
        if (!IsRunning || _udp is null || string.IsNullOrWhiteSpace(packet) || _peers.IsEmpty)
            return;

        byte[] bytes = Encoding.UTF8.GetBytes(packet);
        foreach (var kv in _peers)
        {
            try
            {
                _ = _udp.SendAsync(bytes, kv.Value.EndPoint);
                Interlocked.Increment(ref _packetsForwarded);
            }
            catch
            {
                // Ignore transient peer send error.
            }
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

    private static bool IsControlPacket(byte[] buffer, out string kind, out string payload)
    {
        kind = string.Empty;
        payload = string.Empty;
        if (buffer.Length < 4 || buffer.Length > 512)
            return false;

        string text = Encoding.UTF8.GetString(buffer);
        if (text.Equals("PING", StringComparison.OrdinalIgnoreCase))
        {
            kind = "PING";
            return true;
        }
        if (text.StartsWith("HELLO:", StringComparison.Ordinal))
        {
            kind = "HELLO";
            payload = text[6..].Trim();
            return true;
        }
        if (text.StartsWith("SYNC:", StringComparison.Ordinal))
        {
            kind = "SYNC";
            payload = text[5..].Trim();
            return true;
        }
        if (text.StartsWith("CHAT:", StringComparison.Ordinal))
        {
            kind = "CHAT";
            payload = text[5..].Trim();
            return true;
        }
        if (text.StartsWith("EVENT:", StringComparison.Ordinal))
        {
            kind = "EVENT";
            payload = text[6..].Trim();
            return true;
        }
        return false;
    }

    public void Dispose() => Stop();
}
