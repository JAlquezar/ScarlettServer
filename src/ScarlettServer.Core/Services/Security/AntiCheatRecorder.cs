namespace ScarlettServer.Services.Security;

public enum AntiCheatRule { Speed, Teleport, Cadence, Damage }

/// <summary>Limits of the record mode. They are wide on purpose: a record has to mean something before it can ever have consequences.</summary>
public sealed record AntiCheatRules
{
    /// <summary>Several times faster than running. Only counts if it lasts for the whole window.</summary>
    public double OnFootMps { get; init; } = 20;
    /// <summary>The fastest car of the recorded sessions made 55 m/s. Nobody has measured a plane yet.</summary>
    public double VehicleMps { get; init; } = 200;
    public int WindowMs { get; init; } = 3000;
    /// <summary>The same rule of the same player is not written again before this.</summary>
    public int QuietMs { get; init; } = 10_000;
    /// <summary>A jump shorter than this may be a hole in the network.</summary>
    public double JumpMeters { get; init; } = 80;
    /// <summary>The client sends at most 50.</summary>
    public int MovementsPerSecond { get; init; } = 120;
    /// <summary>Against the same player. The client waits 65 ms between two hits, so it cannot pass 15.</summary>
    public int HitsPerSecond { get; init; } = 24;
    /// <summary>The client never reports more than this in one hit.</summary>
    public int DamagePerHit { get; init; } = 150;
    /// <summary>Confirmed damage without losing any health. A player has 200 and the armour.</summary>
    public int AbsorbedDamage { get; init; } = 500;
}

/// <param name="Times">How many since the last one that was written, this one included.</param>
/// <param name="Again">How many of this rule were written of this player in the last minutes, this one included. Zero if it is not proved by what the player itself sends.</param>
public sealed record AntiCheatRecord(
    DateTimeOffset Utc, string PlayerId, AntiCheatRule Rule, double Value, double Limit, string Detail, int Times, int Again = 0)
{
    public override string ToString() => FormattableString.Invariant(
        $"[anticheat] record rule={Rule.ToString().ToLowerInvariant()} player={PlayerId} value={Value:0.#} limit={Limit:0.#} times={Times} {Detail}");
}

/// <summary>
/// Watches and writes down. It never refuses a message nor touches a player: what it returns is only for the log.
/// Every player is measured on its own; two people in one car do not send the same place at the same time.
/// </summary>
public sealed class AntiCheatRecorder(AntiCheatRules? rules = null)
{
    /// <summary>How many times the same rule is written, within how long, before a penalty of the owner counts.</summary>
    public const int TimesToAct = 3, ActWindowMs = 10 * 60_000;
    private const int SettleMs = 10_000, ArrivalMs = 30_000, ExitVehicleMs = 6000, SampleMs = 100;
    private const double ArrivalMeters = 60, CarrierMeters = 15;

    private readonly record struct Sample(long AtMs, double X, double Y, double Z);
    private readonly record struct Place(double X, double Y, double Z, long UntilMs);

    private sealed class Watched
    {
        public readonly List<Sample> Path = [];
        public readonly List<Place> Expected = [];
        public readonly Queue<Place> Saved = new();
        public readonly Dictionary<string, (long StartMs, int Count)> Hits = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<AntiCheatRule, (long WrittenMs, int Silent)> Written = [];
        public readonly Dictionary<AntiCheatRule, List<long>> Own = [];
        public Sample Last;
        public bool Placed, InVehicle, Dead, Untouchable;
        public int Bucket;
        public double Speed;
        public long FreeUntilMs, LeftVehicleMs = long.MinValue / 2, MovesFromMs, AbsorbingFromMs;
        public int Moves, Health = -1, Absorbed;
    }

    private readonly AntiCheatRules _rules = rules ?? new AntiCheatRules();
    private readonly object _gate = new();
    private readonly Dictionary<string, Watched> _players = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<AntiCheatRecord> _recent = new();
    private readonly long[] _totals = new long[Enum.GetValues<AntiCheatRule>().Length];
    private long _checks;

    public long Checks { get { lock (_gate) return _checks; } }
    public long Total { get { lock (_gate) return _totals.Sum(); } }
    public IReadOnlyList<AntiCheatRecord> Recent(int max = 25) { lock (_gate) return _recent.Reverse().Take(max).ToList(); }

    public string Format()
    {
        lock (_gate)
            return $"checks={_checks} " + string.Join(' ', Enum.GetValues<AntiCheatRule>().Select(r => $"{r.ToString().ToLowerInvariant()}={_totals[(int)r]}"));
    }

    /// <summary>Forgets everybody. For when the option changes.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _players.Clear();
            _recent.Clear();
            Array.Clear(_totals);
            _checks = 0;
        }
    }

    public void Forget(string playerId) { lock (_gate) _players.Remove(playerId); }

    /// <summary>The server sent this player somewhere. The game may need a while to load the place.</summary>
    public void ExpectTeleport(string playerId, double x, double y, double z, long nowMs)
    {
        lock (_gate)
        {
            List<Place> expected = Of(playerId).Expected;
            if (expected.Count >= 8) expected.RemoveAt(0);
            expected.Add(new Place(x, y, z, nowMs + ArrivalMs));
        }
    }

    /// <summary>A resource is going to move this player, nobody knows where.</summary>
    public void AllowJumps(string playerId, long untilMs)
    {
        lock (_gate)
        {
            Watched p = Of(playerId);
            p.FreeUntilMs = Math.Max(p.FreeUntilMs, untilMs);
        }
    }

    /// <summary>The menu of the game offers to go back to the last place that the server keeps for the player.</summary>
    /// <param name="reported">Said by the client: it only counts when the server also sees the player there.</param>
    public void RememberPlace(string playerId, double x, double y, double z, bool reported)
    {
        lock (_gate)
        {
            Watched p = Of(playerId);
            if (reported && !(p.Placed && Near(new Place(x, y, z, 0), p.Last))) return;
            Queue<Place> saved = p.Saved;
            if (saved.Count >= 4) saved.Dequeue();
            saved.Enqueue(new Place(x, y, z, long.MaxValue));
        }
    }

    public void SetUntouchable(string playerId, bool on) { lock (_gate) Of(playerId).Untouchable = on; }

    /// <summary>One movement of a player, already placed by the server in its bucket.</summary>
    public IReadOnlyList<AntiCheatRecord> OnMovement(
        string playerId, int bucket, double x, double y, double z, bool inVehicle, double claimedSpeed, int health, long nowMs)
    {
        lock (_gate)
        {
            _checks++;
            Watched p = Of(playerId);
            List<AntiCheatRecord>? found = null;
            CountMovement(p, playerId, nowMs, ref found);
            ObserveHealth(p, health, nowMs);

            var here = new Sample(nowMs, x, y, z);
            if (!p.Placed || p.Bucket != bucket)
            {
                // Just joined, or changed of world: the game is still placing the character.
                (p.Placed, p.Bucket, p.FreeUntilMs) = (true, bucket, nowMs + SettleMs);
                Restart(p, here);
            }
            else
            {
                if (p.InVehicle && !inVehicle) p.LeftVehicleMs = nowMs;
                bool anyVehicle = inVehicle || p.InVehicle || nowMs - p.LeftVehicleMs < ExitVehicleMs;
                double step = Distance(p.Last, here), seconds = (nowMs - p.Last.AtMs) / 1000.0;
                double reach = Math.Max(_rules.JumpMeters, 1.5 * Math.Max(p.Speed, claimedSpeed)) + (anyVehicle ? _rules.VehicleMps : _rules.OnFootMps) * seconds;
                if (step > reach)
                {
                    if (!IsAllowedArrival(p, here, nowMs))
                        Write(p, playerId, AntiCheatRule.Teleport, step, reach, Describe(p.Last, here, inVehicle, seconds), nowMs, ref found);
                    Restart(p, here);
                }
                else if (nowMs - p.Path[^1].AtMs >= SampleMs)
                {
                    p.Path.Add(here);
                    CheckSpeed(p, playerId, here, anyVehicle, nowMs, ref found);
                }
            }
            (p.Last, p.InVehicle, p.Speed) = (here, inVehicle, claimedSpeed);
            return found ?? (IReadOnlyList<AntiCheatRecord>)[];
        }
    }

    /// <summary>A hit that a client reports, before the server decides whether it is valid.</summary>
    public IReadOnlyList<AntiCheatRecord> OnHit(string attackerId, string victimId, int damage, long nowMs)
    {
        lock (_gate)
        {
            _checks++;
            Watched a = Of(attackerId);
            List<AntiCheatRecord>? found = null;
            if (damage > _rules.DamagePerHit)
                Write(a, attackerId, AntiCheatRule.Damage, damage, _rules.DamagePerHit, $"kind=too_much victim={victimId}", nowMs, ref found);

            (long start, int count) = a.Hits.GetValueOrDefault(victimId, (nowMs, 0));
            count++;
            if (nowMs - start >= _rules.WindowMs)
            {
                double perSecond = count * 1000.0 / (nowMs - start);
                if (perSecond > _rules.HitsPerSecond)
                    Write(a, attackerId, AntiCheatRule.Cadence, perSecond, _rules.HitsPerSecond, $"kind=hits victim={victimId}", nowMs, ref found);
                (start, count) = (nowMs, 0);
            }
            a.Hits[victimId] = (start, count);
            return found ?? (IReadOnlyList<AntiCheatRecord>)[];
        }
    }

    /// <summary>A hit that the server refused because both were too far apart.</summary>
    public IReadOnlyList<AntiCheatRecord> OnFarHit(string attackerId, string target, double meters, double limit, long nowMs)
    {
        lock (_gate)
        {
            List<AntiCheatRecord>? found = null;
            Write(Of(attackerId), attackerId, AntiCheatRule.Damage, meters, limit, $"kind=too_far target={target}", nowMs, ref found);
            return found ?? (IReadOnlyList<AntiCheatRecord>)[];
        }
    }

    /// <summary>A hit that went on to the victim: from here on, its health should go down.</summary>
    public void OnDeliveredHit(string victimId, int damage, long nowMs)
    {
        lock (_gate)
        {
            Watched v = Of(victimId);
            if (v.Untouchable || v.Dead || v.Health < 0) return;
            if (v.Absorbed == 0) v.AbsorbingFromMs = nowMs;
            v.Absorbed += damage;
        }
    }

    private void CountMovement(Watched p, string playerId, long nowMs, ref List<AntiCheatRecord>? found)
    {
        p.Moves++;
        long elapsed = nowMs - p.MovesFromMs;
        if (elapsed < _rules.WindowMs) return;
        double perSecond = p.Moves * 1000.0 / elapsed;
        if (p.MovesFromMs != 0 && perSecond > _rules.MovementsPerSecond)
            Write(p, playerId, AntiCheatRule.Cadence, perSecond, _rules.MovementsPerSecond, "kind=movements", nowMs, ref found);
        (p.MovesFromMs, p.Moves) = (nowMs, 0);
        if (p.Absorbed < _rules.AbsorbedDamage || nowMs - p.AbsorbingFromMs < _rules.WindowMs) return;
        Write(p, playerId, AntiCheatRule.Damage, p.Absorbed, _rules.AbsorbedDamage, $"kind=absorbed health={p.Health}", nowMs, ref found, own: false);
        p.Absorbed = 0;
    }

    private static void ObserveHealth(Watched p, int health, long nowMs)
    {
        if (health <= 0) (p.Dead, p.FreeUntilMs) = (true, nowMs + ArrivalMs);
        else if (p.Dead) (p.Dead, p.FreeUntilMs) = (false, nowMs + SettleMs); // the hospital is somewhere else
        if (health != p.Health) p.Absorbed = 0;
        p.Health = health;
    }

    private void CheckSpeed(Watched p, string playerId, Sample here, bool anyVehicle, long nowMs, ref List<AntiCheatRecord>? found)
    {
        if (nowMs - p.Path[0].AtMs < _rules.WindowMs) return;
        while (p.Path.Count > 2 && nowMs - p.Path[1].AtMs >= _rules.WindowMs) p.Path.RemoveAt(0);
        Sample from = p.Path[0];
        double seconds = (nowMs - from.AtMs) / 1000.0, speed = SpeedBetween(from, here);
        // With few samples the network is the one that jumps. Falling or gliding down is not running.
        if (speed <= _rules.OnFootMps || p.Path.Count < 10 || nowMs < p.FreeUntilMs) return;
        bool carried = anyVehicle || (from.Z - here.Z) / seconds > 3 || IsCarried(p, here);
        double limit = carried ? _rules.VehicleMps : _rules.OnFootMps;
        // A push or a late packet fits in one half of the window. Moving too fast shows in both.
        Sample middle = p.Path.MinBy(s => Math.Abs(s.AtMs - (from.AtMs + nowMs) / 2));
        if (speed <= limit || SpeedBetween(from, middle) <= limit || SpeedBetween(middle, here) <= limit) return;
        Write(p, playerId, AntiCheatRule.Speed, speed, limit, Describe(from, here, p.InVehicle, seconds), nowMs, ref found);
        Restart(p, here);
    }

    private static double SpeedBetween(Sample from, Sample to) =>
        Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2)) * 1000 / Math.Max(1, to.AtMs - from.AtMs);

    /// <summary>On the roof or the back of somebody else's vehicle.</summary>
    private bool IsCarried(Watched p, Sample here) => _players.Values.Any(o =>
        !ReferenceEquals(o, p) && o.Placed && o.InVehicle && o.Bucket == p.Bucket && Distance(o.Last, here) < CarrierMeters + o.Speed / 2);

    private static bool IsAllowedArrival(Watched p, Sample here, long nowMs)
    {
        p.Expected.RemoveAll(e => e.UntilMs < nowMs);
        int i = p.Expected.FindIndex(e => Near(e, here));
        if (i >= 0) p.Expected.RemoveRange(0, i + 1); // the earlier ones were overtaken by this one
        return i >= 0 || nowMs < p.FreeUntilMs || p.Saved.Any(e => Near(e, here));
    }

    private static bool Near(Place e, Sample s) => Distance(new Sample(0, e.X, e.Y, e.Z), s) <= ArrivalMeters;

    private static void Restart(Watched p, Sample here)
    {
        p.Path.Clear();
        p.Path.Add(here);
        p.Last = here;
    }

    private void Write(Watched p, string playerId, AntiCheatRule rule, double value, double limit, string detail, long nowMs, ref List<AntiCheatRecord>? found, bool own = true)
    {
        _totals[(int)rule]++;
        bool before = p.Written.TryGetValue(rule, out (long WrittenMs, int Silent) w);
        if (before && nowMs - w.WrittenMs < _rules.QuietMs)
        {
            p.Written[rule] = (w.WrittenMs, w.Silent + 1);
            return;
        }
        var record = new AntiCheatRecord(DateTimeOffset.UtcNow, playerId, rule, value, limit, detail, w.Silent + 1, own ? CountOwn(p, rule, nowMs) : 0);
        p.Written[rule] = (nowMs, 0);
        _recent.Enqueue(record);
        if (_recent.Count > 200) _recent.Dequeue();
        (found ??= []).Add(record);
    }

    /// <summary>The hits that somebody takes are sent by others, so they are never counted: with them, anybody could have another one thrown out.</summary>
    private static int CountOwn(Watched p, AntiCheatRule rule, long nowMs)
    {
        if (!p.Own.TryGetValue(rule, out List<long>? times)) p.Own[rule] = times = [];
        times.RemoveAll(at => nowMs - at > ActWindowMs);
        times.Add(nowMs);
        return times.Count;
    }

    private Watched Of(string playerId)
    {
        if (!_players.TryGetValue(playerId, out Watched? p)) _players[playerId] = p = new Watched();
        return p;
    }

    private static string Describe(Sample from, Sample to, bool inVehicle, double seconds) => FormattableString.Invariant(
        $"vehicle={(inVehicle ? 1 : 0)} seconds={seconds:0.00} from={from.X:0},{from.Y:0},{from.Z:0} to={to.X:0},{to.Y:0},{to.Z:0}");

    private static double Distance(Sample a, Sample b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
