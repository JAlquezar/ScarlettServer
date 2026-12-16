using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Original zero-dependency async UDP peer relay and real-time sync loop built for ScarlettServer.
/// Supports HELLO:&lt;token&gt;, PING -> PONG:&lt;ms&gt;, SYNC:&lt;playerId&gt;|&lt;x&gt;|&lt;y&gt;|&lt;z&gt;|&lt;hdg&gt;|&lt;veh&gt;,
/// periodic WORLD:{json} environment broadcasts, and peer-to-peer datagram forwarding.
/// </summary>
public sealed partial class ScarlettUdpRelay : IDisposable
{
    private sealed class PeerEntry
    {
        public required IPEndPoint EndPoint { get; set; }
        public string SessionToken { get; set; } = "";
        public string PlayerId { get; set; } = "";
        public bool HasPos { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public int Seat { get; set; } = -1;
        public uint VehicleNetId { get; set; }
        public int BucketId { get; set; }
        public bool IsSnet2 { get; set; }
        public uint CachedExtrasSessionId { get; set; }
        public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
        public ConcurrentDictionary<string, DateTimeOffset> LastFarSyncSent { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset HitWindowStartUtc { get; set; } = DateTimeOffset.UtcNow;
        public int HitsInWindow { get; set; }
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

    private readonly ConcurrentDictionary<string, PeerEntry> _peers = new(StringComparer.Ordinal);
    private readonly AreaHostCoordinator _areaHost = new();
    private EntityRegistry? _entityRegistry;
    private UdpClient? _udp;
    private WorldSyncService? _worldSync;
    private CancellationTokenSource? _cts;
    private long _packetsForwarded;

    public event Action<string>? Line;
    public AreaHostCoordinator AreaHost => _areaHost;
    public EntityRegistry? EntityRegistry => _entityRegistry;
    public EntityRegistryOptions EntityOptions { get; set; } = new();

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

    public void Start(int port, WorldSyncService? worldSync = null, string? baseDir = null)
    {
        if (IsRunning)
            return;

        Port = port;
        _worldSync = worldSync;
        _peers.Clear();
        _areaHost.Reset();
        ResetAmbientTelemetry();
        Interlocked.Exchange(ref _packetsForwarded, 0);
        InitSnet2(string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir);
        _entityRegistry = new EntityRegistry(EntityOptions)
        {
            Log = line => _entityLogLines.Enqueue(line),
        };

        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        if (OperatingSystem.IsWindows())
        {
            try { _udp.Client.IOControl((IOControlCode)(-1744830452), new byte[4], null); } catch { /* Windows only */ }
        }
        _cts = new CancellationTokenSource();
        _ = ReceiveLoopAsync(_udp, _cts.Token);
        _ = CleanupAndBroadcastLoopAsync(_cts.Token);
        _ = AreaHostLoopAsync(_cts.Token);
        _ = EntityLoopAsync(_cts.Token);
        _ = MaintenancePumpSnet2Async(_cts.Token);
        Line?.Invoke($"[udp-relay] Scarlett SNET2+UDP activo en 0.0.0.0:{port}");
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _udp?.Close(); } catch { /* closing */ }
        try { _udp?.Dispose(); } catch { /* closing */ }
        _udp = null; _cts?.Dispose(); _cts = null; _peers.Clear(); _areaHost.Reset(); _entityRegistry = null; ResetAmbientTelemetry(); ShutdownSnet2();
    }

    private async Task ReceiveLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult packet;
            try { packet = await udp.ReceiveAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException ex) when (!ct.IsCancellationRequested) { Line?.Invoke($"[udp-relay] socket warn: {ex.Message}"); continue; }
            catch (Exception ex) { if (!ct.IsCancellationRequested) Line?.Invoke($"[udp-relay] receive error: {ex.Message}"); break; }

            if (ScarlettServer.Services.Net.Snet2Wire.IsSnet2Packet(packet.Buffer))
            {
                await HandleSnet2DatagramAsync(udp, packet.RemoteEndPoint, packet.Buffer, ct);
                continue;
            }

            string senderKey = packet.RemoteEndPoint.ToString();
            if (IsControlPacket(packet.Buffer, out string ctrlKind, out string payload))
            {
                if (await DispatchControlPacketAsync(udp, senderKey, packet.RemoteEndPoint, ctrlKind, payload, packet.Buffer, ct))
                    continue;
            }

            if (_peers.TryGetValue(senderKey, out PeerEntry? sender))
                sender.LastSeenUtc = DateTimeOffset.UtcNow;

            await ForwardToOtherPeersAsync(udp, senderKey, packet.Buffer, ct);
        }
    }

    private async Task<bool> DispatchControlPacketAsync(
        UdpClient udp, string senderKey, IPEndPoint remoteEp, string ctrlKind, string payload, byte[] rawBytes, CancellationToken ct)
    {
        if (ctrlKind == "HELLO")
        {
            bool isNew = !_peers.ContainsKey(senderKey);
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            _peers.AddOrUpdate(
                senderKey,
                _ => new PeerEntry { EndPoint = remoteEp, SessionToken = payload, LastSeenUtc = nowUtc },
                (_, cur) => { cur.EndPoint = remoteEp; cur.SessionToken = payload; cur.LastSeenUtc = nowUtc; return cur; });
            if (isNew) Line?.Invoke($"[udp-relay] peer registrado: {senderKey}");
            byte[] ack = Encoding.UTF8.GetBytes($"WELCOME:{_peers.Count}");
            try { await udp.SendAsync(ack, remoteEp, ct); } catch { /* ignore */ }
            await SendCachedOutfitsToPeerAsync(udp, remoteEp, ct);
            return true;
        }
        if (ctrlKind == "PING")
        {
            if (_peers.TryGetValue(senderKey, out PeerEntry? p)) p.LastSeenUtc = DateTimeOffset.UtcNow;
            byte[] pong = Encoding.UTF8.GetBytes($"PONG:{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            try { await udp.SendAsync(pong, remoteEp, ct); } catch { /* ignore */ }
            return true;
        }
        if (ctrlKind == "SYNC") { HandleSyncPacket(senderKey, remoteEp, payload); await ForwardSyncWithScopeAsync(udp, senderKey, rawBytes, ct); return true; }
        if (ctrlKind == "SHOT") { await ForwardShotWithinScopeAsync(udp, senderKey, rawBytes, ct); return true; }
        if (ctrlKind == "HIT") { await HandleHitPacketAsync(udp, senderKey, payload, ct); return true; }
        if (ctrlKind == "REVIVE") { await HandleRevivePacketAsync(udp, senderKey, payload, ct); return true; }
        if (ctrlKind == "VOICE") { await HandleVoicePacketAsync(udp, senderKey, payload, rawBytes, ct); return true; }
        if (ctrlKind is "AMB_VEH" or "AMB_PED" or "AMB_HIT" or "AMB_CLAIM" or "VEHDMG")
        {
            await HandleAmbientOrDamagePacketAsync(udp, senderKey, ctrlKind, payload, rawBytes, ct);
            return true;
        }
        if (ctrlKind == "CHAT") Line?.Invoke($"[chat] {payload.Replace('|', ':')}");
        else if (ctrlKind == "EVENT") { Line?.Invoke($"[event] {payload.Replace('|', ' ')}"); HandleEventControl(payload); }
        else if (ctrlKind == "OUTFIT") CacheOutfitPacket(payload, rawBytes);
        else if (ctrlKind == "VEH_LOOK") { await HandleVehLookPacketAsync(udp, senderKey, payload, rawBytes, ct); return true; }
        return false;
    }

    private void HandleSyncPacket(string senderKey, IPEndPoint remoteEp, string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return;

        string[] parts = payload.Split('|');
        if (parts.Length < 4 || string.IsNullOrWhiteSpace(parts[0]))
            return;

        if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
            || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
        {
            return;
        }

        string playerId = parts[0].Trim();
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
        foreach (var kv in _peers)
        {
            if (kv.Key != senderKey &&
                string.Equals(kv.Value.PlayerId, playerId, StringComparison.Ordinal) &&
                (nowUtc - kv.Value.LastSeenUtc).TotalSeconds > 5.0)
                _peers.TryRemove(kv.Key, out _);
        }

        PeerEntry sender = _peers.GetOrAdd(senderKey, _ => new PeerEntry { EndPoint = remoteEp });
        sender.PlayerId = playerId;
        sender.X = x;
        sender.Y = y;
        sender.Z = z;
        sender.HasPos = true;
        sender.LastSeenUtc = nowUtc;

        double heading = parts.Length >= 5 && double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double h) ? h : 0;
        string vehicle = parts.Length >= 6 ? parts[5] : "";
        (int seat, uint vehNetId) = WorldSyncService.ParseSeatAndNetId(parts);
        sender.Seat = seat;
        sender.VehicleNetId = vehNetId;
        RecordLegacySyncSecurity(sender, parts, x, y, z, vehicle, seat, vehNetId);
        _worldSync?.UpsertEntityState(parts[0], x, y, z, heading, vehicle, 0, seat, vehNetId);
    }

    private async Task ForwardSyncWithScopeAsync(UdpClient udp, string senderKey, byte[] buffer, CancellationToken ct)
    {
        _peers.TryGetValue(senderKey, out PeerEntry? sender);
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        DateTimeOffset now = DateTimeOffset.UtcNow;

        int senderBucket = sender?.BucketId ?? 0;
        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey || kv.Value.BucketId != senderBucket) continue;
            if (scope > 0 && sender is { HasPos: true } && kv.Value.HasPos && DistanceSq(sender, kv.Value) > scope * scope)
            {
                if (kv.Value.LastFarSyncSent.TryGetValue(senderKey, out DateTimeOffset last) && (now - last).TotalSeconds < 2.0) continue;
                kv.Value.LastFarSyncSent[senderKey] = now;
            }
            await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private async Task ForwardShotWithinScopeAsync(UdpClient udp, string senderKey, byte[] buffer, CancellationToken ct)
    {
        if (!_peers.TryGetValue(senderKey, out PeerEntry? sender)) return;
        sender.LastSeenUtc = DateTimeOffset.UtcNow;
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey || kv.Value.BucketId != sender.BucketId) continue;
            if (scope > 0 && sender.HasPos && kv.Value.HasPos && DistanceSq(sender, kv.Value) > scope * scope) continue;
            await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private async Task HandleHitPacketAsync(UdpClient udp, string senderKey, string payload, CancellationToken ct)
    {
        if (!(_worldSync?.IsPvpAllowed ?? true))
            return;

        _peers.TryGetValue(senderKey, out PeerEntry? sender);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (sender is not null)
        {
            sender.LastSeenUtc = now;
            if ((now - sender.HitWindowStartUtc).TotalSeconds >= 1.0)
            {
                sender.HitWindowStartUtc = now;
                sender.HitsInWindow = 0;
            }
            if (++sender.HitsInWindow > 12) return;
        }

        string[] parts = payload.Split('|');
        if (parts.Length < 4 || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawDmg))
            return;

        int damage = Math.Clamp(rawDmg, 1, 200);
        PeerEntry? victim = FindPeerByPlayerId(parts[1]);
        if (!ValidateHitWithLagCompensation(sender, victim, parts[0].Trim(), parts[1].Trim(), damage))
            return;

        byte[] clean = Encoding.UTF8.GetBytes($"HIT:{parts[0].Trim()}|{parts[1].Trim()}|{parts[2].Trim()}|{damage}");
        if (victim is not null && (sender is null || victim.BucketId == sender.BucketId))
            await DeliverPeerDatagramAsync(udp, victim, clean, ct);
        else if (victim is null)
            await ForwardToOtherPeersAsync(udp, senderKey, clean, ct);
        Line?.Invoke($"[hit] {parts[0].Trim()} -> {parts[1].Trim()} ({damage}, {parts[2].Trim()})");
    }

    private void HandleEventControl(string payload)
    {
        if (_worldSync is null || string.IsNullOrWhiteSpace(payload)) return;
        string[] parts = payload.Split('|');
        if (parts.Length >= 3 && string.Equals(parts[0], "kill", StringComparison.OrdinalIgnoreCase))
            _worldSync.RecordKill(parts[1], parts[2]);
    }

    private async Task HandleRevivePacketAsync(UdpClient udp, string senderKey, string payload, CancellationToken ct)
    {
        string[] parts = payload.Split('|');
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            return;

        _peers.TryGetValue(senderKey, out PeerEntry? rescuer);
        PeerEntry? target = FindPeerByPlayerId(parts[1]);
        if (rescuer is { HasPos: true } && target is { HasPos: true } && DistanceSq(rescuer, target) > 15.0 * 15.0)
            return;

        byte[] clean = Encoding.UTF8.GetBytes($"REVIVE:{parts[0].Trim()}|{parts[1].Trim()}");
        if (target is not null && (rescuer is null || target.BucketId == rescuer.BucketId))
            await DeliverPeerDatagramAsync(udp, target, clean, ct);
        else if (target is null)
            await ForwardToOtherPeersAsync(udp, senderKey, clean, ct);
        Line?.Invoke($"[revive] {parts[0].Trim()} -> {parts[1].Trim()}");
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
        try { await udp.SendAsync(buffer, ep, ct); Interlocked.Increment(ref _packetsForwarded); }
        catch { /* Ignore transient peer send errors. */ }
    }

    private async Task ForwardToOtherPeersAsync(UdpClient udp, string senderKey, byte[] buffer, CancellationToken ct)
    {
        int bucket = _peers.TryGetValue(senderKey, out PeerEntry? s) ? s.BucketId : 0;
        foreach (var kv in _peers)
        {
            if (kv.Key != senderKey && kv.Value.BucketId == bucket)
                await DeliverPeerDatagramAsync(udp, kv.Value, buffer, ct);
        }
    }

    private async Task CleanupAndBroadcastLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { break; }

            PruneStalePeers();
            _snet2?.RemoveStaleSessions(TimeSpan.FromSeconds(20), DateTimeOffset.UtcNow);
            _worldSync?.AdvanceClockIfDue();

            if (_worldSync is not null && _udp is not null && !_peers.IsEmpty)
            {
                byte[] stateBytes = Encoding.UTF8.GetBytes($"WORLD:{_worldSync.SerializeCompactState()}");
                foreach (var kv in _peers)
                    await DeliverPeerDatagramAsync(_udp, kv.Value, stateBytes, ct);
            }
        }
    }

    public void BroadcastRaw(string packet)
    {
        if (!IsRunning || _udp is null || string.IsNullOrWhiteSpace(packet) || _peers.IsEmpty)
            return;

        byte[] bytes = Encoding.UTF8.GetBytes(packet);
        foreach (var kv in _peers)
            _ = DeliverPeerDatagramAsync(_udp, kv.Value, bytes, CancellationToken.None);
    }

    private void PruneStalePeers()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-20);
        foreach (var kv in _peers)
        {
            if (kv.Value.LastSeenUtc < cutoff && _peers.TryRemove(kv.Key, out var removed))
            {
                RemoveCachedOutfitIfOrphaned(removed.PlayerId);
                AntiCheat.RemovePlayer(removed.PlayerId);
                LagComp.RemovePlayer(removed.PlayerId);
                if (_entityRegistry is not null)
                {
                    EntityOutboundBatch batch = _entityRegistry.RemovePeer(removed.PlayerId, Environment.TickCount64);
                    DispatchEntityBatch(batch);
                }
            }
        }
    }

    public void Dispose() => Stop();
}
