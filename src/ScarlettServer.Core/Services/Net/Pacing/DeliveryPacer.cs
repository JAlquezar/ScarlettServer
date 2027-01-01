using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ScarlettServer.Services.Net;

/// <summary>How often a player hears about another one, by distance, and how much may be sent to each.</summary>
public sealed record DeliveryPacerOptions
{
    /// <summary>Up to here every movement goes on, at most one for each turn.</summary>
    public double NearMeters { get; init; } = 60;
    public double MidMeters { get; init; } = 150;
    public int MidMs { get; init; } = 60;
    public int FarMs { get; init; } = 120;
    /// <summary>Outside of the scope: only enough for the map and the list of players.</summary>
    public int OutOfScopeMs { get; init; } = 2000;
    /// <summary>For the messages that go through here. The rest (voice, reliable messages) needs the remaining part of the 1.5 Mbps.</summary>
    public int BytesPerSecond { get; init; } = 150_000;
}

/// <summary>The same movement for the games that understand the short ones.</summary>
/// <param name="Card">What it leaves out. Whoever does not have this revision hears the whole movement, and the card with it.</param>
public sealed record ShortMove(byte[] Payload, byte Revision, byte[] Card);

/// <summary>
/// Delivery by turns. Instead of sending each movement to everybody as it arrives, it keeps the newest one of each player
/// and, on each turn, it chooses for each receiver what is due: near first, then whoever has waited the longest.
/// Only what has just arrived is sent. The receiver draws by the time of arrival, so a movement that waits here would look
/// like a step back: when it is not its turn, or it does not fit, it leaves its place to the next one.
/// It decides, but never touches the network.
/// </summary>
/// <param name="clock">Milliseconds. The one of the system jumps from 16 to 16, too much for these times.</param>
public sealed class DeliveryPacer(DeliveryPacerOptions? options = null, Func<long>? clock = null)
{
    private const int MaxLateMoves = 600;
    private const int FarPassMs = 250;
    private const int BurstMs = 250;
    private const int NearWeightMs = 30;
    /// <summary>A posture measures as much as ten movements, and a body without it still goes where its player goes.</summary>
    private const int PostureWeightMs = 90;
    /// <summary>The street goes after the players.</summary>
    private const int NpcPostureWeightMs = 180;
    /// <summary>Without a newer one by then, the player stopped sending and this is the last word.</summary>
    private const int LastWordMs = 250;
    /// <summary>Whoever stands still is repeated this often. With more than 220 the game of the others takes it for a cut line.</summary>
    private const int StillMs = 160;
    private const int FightMs = 10_000;

    private sealed class Player
    {
        public int Bucket;
        public double X, Y, Z;
        public uint Sequence;
        public uint Version;
        public byte[] Payload = [];
        public ShortMove? Short;
        public long ArrivedMs, ChangedMs;
        public bool Gone;

        // As a receiver.
        public readonly Dictionary<Player, Heard> Others = [];
        /// <summary>Of entities, and of the bodies of players. Each kind counts from its own beginning.</summary>
        public readonly Dictionary<(byte Tag, uint Id), Pose> Poses = [];
        public readonly List<Snet2Tlv> Details = [];
        public readonly Dictionary<Player, long> RivalsUntilMs = [];
        public int BytesPerSecond;
        public bool Waited;
        public double Allowance;
        public long LastTurnMs = -1, NextFarMs;
        public string? Watched;
    }

    private struct Heard
    {
        public uint Version;
        public long AtMs;
        public byte Revision;
    }

    private sealed class Pose
    {
        public byte[]? Payload;
        public double Meters;
        public long ArrivedMs, SentMs;
    }

    /// <param name="Urgency">Times that it has waited its interval.</param>
    private readonly record struct Due(double Urgency, Player? Mover, (byte Tag, uint Id) Of, byte[] Payload);

    private readonly Func<long> _clock = clock ?? (() => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
    private readonly object _gate = new();
    private readonly DeliveryPacerOptions _base = options ?? new DeliveryPacerOptions();
    private DeliveryPacerOptions _opt = options ?? new DeliveryPacerOptions();
    private readonly Dictionary<string, Player> _players = new(StringComparer.OrdinalIgnoreCase);
    private readonly SpatialGrid<Player> _grid = new();
    private readonly List<Player> _near = [];
    private readonly List<Due> _due = [];
    private long _nowMs, _previousTurnMs, _dueBytes;

    /// <summary>For whoever has not its own budget.</summary>
    public int BytesPerSecond => _opt.BytesPerSecond;

    /// <summary>Messages that had to wait because the receiver had already used its share.</summary>
    public long Postponed { get; private set; }

    /// <summary>One is the usual. With more movements each second, the ones from far away wait less and more of them fit.</summary>
    public void SetPace(double times)
    {
        lock (_gate)
            _opt = _base with { MidMs = (int)(_base.MidMs / times), FarMs = (int)(_base.FarMs / times), BytesPerSecond = (int)(_base.BytesPerSecond * times) };
    }

    /// <summary>The newest movement of a player, ready to be sent. One that was overtaken on the way is ignored.</summary>
    /// <param name="still">It says the same as the one before: whoever knows it already does not need it at once.</param>
    public void OfferMovement(string playerId, int bucket, double x, double y, double z, uint sequence, byte[] payload, ShortMove? brief = null, bool still = false)
    {
        lock (_gate)
        {
            Player p = Of(playerId);
            int ahead = unchecked((int)(sequence - p.Sequence));
            if (p.Version != 0 && sequence != 0 && ahead <= 0 && ahead > -MaxLateMoves) return;
            long nowMs = _clock();
            bool same = still && p.Version != 0 && p.Bucket == bucket && nowMs - p.ChangedMs < StillMs;
            (p.Bucket, p.X, p.Y, p.Z, p.Sequence, p.Payload, p.Short, p.ArrivedMs) = (bucket, x, y, z, sequence, payload, brief, nowMs);
            if (same) return;
            p.Version++;
            p.ChangedMs = nowMs;
        }
    }

    /// <summary>The newest pose of an entity for somebody that has it. A later one takes its place.</summary>
    /// <param name="tag">With the one of a posture, `netId` is the number of its player.</param>
    public void OfferPose(string receiverId, uint netId, double meters, byte[] payload, byte tag = (byte)Snet2Tag.EntitySnapshot)
    {
        lock (_gate)
        {
            ref Pose? pose = ref CollectionsMarshal.GetValueRefOrAddDefault(Of(receiverId).Poses, (tag, netId), out _);
            pose ??= new Pose { SentMs = long.MinValue / 2 };
            (pose.Payload, pose.Meters, pose.ArrivedMs) = (payload, meters, _clock());
        }
    }

    /// <summary>Something that no later message repeats, such as the damage of a vehicle: it goes in the next turn, always.</summary>
    public void OfferDetail(string receiverId, Snet2Tlv message)
    {
        lock (_gate) Of(receiverId).Details.Add(message);
    }

    /// <summary>These two fight: for a while each one is for the other the most important, at any distance.</summary>
    public void Fight(string a, string b)
    {
        lock (_gate)
        {
            (Player one, Player other, long untilMs) = (Of(a), Of(b), _clock() + FightMs);
            one.RivalsUntilMs[other] = untilMs;
            other.RivalsUntilMs[one] = untilMs;
        }
    }

    /// <summary>How much may be sent to a player. Zero goes back to the same for everybody.</summary>
    public void SetBudget(string playerId, int bytesPerSecond) { lock (_gate) Of(playerId).BytesPerSecond = bytesPerSecond; }

    /// <summary>If something had to wait for this player since the last time that it was asked.</summary>
    public bool TakeWaited(string playerId)
    {
        lock (_gate)
        {
            Player p = Of(playerId);
            bool waited = p.Waited;
            p.Waited = false;
            return waited;
        }
    }

    /// <summary>The player left, or opened another connection and has to hear everything again.</summary>
    public void Forget(string playerId)
    {
        lock (_gate)
        {
            if (!_players.Remove(playerId, out Player? gone)) return;
            gone.Gone = true;
            foreach (Player p in _players.Values)
            {
                p.Others.Remove(gone);
                p.RivalsUntilMs.Remove(gone);
            }
        }
    }

    public void Clear()
    {
        lock (_gate) _players.Clear();
    }

    /// <summary>Puts everybody in the grid. Once for each turn, before asking for anybody.</summary>
    public void BeginTurn()
    {
        lock (_gate)
        {
            _nowMs = _clock();
            _grid.Clear();
            foreach (Player p in _players.Values)
                if (p.Version != 0) _grid.Add(p.Bucket, p.X, p.Y, p);
        }
    }

    /// <summary>What a receiver gets in this turn, the most urgent first.</summary>
    /// <param name="scopeMeters">Zero means that everybody is near enough.</param>
    /// <param name="brief">This game understands the short movements. The cards among the messages must not be lost.</param>
    public List<Snet2Tlv> TakeTurn(string receiverId, int bucket, double scopeMeters, bool brief = false)
    {
        lock (_gate)
        {
            long nowMs = _nowMs;
            Player me = Of(receiverId);
            long elapsed = me.LastTurnMs < 0 ? BurstMs : Math.Clamp(nowMs - me.LastTurnMs, 0, BurstMs);
            _previousTurnMs = me.LastTurnMs;
            me.LastTurnMs = nowMs;
            int perSecond = me.BytesPerSecond > 0 ? me.BytesPerSecond : _opt.BytesPerSecond;
            me.Allowance = Math.Min(me.Allowance + perSecond * elapsed / 1000.0, perSecond * BurstMs / 1000.0);

            bool farPass = nowMs >= me.NextFarMs;
            if (farPass)
            {
                me.NextFarMs = nowMs + FarPassMs;
                DropOldPoses(me, nowMs);
            }
            _due.Clear();
            _dueBytes = 0;
            CollectMovements(me, bucket, scopeMeters, nowMs, farPass || me.RivalsUntilMs.Count > 0, brief);
            foreach (((byte Tag, uint Id) of, Pose pose) in me.Poses)
                if (pose.Payload is { } payload) AddIfDue(null, of, payload, IntervalAt(pose.Meters), nowMs - pose.SentMs, pose.ArrivedMs, nowMs);

            var turn = new List<Snet2Tlv>(me.Details.Count + _due.Count);
            foreach (Snet2Tlv detail in me.Details)
            {
                turn.Add(detail);
                me.Allowance -= SizeOf(detail.Payload);
            }
            me.Details.Clear();
            if (_dueBytes > me.Allowance) _due.Sort(static (a, b) => b.Urgency.CompareTo(a.Urgency));
            foreach (Due d in _due)
            {
                if (me.Allowance < SizeOf(d.Payload)) { Postponed++; me.Waited = true; continue; }
                me.Allowance -= SizeOf(d.Payload);
                if (d.Mover is { } mover)
                {
                    byte revision = brief && mover.Short is { } s ? s.Revision : (byte)0;
                    bool shortly = ReferenceEquals(d.Payload, mover.Short?.Payload);
                    me.Others[mover] = new Heard { Version = mover.Version, AtMs = nowMs, Revision = revision };
                    if (revision != 0 && !shortly) turn.Add(new Snet2Tlv((byte)Snet2Tag.PlayerCard, mover.Short!.Card));
                    turn.Add(new Snet2Tlv((byte)(shortly ? Snet2Tag.NodeMotion : Snet2Tag.NodeMovement), d.Payload));
                }
                else
                {
                    Pose pose = me.Poses[d.Of];
                    (pose.Payload, pose.SentMs) = (null, nowMs);
                    turn.Add(new Snet2Tlv(d.Of.Tag, d.Payload));
                }
            }
            return turn;
        }
    }

    private void CollectMovements(Player me, int bucket, double scope, long nowMs, bool farPass, bool brief)
    {
        // Somebody that has not said where they are hears about everybody, like without turns.
        bool placed = me.Version != 0 && scope > 0;
        IEnumerable<Player> candidates = _players.Values;
        Player? watched = me.Watched is { } id && _players.TryGetValue(id, out Player? other1) && !other1.Gone && other1.Bucket == bucket ? other1 : null;
        if (placed && !farPass && watched is null)
        {
            _near.Clear();
            _grid.Near(bucket, me.X, me.Y, scope, _near);
            candidates = _near;
        }
        foreach (Player other in candidates)
        {
            if (ReferenceEquals(other, me) || other.Version == 0 || other.Gone || other.Bucket != bucket) continue;
            bool known = me.Others.TryGetValue(other, out Heard heard);
            if (known && heard.Version == other.Version) continue;
            long waited = known ? nowMs - heard.AtMs : long.MaxValue / 2;
            double meters = placed ? Distance(me, other) : _opt.MidMeters;
            if (watched is not null) meters = Math.Min(meters, Distance(watched, other));
            if (me.RivalsUntilMs.TryGetValue(other, out long untilMs))
            {
                if (nowMs < untilMs) meters = 0; else me.RivalsUntilMs.Remove(other);
            }
            byte[] payload = brief && other.Short is { } s && known && heard.Revision == s.Revision ? s.Payload : other.Payload;
            AddIfDue(other, default, payload, placed && meters > scope ? _opt.OutOfScopeMs : IntervalAt(meters), waited, other.ArrivedMs, nowMs);
        }
    }

    /// <summary>This player also gets what is around another one, at the rate of somebody who is there. With null, no more.</summary>
    public void Watch(string playerId, string? watched) { lock (_gate) Of(playerId).Watched = watched; }

    private int IntervalAt(double meters) => meters <= _opt.NearMeters ? 0 : meters <= _opt.MidMeters ? _opt.MidMs : _opt.FarMs;

    private void AddIfDue(Player? mover, (byte Tag, uint Id) of, byte[] payload, int everyMs, long waitedMs, long arrivedMs, long nowMs)
    {
        bool isNew = arrivedMs >= _previousTurnMs || nowMs - arrivedMs >= LastWordMs;
        if (waitedMs < everyMs || !isNew) return;
        _dueBytes += SizeOf(payload);
        // Waiting makes anybody urgent in the end, only that sooner for the near ones.
        int weightMs = of.Tag == (byte)Snet2Tag.Posture ? PostureWeightMs : of.Tag == (byte)Snet2Tag.NpcPosture ? NpcPostureWeightMs : Math.Max(everyMs, NearWeightMs);
        _due.Add(new Due(Math.Min(waitedMs, 60_000) / (double)weightMs, mover, of, payload));
    }

    private void DropOldPoses(Player me, long nowMs)
    {
        foreach (((byte Tag, uint Id) of, Pose pose) in me.Poses)
            if (pose.Payload is null && nowMs - pose.SentMs > 10_000) me.Poses.Remove(of);
    }

    private Player Of(string playerId)
    {
        ref Player? p = ref CollectionsMarshal.GetValueRefOrAddDefault(_players, playerId, out _);
        return p ??= new Player();
    }

    private static int SizeOf(byte[] payload) => 3 + payload.Length;

    private static double Distance(Player a, Player b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}
