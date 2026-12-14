using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Multi-bot 3D simulator (up to 16 concurrent simulated players) emitting 20 Hz SYNC v3 packets
/// across foot patrol, autonomous driving, shared passenger boarding, pickup driving, and combat testing.
/// </summary>
public sealed class BotSimulatorService : IDisposable
{
    public const string DefaultBotPlayerId = "scarlett-bot-1";
    public const int MaxActiveBots = 16;

    private sealed class BotWorker
    {
        public required string BotId { get; init; }
        public required int SlotIndex { get; init; }
        public required string Name { get; set; }
        public required BotBehavior Behavior { get; init; }
        public required string VehicleId { get; init; }
        public required string WeaponId { get; set; }
        public required double OrbitRadius { get; init; }
        public required double AngularStep { get; init; }
        public required uint OwnVehicleNetId { get; init; }
        public required int SeatPreference { get; init; }
        public required CancellationTokenSource Cts { get; init; }

        public string ModelHashHex { get; set; } = "0x0";
        public int MorphIndex { get; set; }
        public int OutfitIndex { get; set; }
        public string FollowingPlayerId { get; set; } = "";
        public string LastCoordsSummary { get; set; } = "";
        public int ActiveSeat { get; set; } = -1;
        public uint ActiveVehNetId { get; set; }
        public bool IsDowned { get; set; }
        public long ShootUntilTickMs { get; set; }
        public long PacketsSent;
        public string? PendingControlPacket { get; set; }
    }

    private readonly ConcurrentDictionary<string, BotWorker> _workers = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _spawnGate = new();
    private long _totalPacketsLifetime;

    public bool IsRunning => !_workers.IsEmpty;
    public int ActiveCount => _workers.Count;
    public string BotPlayerId => _workers.TryGetValue(DefaultBotPlayerId, out BotWorker? w)
        ? w.BotId
        : (_workers.Values.FirstOrDefault()?.BotId ?? DefaultBotPlayerId);
    public string BotName => _workers.TryGetValue(DefaultBotPlayerId, out BotWorker? w)
        ? w.Name
        : (_workers.Values.FirstOrDefault()?.Name ?? "ScarlettBot");
    public string FollowingPlayerId => _workers.Values.FirstOrDefault()?.FollowingPlayerId ?? "";
    public string LastCoordsSummary => _workers.Values.FirstOrDefault()?.LastCoordsSummary ?? "";
    public long PacketsSent => _workers.IsEmpty
        ? Interlocked.Read(ref _totalPacketsLifetime)
        : _workers.Values.Sum(w => Interlocked.Read(ref w.PacketsSent));

    public void Start(
        ServerApiHost apiHost,
        ServerConfig config,
        string? customName = null,
        double orbitRadius = 3.8,
        double angularStep = 0.022,
        string? modelHashHex = null)
    {
        StopBot(DefaultBotPlayerId, apiHost);
        SpawnBot(
            apiHost,
            config,
            new BotSpawnRequest(
                customName,
                BotBehavior.FootOrbit,
                "banshee",
                "none",
                orbitRadius,
                angularStep,
                string.IsNullOrWhiteSpace(modelHashHex) ? "0x0" : modelHashHex),
            DefaultBotPlayerId);
    }

    public BotInstanceInfo? SpawnBot(
        ServerApiHost apiHost,
        ServerConfig config,
        BotSpawnRequest req,
        string? fixedBotId = null)
    {
        BotWorker worker;
        lock (_spawnGate)
        {
            if (_workers.Count >= MaxActiveBots && fixedBotId is null)
                return null;

            int slot = fixedBotId is not null ? ParseSlotOrAllocate(fixedBotId) : AllocateFreeSlot();
            if (slot <= 0) return null;

            string botId = fixedBotId ?? $"scarlett-bot-{slot}";
            StopBot(botId, apiHost);

            string cleanName = string.IsNullOrWhiteSpace(req.Name)
                ? (slot == 1 ? "ScarlettBot" : $"ScarlettBot-{slot}")
                : req.Name.Trim();
            cleanName = cleanName.Replace('|', '_').Replace('\r', ' ').Replace('\n', ' ');
            if (cleanName.Length > 28) cleanName = cleanName[..28];

            string weaponId = req.Behavior == BotBehavior.CombatDuel && string.Equals(req.WeaponId, "none", StringComparison.OrdinalIgnoreCase)
                ? "WEAPON_RIFLE_CARBINE"
                : (string.IsNullOrWhiteSpace(req.WeaponId) ? "none" : req.WeaponId.Trim());

            worker = new BotWorker
            {
                BotId = botId,
                SlotIndex = slot,
                Name = cleanName,
                Behavior = req.Behavior,
                VehicleId = string.IsNullOrWhiteSpace(req.VehicleId) ? "banshee" : req.VehicleId.Trim(),
                WeaponId = weaponId,
                OrbitRadius = Math.Clamp(req.OrbitRadius, 2.0, 45.0),
                AngularStep = Math.Clamp(req.AngularStep, 0.005, 0.08),
                ModelHashHex = string.IsNullOrWhiteSpace(req.ModelHashHex) ? "0x0" : req.ModelHashHex.Trim(),
                SeatPreference = Math.Clamp(req.SeatPreference, 1, 3),
                OwnVehicleNetId = 0xB0700000u | (uint)slot,
                Cts = new CancellationTokenSource(),
            };
            _workers[botId] = worker;
        }

        _ = Task.Run(() => RunWorkerLoopAsync(worker, apiHost, config.RelayPort, worker.Cts.Token), worker.Cts.Token);
        return ToInfo(worker);
    }

    public bool StopBot(string botId, ServerApiHost? apiHost = null)
    {
        if (!_workers.TryRemove(botId, out BotWorker? worker))
            return false;

        Interlocked.Add(ref _totalPacketsLifetime, Interlocked.Read(ref worker.PacketsSent));
        worker.Cts.Cancel();
        worker.Cts.Dispose();
        if (apiHost is not null)
        {
            apiHost.UnregisterInternalSession(worker.BotId);
            apiHost.WorldSync.RemoveEntity(worker.BotId);
        }
        return true;
    }

    public void Stop(ServerApiHost? apiHost = null)
    {
        foreach (string id in _workers.Keys.ToArray())
            StopBot(id, apiHost);
    }

    public IReadOnlyList<BotInstanceInfo> GetActiveBots() =>
        _workers.Values.OrderBy(w => w.SlotIndex).Select(ToInfo).ToList();

    public bool TriggerBotEvent(string botId, string eventKind, ServerApiHost apiHost)
    {
        if (!_workers.TryGetValue(botId, out BotWorker? w))
            return false;

        string kind = (eventKind ?? "").Trim().ToLowerInvariant();
        switch (kind)
        {
            case "shoot":
                if (string.Equals(w.WeaponId, "none", StringComparison.OrdinalIgnoreCase))
                    w.WeaponId = "WEAPON_RIFLE_CARBINE";
                w.ShootUntilTickMs = Environment.TickCount64 + 650;
                EntitySyncState? victim = FindTargetHuman(apiHost);
                if (victim is not null)
                    w.PendingControlPacket = $"HIT:{w.BotId}|{victim.PlayerId}|{RageHashHelper.ResolveWeaponHex(w.WeaponId)}|14";
                return true;

            case "downed":
                w.IsDowned = !w.IsDowned;
                apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' downed={w.IsDowned}");
                return true;

            case "outfit":
                w.OutfitIndex = (w.OutfitIndex + 1) % RageHashHelper.OutfitPoolHashes.Length;
                string outfitHex = RageHashHelper.OutfitPoolHashes[w.OutfitIndex];
                w.PendingControlPacket = $"OUTFIT:{w.BotId}|{outfitHex}";
                apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' outfit -> {outfitHex}");
                return true;

            case "morph":
                w.MorphIndex = (w.MorphIndex + 1) % RageHashHelper.MorphPoolHashes.Length;
                w.ModelHashHex = RageHashHelper.MorphPoolHashes[w.MorphIndex];
                apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' morph -> {w.ModelHashHex}");
                return true;

            case "kill":
                EntitySyncState? target = FindTargetHuman(apiHost);
                string victimName = target?.PlayerId ?? "Player";
                apiHost.WorldSync.RecordKill(w.Name, victimName);
                w.PendingControlPacket = $"EVENT:kill|{w.Name}|{victimName}";
                return true;

            default:
                return false;
        }
    }

    private int AllocateFreeSlot()
    {
        for (int s = 1; s <= MaxActiveBots; s++)
        {
            if (!_workers.ContainsKey($"scarlett-bot-{s}"))
                return s;
        }
        return -1;
    }

    private static int ParseSlotOrAllocate(string botId)
    {
        int dash = botId.LastIndexOf('-');
        return dash >= 0 && int.TryParse(botId[(dash + 1)..], out int parsed) && parsed > 0 ? parsed : 1;
    }

    private static BotInstanceInfo ToInfo(BotWorker w) => new(
        w.BotId,
        w.Name,
        w.Behavior,
        w.VehicleId,
        w.WeaponId,
        w.FollowingPlayerId,
        w.LastCoordsSummary,
        Interlocked.Read(ref w.PacketsSent),
        w.IsDowned,
        w.ActiveSeat,
        w.ActiveVehNetId);

    private async Task RunWorkerLoopAsync(BotWorker w, ServerApiHost apiHost, int relayPort, CancellationToken ct)
    {
        string token = apiHost.RegisterInternalSession(w.BotId, w.Name);
        using var udp = new UdpClient();
        udp.Connect("127.0.0.1", relayPort);

        byte[] helloBytes = Encoding.UTF8.GetBytes($"HELLO:{token}");
        try { await udp.SendAsync(helloBytes, helloBytes.Length); } catch { /* ignore */ }
        apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' ({w.BotId}, {w.Behavior}) -> UDP :{relayPort}");

        double angle = (w.SlotIndex - 1) * (Math.PI * 0.45);
        long tick = 0;
        long nextDuelShotMs = Environment.TickCount64 + 2200;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (tick > 0 && tick % 200 == 0)
                    await udp.SendAsync(helloBytes, helloBytes.Length);

                string? ctrl = w.PendingControlPacket;
                if (ctrl is not null)
                {
                    w.PendingControlPacket = null;
                    byte[] cb = Encoding.UTF8.GetBytes(ctrl);
                    await udp.SendAsync(cb, cb.Length);
                }

                string pkt = BuildNextTickPacket(w, apiHost, ref angle, ref nextDuelShotMs, tick);
                byte[] bytes = Encoding.UTF8.GetBytes(pkt);
                await udp.SendAsync(bytes, bytes.Length);
                Interlocked.Increment(ref w.PacketsSent);
                tick++;

                await Task.Delay(50, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                apiHost.EmitLog("WARN", "bot", $"Bot '{w.Name}' warn: {ex.Message}");
                try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
            }
        }

        apiHost.UnregisterInternalSession(w.BotId);
        apiHost.WorldSync.RemoveEntity(w.BotId);
        apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' detenido.");
    }

    private static string BuildNextTickPacket(
        BotWorker w,
        ServerApiHost apiHost,
        ref double angle,
        ref long nextDuelShotMs,
        long tick)
    {
        (double ax, double ay, double az, string targetId, EntitySyncState? human) = ResolveAnchor(apiHost);
        w.FollowingPlayerId = targetId;

        double radius = w.Behavior is BotBehavior.DriveVehicle or BotBehavior.PickupDriver
            ? Math.Max(12.0, w.OrbitRadius)
            : w.OrbitRadius;

        double x = ax, y = ay, z = az, hdg = 0, vx = 0, vy = 0;
        int seat = -1;
        uint vehNetId = 0;
        string vehHex = "0x0";
        long nowMs = Environment.TickCount64;

        if (w.Behavior == BotBehavior.RidePlayerVehicle && human is { VehicleNetId: > 0 } && !string.IsNullOrWhiteSpace(human.VehicleModel))
        {
            seat = w.SeatPreference;
            vehNetId = human.VehicleNetId;
            vehHex = RageHashHelper.ResolveVehicleHex(human.VehicleModel);
            hdg = human.Heading;
        }
        else if (w.Behavior == BotBehavior.PickupDriver)
        {
            vehHex = RageHashHelper.ResolveVehicleHex(w.VehicleId);
            vehNetId = w.OwnVehicleNetId;
            seat = 0;
            bool humanBoarded = human is not null && human.VehicleNetId == vehNetId;
            if (humanBoarded)
            {
                angle = (angle + Math.Max(0.014, w.AngularStep)) % (Math.PI * 2.0);
                double cruiseR = Math.Max(26.0, radius);
                x = ax + Math.Cos(angle) * cruiseR;
                y = ay + Math.Sin(angle) * cruiseR;
                vx = -Math.Sin(angle) * 14.0;
                vy = Math.Cos(angle) * 14.0;
                hdg = Math.Atan2(-vx, vy);
                if (hdg < 0) hdg += Math.PI * 2.0;
            }
            else
            {
                x = ax + Math.Max(7.0, w.OrbitRadius + 2.0);
                y = ay + (w.SlotIndex - 1) * 4.0;
                hdg = Math.PI * 0.5;
            }
        }
        else
        {
            angle = (angle + w.AngularStep) % (Math.PI * 2.0);
            x = ax + Math.Cos(angle) * radius;
            y = ay + Math.Sin(angle) * radius;
            double speedMul = w.Behavior == BotBehavior.DriveVehicle ? 16.0 : 3.2;
            vx = -Math.Sin(angle) * speedMul;
            vy = Math.Cos(angle) * speedMul;
            hdg = Math.Atan2(-vx, vy);
            if (hdg < 0) hdg += Math.PI * 2.0;
            if (w.Behavior == BotBehavior.DriveVehicle)
            {
                seat = 0;
                vehHex = RageHashHelper.ResolveVehicleHex(w.VehicleId);
                vehNetId = w.OwnVehicleNetId;
            }
        }

        if (w.Behavior == BotBehavior.CombatDuel && !w.IsDowned && human is not null && nowMs >= nextDuelShotMs)
        {
            nextDuelShotMs = nowMs + 2600;
            w.ShootUntilTickMs = nowMs + 420;
            w.PendingControlPacket ??= $"HIT:{w.BotId}|{human.PlayerId}|{RageHashHelper.ResolveWeaponHex(w.WeaponId)}|10";
        }

        w.ActiveSeat = seat;
        w.ActiveVehNetId = vehNetId;
        w.LastCoordsSummary = string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", x, y, z);

        int hp = w.IsDowned ? 0 : 200;
        bool shooting = !w.IsDowned && nowMs <= w.ShootUntilTickMs;
        return RageHashHelper.BuildSyncV3Packet(
            w.BotId, x, y, z, hdg, vehHex, w.ModelHashHex, w.Name,
            tick * 50, vx, vy, seat, vehNetId,
            RageHashHelper.ResolveWeaponHex(w.WeaponId), hp, shooting, 50);
    }

    private static EntitySyncState? FindTargetHuman(ServerApiHost apiHost) =>
        apiHost.WorldSync.GetSnapshot().Entities.FirstOrDefault(
            e => !e.PlayerId.StartsWith("scarlett-bot-", StringComparison.OrdinalIgnoreCase));

    private static (double X, double Y, double Z, string TargetId, EntitySyncState? Human) ResolveAnchor(ServerApiHost apiHost)
    {
        EntitySyncState? human = FindTargetHuman(apiHost);
        if (human is not null)
            return (human.X, human.Y, human.Z, human.PlayerId, human);

        WaypointEntry? wp = apiHost.World.GetWaypoints().FirstOrDefault();
        if (wp is not null)
            return (wp.X, wp.Y, wp.Z, wp.Name, null);

        return (0.0, 0.0, 20.0, "origin", null);
    }

    public void Dispose() => Stop();
}
