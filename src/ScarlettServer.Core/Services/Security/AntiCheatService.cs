namespace ScarlettServer.Services.Security;

/// <summary>
/// Clean-room Anti-Cheat v2: separated OnFoot/GroundVehicle/Air speed envelopes,
/// exit-only 2s vehicle grace, PendingSnapBack exemption for server TP/respawn/Creator,
/// per-vehicle movement timestamps, parked-vehicle observer protection (&lt;=160m), and anti-godmode.
/// </summary>
public sealed class AntiCheatService
{
    private static readonly HashSet<string> AirVehicleNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "lazer", "buzzard", "buzzard2", "maverick", "polmav", "frogger", "savage", "hydra",
        "hunter", "akula", "cargobob", "valkyrie", "sparrow", "seasparrow", "dodo", "luxor",
        "shamal", "velum", "titan", "besra", "molotok", "pyro", "starling", "rogue",
    };

    private sealed class PlayerAcState
    {
        public string PlayerId = "";
        public bool HasPos;
        public double X, Y, Z;
        public DateTimeOffset LastPosUtc;
        public bool WasInVehicle;
        public uint LastVehicleNetId;
        public DateTimeOffset ExitGraceUntilUtc = DateTimeOffset.MinValue;
        public bool WasDead;
        public DateTimeOffset RespawnGraceUntilUtc = DateTimeOffset.MinValue;
        public bool HasPendingSnapBack;
        public double SnapX, SnapY, SnapZ;
        public DateTimeOffset SnapExpiresUtc = DateTimeOffset.MinValue;
        public bool ServerGodmode;
        public int LastTotalHp = -1;
        public int AbsorbedHits;
        public DateTimeOffset LastHitUtc = DateTimeOffset.MinValue;
        public int Strikes;
    }

    private sealed class VehicleTimestampState
    {
        public double X, Y, Z;
        public DateTimeOffset UpdatedUtc;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, PlayerAcState> _players = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, VehicleTimestampState> _vehicles = new();
    private readonly Queue<AntiCheatViolation> _violations = new();

    public AntiCheatPolicy Policy { get; private set; }
    public bool Enabled { get; set; } = true;
    public long TotalChecks { get; private set; }
    public long TotalViolations { get; private set; }

    public AntiCheatService(AntiCheatPolicy? policy = null)
    {
        Policy = policy ?? new AntiCheatPolicy();
    }

    public void UpdatePolicy(bool enabled, int strikeKickThreshold)
    {
        lock (_gate)
        {
            Enabled = enabled;
            Policy = Policy with { StrikeKickThreshold = Math.Clamp(strikeKickThreshold, 1, 50) };
        }
    }

    public void RegisterServerTeleport(string playerId, double x, double y, double z, string reason = "server", DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            st.HasPendingSnapBack = true;
            st.SnapX = x;
            st.SnapY = y;
            st.SnapZ = z;
            st.SnapExpiresUtc = now.AddSeconds(Policy.SnapBackGraceSeconds);
            st.ExitGraceUntilUtc = now.AddSeconds(Policy.ExitVehicleGraceSeconds);
        }
    }

    /// <summary>For so many milliseconds this player may appear anywhere.</summary>
    public void AllowJumps(string playerId, int ms, DateTimeOffset? nowUtc = null)
    {
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            DateTimeOffset until = (nowUtc ?? DateTimeOffset.UtcNow).AddMilliseconds(ms);
            if (until > st.RespawnGraceUntilUtc) st.RespawnGraceUntilUtc = until;
        }
    }

    public void SetServerGodmode(string playerId, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            st.ServerGodmode = enabled;
            if (enabled) st.AbsorbedHits = 0;
        }
    }

    public MovementCheckResult EvaluateMovement(
        string playerId,
        double x,
        double y,
        double z,
        uint vehNetId,
        int seat,
        string? vehModel,
        bool isAirVehicle = false,
        DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return new MovementCheckResult(true, "ignored", 0, 0, false, false, 0);

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        string cleanModel = (vehModel ?? string.Empty).Trim();
        bool hasVehModel = cleanModel.Length > 0
            && !cleanModel.Equals("0", StringComparison.OrdinalIgnoreCase)
            && !cleanModel.Equals("none", StringComparison.OrdinalIgnoreCase);
        bool inVehicle = vehNetId != 0 || seat >= 0 || hasVehModel;

        lock (_gate)
        {
            TotalChecks++;
            PlayerAcState st = GetOrAddUnlocked(playerId);

            // Exit-only vehicle grace: granted strictly on Vehicle -> OnFoot transition.
            if (st.WasInVehicle && !inVehicle)
                st.ExitGraceUntilUtc = now.AddSeconds(Policy.ExitVehicleGraceSeconds);

            bool usedExitGrace = !inVehicle && now <= st.ExitGraceUntilUtc;

            if (!st.HasPos)
            {
                CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                return new MovementCheckResult(true, "initial", 0, 0, usedExitGrace, false, st.Strikes);
            }

            // PendingSnapBack: server-initiated TP / spawn / CharacterStudio must never incur strikes.
            if (st.HasPendingSnapBack && now <= st.SnapExpiresUtc)
            {
                double snapDist = Distance(x, y, z, st.SnapX, st.SnapY, st.SnapZ);
                if (snapDist <= 45.0)
                {
                    st.HasPendingSnapBack = false;
                    CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                    return new MovementCheckResult(true, "pending_snapback", 0, 0, false, true, st.Strikes);
                }

                // In-flight packet predating server teleport arrival: keep PendingSnapBack alive.
                CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                return new MovementCheckResult(true, "awaiting_snapback", 0, 0, false, false, st.Strikes);
            }
            else if (st.HasPendingSnapBack && now > st.SnapExpiresUtc)
            {
                st.HasPendingSnapBack = false;
            }

            if (!Enabled)
            {
                CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                return new MovementCheckResult(true, "disabled", 0, 0, usedExitGrace, false, st.Strikes);
            }

            if (now <= st.RespawnGraceUntilUtc)
            {
                CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                return new MovementCheckResult(true, "respawn_grace", 0, 0, usedExitGrace, false, st.Strikes);
            }

            // Per-vehicle timestamp check when inside a shared/known vehicle.
            double dt;
            double dist;
            if (inVehicle && vehNetId != 0 && _vehicles.TryGetValue(vehNetId, out VehicleTimestampState? vs))
            {
                dt = Math.Max(0.05, (now - vs.UpdatedUtc).TotalSeconds);
                dist = Distance(x, y, z, vs.X, vs.Y, vs.Z);
            }
            else
            {
                dt = Math.Max(0.05, (now - st.LastPosUtc).TotalSeconds);
                dist = Distance(x, y, z, st.X, st.Y, st.Z);
            }

            double speed = dist / dt;
            double limit = ResolveEnvelopeLimit(inVehicle, isAirVehicle, vehModel);

            // Brief extra tolerance strictly after leaving a vehicle (e.g. parachute/ragdoll momentum).
            if (usedExitGrace)
                limit = Math.Max(limit, Policy.MaxGroundVehicleSpeedMps);

            // Allow instantaneous vehicle swap / passenger boarding without teleport strike when delta is short hop.
            if (inVehicle && !st.WasInVehicle && dist <= 18.0)
            {
                CommitPosition(st, x, y, z, now, inVehicle, vehNetId);
                return new MovementCheckResult(true, "vehicle_board", speed, limit, false, false, st.Strikes);
            }

            CommitPosition(st, x, y, z, now, inVehicle, vehNetId);

            // Tolerate micro-jitter bursts when total step is < 6 m on foot or < 15 m in vehicle.
            double minSuspiciousStep = inVehicle ? 15.0 : 6.0;
            if (speed > limit * 1.20 && dist > minSuspiciousStep)
            {
                st.Strikes++;
                RecordViolationUnlocked(st.PlayerId, inVehicle ? "vehicle_speed" : "onfoot_speed",
                    $"v={speed:0.0}m/s limit={limit:0.0}m/s dist={dist:0.0}m dt={dt:0.00}s", speed, limit, st.Strikes, now);
                return new MovementCheckResult(false, "speed_exceeded", speed, limit, usedExitGrace, false, st.Strikes);
            }

            return new MovementCheckResult(true, "ok", speed, limit, usedExitGrace, false, st.Strikes);
        }
    }

    public bool IsParkedVehicleProtected(
        uint vehNetId,
        double vehX,
        double vehY,
        double vehZ,
        int bucketId,
        IReadOnlyList<(string PlayerId, double X, double Y, double Z, int BucketId)> observers,
        out int nearbyCount)
    {
        double maxSq = Policy.ParkedObserverProtectMeters * Policy.ParkedObserverProtectMeters;
        int count = 0;
        foreach (var obs in observers)
        {
            if (obs.BucketId != bucketId) continue;
            double dx = obs.X - vehX, dy = obs.Y - vehY, dz = obs.Z - vehZ;
            if (dx * dx + dy * dy + dz * dz <= maxSq)
                count++;
        }
        nearbyCount = count;
        return count > 0;
    }

    public bool CanApplyVehicleDamage(
        string senderId,
        double sx,
        double sy,
        double sz,
        int senderBucket,
        uint vehNetId,
        int vehBucket,
        double vx,
        double vy,
        double vz,
        bool hasKnownVehPos)
    {
        if (senderBucket != vehBucket)
            return false;
        if (!hasKnownVehPos)
            return true;

        double maxDist = Policy.ParkedObserverProtectMeters + 40.0;
        double dx = sx - vx, dy = sy - vy, dz = sz - vz;
        if (dx * dx + dy * dy + dz * dz > maxDist * maxDist)
        {
            lock (_gate)
            {
                PlayerAcState st = GetOrAddUnlocked(senderId);
                st.Strikes++;
                RecordViolationUnlocked(st.PlayerId, "remote_veh_damage",
                    $"veh=0x{vehNetId:x8} dist={Math.Sqrt(dx * dx + dy * dy + dz * dz):0.0}m", Math.Sqrt(dx * dx + dy * dy + dz * dz), maxDist, st.Strikes, DateTimeOffset.UtcNow);
            }
            return false;
        }
        return true;
    }

    public void ObserveHealth(string playerId, int health, int armour, DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(playerId);
            if (health <= 0)
            {
                st.WasDead = true;
                st.RespawnGraceUntilUtc = now.AddSeconds(8.0);
                st.AbsorbedHits = 0;
                st.LastTotalHp = 0;
                return;
            }
            if (st.WasDead)
            {
                st.WasDead = false;
                st.RespawnGraceUntilUtc = now.AddSeconds(4.0);
            }
            int total = Math.Clamp(health, 0, 1000) + Math.Clamp(armour, 0, 500);
            if (st.LastTotalHp >= 0 && total < st.LastTotalHp)
                st.AbsorbedHits = 0; // Health genuinely dropped -> clear suspicion.
            st.LastTotalHp = total;
        }
    }

    public bool RecordValidatedHit(string victimId, int damage, DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(victimId) || damage < 15) return false;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            PlayerAcState st = GetOrAddUnlocked(victimId);
            if (!Enabled || st.ServerGodmode)
                return false;

            if ((now - st.LastHitUtc).TotalSeconds > 6.0)
                st.AbsorbedHits = 0;

            st.LastHitUtc = now;
            st.AbsorbedHits++;
            if (st.AbsorbedHits >= Policy.GodmodeHitThreshold)
            {
                st.AbsorbedHits = 0;
                st.Strikes++;
                RecordViolationUnlocked(st.PlayerId, "godmode_suspect",
                    $"Absorbed {Policy.GodmodeHitThreshold}+ validated hits with 0 HP drop", Policy.GodmodeHitThreshold, Policy.GodmodeHitThreshold, st.Strikes, now);
                return true;
            }
            return false;
        }
    }

    public PlayerAcSnapshot? GetPlayerSnapshot(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return null;
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerAcState? st))
                return null;
            return new PlayerAcSnapshot(st.PlayerId, st.Strikes, st.WasInVehicle, st.LastVehicleNetId,
                st.ServerGodmode, st.AbsorbedHits, st.ExitGraceUntilUtc, st.HasPendingSnapBack);
        }
    }

    public IReadOnlyList<AntiCheatViolation> GetRecentViolations(int max = 50)
    {
        lock (_gate)
            return _violations.Reverse().Take(Math.Clamp(max, 1, 200)).ToList();
    }

    public void RemovePlayer(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        lock (_gate) _players.Remove(playerId.Trim());
    }

    private double ResolveEnvelopeLimit(bool inVehicle, bool isAir, string? vehModel)
    {
        if (!inVehicle) return Policy.MaxOnFootSpeedMps;
        if (isAir || (!string.IsNullOrWhiteSpace(vehModel) && AirVehicleNames.Contains(vehModel.Trim())))
            return Policy.MaxAirVehicleSpeedMps;
        return Policy.MaxGroundVehicleSpeedMps;
    }

    private void CommitPosition(PlayerAcState st, double x, double y, double z, DateTimeOffset now, bool inVehicle, uint vehNetId)
    {
        st.HasPos = true;
        st.X = x; st.Y = y; st.Z = z;
        st.LastPosUtc = now;
        st.WasInVehicle = inVehicle;
        st.LastVehicleNetId = vehNetId;
        if (inVehicle && vehNetId != 0)
        {
            _vehicles[vehNetId] = new VehicleTimestampState { X = x, Y = y, Z = z, UpdatedUtc = now };
            if (_vehicles.Count > 2048)
            {
                DateTimeOffset cutoff = now.AddMinutes(-5);
                foreach (uint k in _vehicles.Where(kv => kv.Value.UpdatedUtc < cutoff).Select(kv => kv.Key).ToList())
                    _vehicles.Remove(k);
            }
        }
    }

    private PlayerAcState GetOrAddUnlocked(string playerId)
    {
        string id = playerId.Trim();
        if (!_players.TryGetValue(id, out PlayerAcState? st))
        {
            st = new PlayerAcState { PlayerId = id };
            _players[id] = st;
        }
        return st;
    }

    private void RecordViolationUnlocked(string playerId, string kind, string detail, double obs, double thresh, int strikes, DateTimeOffset now)
    {
        TotalViolations++;
        _violations.Enqueue(new AntiCheatViolation(now, playerId, kind, detail, obs, thresh, strikes));
        while (_violations.Count > 200) _violations.Dequeue();
    }

    private static double Distance(double ax, double ay, double az, double bx, double by, double bz)
    {
        double dx = ax - bx, dy = ay - by, dz = az - bz;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
