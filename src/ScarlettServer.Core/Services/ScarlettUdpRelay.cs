using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// UDP relay and real-time sync loop. Only players with a session created by the join step take part;
/// see the Sessions, Inbound and Snet2 parts for admission, text messages and the encrypted transport.
/// </summary>
public sealed partial class ScarlettUdpRelay : IDisposable
{
    private sealed class PeerEntry
    {
        public required string Key { get; init; }
        public required IPEndPoint EndPoint { get; set; }
        public string DisplayName { get; set; } = "";
        public bool IsAlive { get; set; }
        public long DiedAtMs { get; set; }
        public string LastAttackerName { get; set; } = "";
        public string LastAttackerId { get; set; } = "";
        public DateTimeOffset LastHitUtc { get; set; }
        public string SessionToken { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public bool HasPos { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double Heading { get; set; }
        public int Health { get; set; }
        public int Armour { get; set; }
        public uint WeaponHash { get; set; }
        public int Seat { get; set; } = -1;
        public uint VehicleNetId { get; set; }
        public int WantedLevel { get; set; }
        public int BucketId { get; set; }
        public bool IsSnet2 { get; set; }
        public uint CachedExtrasSessionId { get; set; }
        /// <summary>What the short movements leave out, and the last movement that said something new.</summary>
        public LivePlayerCard Card { get; set; }
        public byte[] CardBytes { get; set; } = [];
        public Snet2MovementNode? LastMove { get; set; }
        public uint DentedNetId { get; set; }
        public LinkReport Link { get; set; }
        public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
        public ConcurrentDictionary<string, DateTimeOffset> LastFarSyncSent { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset HitWindowStartUtc = DateTimeOffset.UtcNow;
        public int HitsInWindow;
        public DateTimeOffset ChatWindowStartUtc = DateTimeOffset.UtcNow;
        public int ChatsInWindow;
        public DateTimeOffset LookWindowStartUtc = DateTimeOffset.UtcNow;
        public int LooksInWindow;
        public DateTimeOffset BucketWindowStartUtc = DateTimeOffset.UtcNow;
        public int BucketRequestsInWindow;
        public DateTimeOffset AmbWindowStartUtc = DateTimeOffset.UtcNow;
        public int AmbPacketsInWindow;
        public DateTimeOffset AmbHitWindowStartUtc = DateTimeOffset.UtcNow;
        public int AmbHitsInWindow;
        public DateTimeOffset VehDmgWindowStartUtc = DateTimeOffset.UtcNow;
        public int VehDmgInWindow;
        public DateTimeOffset VoiceWindowStartUtc = DateTimeOffset.UtcNow;
        public int VoicePacketsInWindow;
        public DateTimeOffset LastMuteNotifyUtc = DateTimeOffset.MinValue;
    }

    private const int SocketBufferBytes = 4 << 20;
    private readonly ConcurrentDictionary<string, PeerEntry> _peers = new(StringComparer.Ordinal);
    private readonly AreaHostCoordinator _areaHost = new();
    private UdpClient? _udp;
    private WorldSyncService? _worldSync;
    private CancellationTokenSource? _cts;
    private long _packetsForwarded;

    public event Action<string>? Line;
    public AreaHostCoordinator AreaHost => _areaHost;

    public bool IsRunning => _udp is not null && _cts is { IsCancellationRequested: false };
    public int Port { get; private set; }
    /// <summary>Somebody is already in the world, and not only in the loading screen.</summary>
    public bool SomebodyPlays => _peers.Values.Any(p => p.HasPos);
    public int ActivePeers
    {
        get
        {
            PruneStalePeers();
            return _peers.Count;
        }
    }
    public long PacketsForwarded => Interlocked.Read(ref _packetsForwarded);

    public void Start(int port, WorldSyncService? worldSync = null, string? baseDir = null)
    {
        if (IsRunning)
            return;

        Port = port;
        _worldSync = worldSync;
        _peers.Clear();
        _guard = new Security.UdpTrafficGuard();
        _areaHost.Reset();
        ResetAmbientTelemetry();
        Interlocked.Exchange(ref _packetsForwarded, 0);
        InitSnet2(string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir);

        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        Prepare(_udp.Client);
        OpenSix(port);
        OpenPassage(_snet2!);
        _cts = new CancellationTokenSource();
        // Never on the thread that calls. In the panel it is the one of the window, and every repaint stopped the network of all the players.
        UdpClient udp = _udp;
        CancellationToken ct = _cts.Token;
        _ = Task.Run(() => ReceiveLoopAsync(udp, udp, ct));
        if (_six is { } six) _ = Task.Run(() => ReceiveLoopAsync(six, udp, ct));
        _ = Task.Run(() => CleanupAndBroadcastLoopAsync(ct));
        _ = Task.Run(() => AreaHostLoopAsync(ct));
        _ = Task.Run(() => MaintenancePumpSnet2Async(ct));
        _ = Task.Run(() => DeliveryLoopAsync(ct));
        Line?.Invoke(I18n.F("str.log.relay_on_fmt", port));
    }

    public void Stop()
    {
        _cts?.Cancel();
        ClosePassage();
        try { _udp?.Close(); } catch { /* closing */ }
        try { _udp?.Dispose(); } catch { /* closing */ }
        CloseSix();
        _udp = null; _cts?.Dispose(); _cts = null;
        // Who does not come back after a restart would keep the traffic around it, and the car it was driving.
        foreach (PeerEntry gone in _peers.Values)
        {
            if (string.IsNullOrWhiteSpace(gone.PlayerId)) continue;
            ForgetEntityPeer(gone.PlayerId);
            ForgetScriptPeer(gone);
            ForgetLivePeer(gone.PlayerId);
        }
        _peers.Clear(); _baseBuckets.Clear(); _areaHost.Reset(); ResetAmbientTelemetry(); ShutdownSnet2(); _pacer.Clear();
    }

    /// <param name="from">The port that it reads.</param>
    /// <param name="udp">The usual one, which the rest of the relay knows. <see cref="By"/> chooses at the moment of sending.</param>
    private async Task ReceiveLoopAsync(UdpClient from, UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult packet;
            try { packet = await from.ReceiveAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException ex) when (!ct.IsCancellationRequested) { Line?.Invoke($"[udp-relay] socket warn: {ex.Message}"); continue; }
            catch (Exception ex) { if (!ct.IsCancellationRequested) Line?.Invoke($"[udp-relay] receive error: {ex.Message}"); break; }

            if (IsCut(packet.RemoteEndPoint)) continue;
            // One bad packet must never stop the relay for everyone. And one at a time, whichever port it came by.
            try
            {
                await _turn.WaitAsync(ct);
                try { await HandleDatagramAsync(udp, packet.RemoteEndPoint, packet.Buffer, ct); }
                finally { _turn.Release(); }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { LogHandlerError(ex); }
        }
    }

    private async Task ForwardSyncWithScopeAsync(UdpClient udp, PeerEntry sender, byte[] buffer, CancellationToken ct)
    {
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        DateTimeOffset now = DateTimeOffset.UtcNow;

        foreach (var kv in _peers)
        {
            if (kv.Key == sender.Key || kv.Value.BucketId != sender.BucketId) continue;
            if (scope > 0 && IsFar(sender, kv.Value, scope * scope))
            {
                if (kv.Value.LastFarSyncSent.TryGetValue(sender.Key, out DateTimeOffset last) && (now - last).TotalSeconds < 2.0) continue;
                kv.Value.LastFarSyncSent[sender.Key] = now;
            }
            await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private async Task ForwardShotWithinScopeAsync(UdpClient udp, PeerEntry sender, byte[] buffer, CancellationToken ct)
    {
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        foreach (var kv in _peers)
        {
            if (kv.Key == sender.Key || kv.Value.BucketId != sender.BucketId) continue;
            if (scope > 0 && IsFar(sender, kv.Value, scope * scope)) continue;
            await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private PeerEntry? FindPeerByPlayerId(string playerId)
    {
        string id = playerId.Trim();
        foreach (var kv in _peers)
        {
            if (string.Equals(kv.Value.PlayerId, id, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return null;
    }

    private static double DistanceSq(PeerEntry a, PeerEntry b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private async Task SendPacketSafeAsync(UdpClient udp, IPEndPoint ep, byte[] buffer, CancellationToken ct)
    {
        if (IsCut(ep)) return;
        try { await By(udp, ep).SendAsync(buffer, ep, ct); Interlocked.Increment(ref _packetsForwarded); }
        catch { /* Ignore transient peer send errors. */ }
    }

    private async Task ForwardToOtherPeersAsync(UdpClient udp, PeerEntry sender, byte[] buffer, CancellationToken ct)
    {
        foreach (var kv in _peers)
        {
            if (kv.Key != sender.Key && kv.Value.BucketId == sender.BucketId)
                await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private async Task CleanupAndBroadcastLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { break; }

            try
            {
                PruneStalePeers();
                SweepSessions();
                _worldSync?.AdvanceClockIfDue();
                _worldSync?.AdvanceWeatherIfDue();

                if (_worldSync is not null && _udp is { } udp && !_peers.IsEmpty)
                {
                    byte[] stateBytes = Encoding.UTF8.GetBytes($"WORLD:{_worldSync.SerializeCompactState()}");
                    foreach (var kv in _peers)
                        await DeliverPeerDatagramAsync(udp, kv.Value, stateBytes, ct);
                }
            }
            catch (Exception ex) { LogLoopError(ex, ct); }
        }
    }

    public void BroadcastRaw(string packet, bool reliable = false)
    {
        if (!IsRunning || _udp is null || string.IsNullOrWhiteSpace(packet) || _peers.IsEmpty)
            return;

        byte[] bytes = Encoding.UTF8.GetBytes(packet);
        foreach (var kv in _peers)
            _ = DeliverPeerDatagramAsync(_udp, kv.Value, bytes, CancellationToken.None, reliable);
    }

    private void PruneStalePeers()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-60);
        foreach (var kv in _peers)
        {
            if (kv.Value.LastSeenUtc < cutoff && _peers.TryRemove(kv.Key, out var removed))
                ForgetPeer(removed);
        }
    }

    public void Dispose() => Stop();
}
