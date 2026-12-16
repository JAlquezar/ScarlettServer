namespace ScarlettServer.Services.Net;

/// <summary>
/// Authoritative SNET2 server state store for late-joiners, Routing Buckets,
/// 1/15 parked vehicle throttling,
/// join-burst pacing (<= 48 initial, <= 24/tick drain), and per-client egress budgeting.
/// </summary>
public sealed class Snet2NodeStore
{
    public const int MaxInitialJoinBurst = 48;
    public const int MaxPerTickJoinDrain = 24;
    public const int DefaultEgressBudgetBytesPerSec = 512 * 1024;

    private sealed class ParkedTracker
    {
        public double X, Y, Z, Heading;
        public uint Flags;
        public uint CombatFlags;
        public uint WeaponHash;
        public int Health;
        public int Armour;
        public int SuppressCount;
    }

    private sealed class EgressBucket
    {
        public long WindowStartMs;
        public int BytesUsed;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Snet2MovementNode> _movements = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Snet2AppearanceNode> _appearances = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, Snet2VehicleDamageNode> _vehDamages = new();
    private readonly Dictionary<string, Snet2BucketAssign> _buckets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, ParkedTracker> _parkedTrackers = new();
    private readonly Dictionary<string, Queue<(byte Tag, byte[] Payload)>> _joinQueues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EgressBucket> _egressBudgets = new(StringComparer.OrdinalIgnoreCase);

    public long ParkedThrottleSkips { get; private set; }
    public long EgressDrops { get; private set; }

    public void UpsertMovement(Snet2MovementNode node)
    {
        lock (_gate) _movements[node.PlayerId] = node;
    }

    public void UpsertAppearance(Snet2AppearanceNode node)
    {
        lock (_gate) _appearances[node.PlayerId] = node;
    }

    public Snet2AppearanceNode UpsertAppearanceItems(string playerId, uint[] items)
    {
        lock (_gate)
        {
            ulong pedModel = _appearances.TryGetValue(playerId, out Snet2AppearanceNode? cur) && cur.PedModel != 0
                ? cur.PedModel
                : (_movements.TryGetValue(playerId, out Snet2MovementNode? mv) ? mv.PedModel : 0UL);
            var next = new Snet2AppearanceNode(playerId, pedModel, items);
            _appearances[playerId] = next;
            return next;
        }
    }

    public bool HasAppearance(string playerId)
    {
        lock (_gate) return _appearances.ContainsKey(playerId);
    }

    public void UpsertVehicleDamage(Snet2VehicleDamageNode node)
    {
        lock (_gate) _vehDamages[node.VehNetId] = node;
    }

    public void SetPlayerBucket(string playerId, Snet2BucketAssign assign)
    {
        lock (_gate)
        {
            _buckets[playerId] = assign;
            if (_movements.TryGetValue(playerId, out Snet2MovementNode? cur))
                _movements[playerId] = cur with { BucketId = assign.BucketId };
        }
    }

    public int GetPlayerBucket(string playerId)
    {
        lock (_gate)
            return _buckets.TryGetValue(playerId, out Snet2BucketAssign? a) ? a.BucketId : 0;
    }

    public void RemovePlayer(string playerId)
    {
        lock (_gate)
        {
            _movements.Remove(playerId);
            _appearances.Remove(playerId);
            _buckets.Remove(playerId);
            _joinQueues.Remove(playerId);
            _egressBudgets.Remove(playerId);
        }
    }

    /// <summary>
    /// Throttles stationary vehicles to 1/15 emission rate when dirty state has not changed.
    /// </summary>
    public bool ShouldEmitVehicleUpdate(
        uint vehNetId, double x, double y, double z, double speed, double hdg, uint flags,
        uint combatFlags = 0, uint weaponHash = 0, int health = 200, int armour = 0, bool force = false)
    {
        if (vehNetId == 0) return true;
        if (force) return true; // Player-occupied vehicles need a continuous 10-20 Hz heartbeat.
        lock (_gate)
        {
            if (!_parkedTrackers.TryGetValue(vehNetId, out ParkedTracker? tr))
            {
                _parkedTrackers[vehNetId] = new ParkedTracker
                {
                    X = x, Y = y, Z = z, Heading = hdg, Flags = flags,
                    CombatFlags = combatFlags, WeaponHash = weaponHash,
                    Health = health, Armour = armour,
                };
                return true;
            }

            bool moved = Math.Abs(x - tr.X) > 0.02 || Math.Abs(y - tr.Y) > 0.02 || Math.Abs(z - tr.Z) > 0.02
                || Math.Abs(hdg - tr.Heading) > 0.01 || flags != tr.Flags || Math.Abs(speed) >= 0.08
                || combatFlags != tr.CombatFlags || weaponHash != tr.WeaponHash
                || health != tr.Health || armour != tr.Armour;
            if (moved)
            {
                tr.X = x; tr.Y = y; tr.Z = z; tr.Heading = hdg; tr.Flags = flags;
                tr.CombatFlags = combatFlags; tr.WeaponHash = weaponHash;
                tr.Health = health; tr.Armour = armour;
                tr.SuppressCount = 0;
                return true;
            }

            tr.SuppressCount++;
            if (tr.SuppressCount >= 15)
            {
                tr.SuppressCount = 0;
                return true;
            }
            ParkedThrottleSkips++;
            return false;
        }
    }

    public List<(byte Tag, byte[] Payload)> QueueJoinSnapshots(string joiningPlayerId, int bucketId)
    {
        lock (_gate)
        {
            var all = new List<(byte Tag, byte[] Payload)>();
            foreach (Snet2MovementNode m in _movements.Values)
            {
                if (!string.Equals(m.PlayerId, joiningPlayerId, StringComparison.OrdinalIgnoreCase) && m.BucketId == bucketId)
                    all.Add(((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(m)));
            }
            foreach (Snet2AppearanceNode a in _appearances.Values)
            {
                if (!string.Equals(a.PlayerId, joiningPlayerId, StringComparison.OrdinalIgnoreCase)
                    && GetBucketUnlocked(a.PlayerId) == bucketId)
                {
                    all.Add(((byte)Snet2Tag.NodeAppearance, Snet2NodeCodecs.EncodeAppearance(a)));
                }
            }
            foreach (Snet2VehicleDamageNode vd in _vehDamages.Values)
                all.Add(((byte)Snet2Tag.NodeVehicleDamage, Snet2NodeCodecs.EncodeVehicleDamage(vd)));

            var immediate = new List<(byte Tag, byte[] Payload)>(Math.Min(MaxInitialJoinBurst, all.Count));
            Queue<(byte Tag, byte[] Payload)> tail = new();
            for (int i = 0; i < all.Count; i++)
            {
                if (i < MaxInitialJoinBurst) immediate.Add(all[i]);
                else tail.Enqueue(all[i]);
            }
            if (tail.Count > 0) _joinQueues[joiningPlayerId] = tail;
            return immediate;
        }
    }

    public List<(byte Tag, byte[] Payload)> DrainJoinBurstTick(string playerId)
    {
        var outList = new List<(byte, byte[])>();
        lock (_gate)
        {
            if (!_joinQueues.TryGetValue(playerId, out Queue<(byte, byte[])>? q))
                return outList;
            while (q.Count > 0 && outList.Count < MaxPerTickJoinDrain)
                outList.Add(q.Dequeue());
            if (q.Count == 0) _joinQueues.Remove(playerId);
        }
        return outList;
    }

    public bool TryConsumeEgressBudget(string playerId, int packetBytes, long nowMs, bool criticalControl, int limitBytesPerSec = DefaultEgressBudgetBytesPerSec)
    {
        if (criticalControl || limitBytesPerSec <= 0) return true;
        lock (_gate)
        {
            if (!_egressBudgets.TryGetValue(playerId, out EgressBucket? b))
            {
                b = new EgressBucket { WindowStartMs = nowMs };
                _egressBudgets[playerId] = b;
            }
            if (nowMs - b.WindowStartMs >= 1000)
            {
                b.WindowStartMs = nowMs;
                b.BytesUsed = 0;
            }
            if (b.BytesUsed + packetBytes > limitBytesPerSec)
            {
                EgressDrops++;
                return false;
            }
            b.BytesUsed += packetBytes;
            return true;
        }
    }

    private int GetBucketUnlocked(string playerId) =>
        _buckets.TryGetValue(playerId, out Snet2BucketAssign? a) ? a.BucketId : 0;

    private static double DistSq(double ax, double ay, double az, double bx, double by, double bz)
    {
        double dx = ax - bx, dy = ay - by, dz = az - bz;
        return dx * dx + dy * dy + dz * dz;
    }
}
