using System.Collections.Concurrent;
using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Multi-bot 3D simulator (up to 16 concurrent simulated players) emitting 20 Hz SYNC v3 packets
/// across foot patrol, autonomous driving, shared passenger boarding, pickup driving, and combat testing.
/// </summary>
public sealed partial class BotSimulatorService : IDisposable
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
        public required BotEntityDriver Driver { get; init; }
        /// <summary>Where the player has driven, for the ones that go behind.</summary>
        public BotTrail Trail { get; } = new();
        public TrailFollower Follower { get; } = new();
        /// <summary>Where the player has walked.</summary>
        public BotTrail Path { get; } = new(25);
        public BotWalker Walker { get; } = new();
        public RoadDriver Drive { get; } = new();
        /// <summary>
        /// Asked to the server itself. The bot learns it one message later, and a car of the previous system
        /// during that time would be seen as a duplicate.
        /// </summary>
        public bool RegistryOn { get; set; }
        /// <summary>The car already has a place. False while it waits for one.</summary>
        public bool Settled { get; set; }
        /// <summary>It already had to change place once: the next time it waits for the player to stop.</summary>
        public bool Moved { get; set; }
        public bool Told { get; set; }
        public TrailPoint StillAt { get; set; }
        public long StillSinceMs { get; set; }
        public TrailPoint LastAt { get; set; }
        public long StartedMs { get; } = Environment.TickCount64;
        public long NextDuelShotMs { get; set; } = Environment.TickCount64 + 2200;
        public ulong RegisteredModel { get; set; }
        public long PhaseSinceMs { get; set; }
        public TrailPoint Center { get; set; }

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
        /// <summary>The movement of the double, which is the one of the player and has more in it than the usual text.</summary>
        public Snet2Tlv? Exact { get; set; }
        public BotReplay? Replay { get; init; }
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

    public static bool IsBotId(string playerId) => playerId.StartsWith("scarlett-bot", StringComparison.OrdinalIgnoreCase);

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
                OrbitRadius = Math.Clamp(req.OrbitRadius, req.Behavior == BotBehavior.Double ? 1.0 : 2.0, 45.0),
                AngularStep = Math.Clamp(req.AngularStep, 0.005, 0.08),
                ModelHashHex = string.IsNullOrWhiteSpace(req.ModelHashHex) ? "0x0" : req.ModelHashHex.Trim(),
                SeatPreference = Math.Clamp(req.SeatPreference, 1, 3),
                OwnVehicleNetId = 0xB0700000u | (uint)slot,
                Cts = new CancellationTokenSource(),
                Driver = new BotEntityDriver(botId, cleanName, text => apiHost.EmitLog("INFO", "bot", text)),
                Replay = req.Replay,
            };
            _workers[botId] = worker;
        }

        CancellationToken stop = worker.Cts.Token;  // now: the source may be gone when the loop begins
        _ = Task.Run(() => RunWorkerAsync(worker, apiHost, config.RelayPort, stop), stop);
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
                apiHost.UdpRelay?.BroadcastRaw($"EVENT:kill|{w.Name}|{victimName}");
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

    /// <summary>The whole life of a bot. What fails before its first packet is said, once, and it begins again.</summary>
    private async Task RunWorkerAsync(BotWorker w, ServerApiHost apiHost, int relayPort, CancellationToken ct)
    {
        string said = "";
        while (!ct.IsCancellationRequested)
        {
            try { await RunWorkerLoopAsync(w, apiHost, relayPort, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (said != ex.Message) apiHost.EmitLog("WARN", "bot", $"Bot '{w.Name}' could not begin, it tries again: {ex.Message}");
                said = ex.Message;
            }
            try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
        }

        // Another one may have its name by now: then the session and the place in the world are of that one.
        lock (_spawnGate)
        {
            if (!_workers.TryGetValue(w.BotId, out BotWorker? now) || ReferenceEquals(now, w))
            {
                apiHost.UnregisterInternalSession(w.BotId);
                apiHost.WorldSync.RemoveEntity(w.BotId);
            }
        }
        apiHost.EmitLog("INFO", "bot", I18n.F("str.log.bot_gone_fmt", w.Name));
    }

    private async Task RunWorkerLoopAsync(BotWorker w, ServerApiHost apiHost, int relayPort, CancellationToken ct)
    {
        (byte[] seed, byte[] pub) = Snet2Ed25519.GenerateKeyPair();
        string token = apiHost.RegisterInternalSession(w.BotId, w.Name, pub);
        using var link = new Snet2UdpClient(relayPort, w.BotId, token, seed);
        apiHost.EmitLog("INFO", "bot", $"Bot '{w.Name}' ({w.BotId}, {w.Behavior}) -> UDP :{relayPort}");

        long lastStepMs = Environment.TickCount64;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if ((!link.IsConnected || Environment.TickCount64 - link.LastReceivedMs > 15_000)
                    && !await link.ConnectAsync(TimeSpan.FromSeconds(2), ct))
                    continue;

                string? ctrl = w.PendingControlPacket;
                if (ctrl is not null)
                {
                    w.PendingControlPacket = null;
                    await link.SendTextAsync(ctrl, ct);
                }

                long nowMs = Environment.TickCount64;
                w.Driver.Read(link, nowMs);
                string pkt = BuildTickPacket(w, apiHost, nowMs, Math.Clamp((nowMs - lastStepMs) / 1000.0, 0.01, 0.25));
                lastStepMs = nowMs;
                if (w.Exact is { } exact) await link.SendAsync(exact, ct);
                else await link.SendTextAsync(pkt, ct);
                await link.SendAsync(w.Driver.Entities.Step(nowMs), ct);
                await link.SendAsync(w.Driver.Double.Step(), ct);
                Interlocked.Increment(ref w.PacketsSent);

                await RestAsync(w, link, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                apiHost.EmitLog("WARN", "bot", $"Bot '{w.Name}' warn: {ex.Message}");
                try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
            }
        }
    }

    public void Dispose() => Stop();
}
