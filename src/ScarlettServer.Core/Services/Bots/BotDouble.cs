using System.Globalization;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>
/// Does what the player does, a few meters to the side, and gives the copies of the mirror what their originals do. One person
/// alone sees then on another body what everybody else would see. It hears and says it all through the network, like any player.
/// </summary>
public sealed class BotDouble(string botId, EntityClient entities)
{
    public const double DefaultMeters = 4.5;
    private const int HurtEveryMs = 2000;
    private const int HurtPoints = 5;

    private sealed class CarNews { public required LiveVehicleAct Act; public readonly Dictionary<uint, uint> Told = []; }
    private sealed class ShapeNews { public LiveShapeBuilder? Coming; public byte[]? Whole; public readonly HashSet<uint> Told = []; }

    private readonly List<(Snet2Tlv Tlv, bool Reliable)> _out = [];
    private readonly Dictionary<uint, CarNews> _cars = [];
    private readonly Dictionary<uint, ShapeNews> _shapes = [];
    private readonly Dictionary<uint, uint> _seqs = [];
    private double _x = DefaultMeters, _y;
    private uint _acts;
    private ushort _slot;
    private long _nextHurtMs;

    /// <summary>The server has the full synchronization on.</summary>
    public bool On { get; private set; }
    /// <summary>Whom it repeats.</summary>
    public string Original { get; set; } = "";
    /// <summary>Repeats the player too, not only what surrounds the player.</summary>
    public bool Body { get; set; }
    public double Meters { get; set; } = DefaultMeters;
    /// <summary>Its blows are given to nobody.</summary>
    public bool Harmless { get; set; }
    /// <summary>The copy that this bot has of something of the player, or zero.</summary>
    public Func<uint, uint> TwinOf { get; set; } = _ => 0;
    public Snet2MovementNode? Last { get; private set; }
    public long LastMs { get; private set; }

    public void OnNewSession()
    {
        On = false;
        _acts = (uint)Random.Shared.Next(1, int.MaxValue);
        _slot = 0;
        foreach (CarNews car in _cars.Values) car.Told.Clear();
        foreach (ShapeNews shape in _shapes.Values) shape.Told.Clear();
    }

    /// <summary>To the right of where the player looks now. It stays there, so the double does not swing around the player.</summary>
    public void Stand(double yaw) => (_x, _y) = (Math.Cos(yaw) * Meters, Math.Sin(yaw) * Meters);

    public TrailPoint Beside(TrailPoint p) => p with { X = p.X + _x, Y = p.Y + _y };

    public void OnMessage(Snet2Tlv tlv, long nowMs)
    {
        switch ((Snet2Tag)tlv.Tag)
        {
            case Snet2Tag.LiveHello when Snet2LiveWire.TryDecode(tlv.Payload, out LiveHello hello):
                On = hello.On;
                if (On) Say(Snet2Tag.LiveHello, Snet2LiveWire.Encode(new LiveHello(true, hello.Generation)), reliable: true);
                break;
            case Snet2Tag.NodeMovement when Body && Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv) && IsOriginal(mv.PlayerId):
                (Last, LastMs) = (mv, nowMs);
                break;
            case Snet2Tag.NodeAppearance when Body && Snet2NodeCodecs.TryDecodeAppearance(tlv.Payload, out Snet2AppearanceNode look) && IsOriginal(look.PlayerId):
                Say(Snet2Tag.NodeAppearance, Snet2NodeCodecs.EncodeAppearance(look with { PlayerId = botId }), reliable: true);
                break;
            case Snet2Tag.LegacyTextTunnel when Body:
                RepeatShot(Encoding.UTF8.GetString(tlv.Payload));
                break;
            case Snet2Tag.PlayerAct when Body && Snet2LiveWire.TryDecode(tlv.Payload, out LivePlayerAct act) && IsOriginal(act.Player):
                Repeat(act);
                break;
            case Snet2Tag.PlayerCard when Snet2LiveWire.TryDecode(tlv.Payload, out LivePlayerCard card):
                if (IsOriginal(card.Player)) _slot = card.Slot;
                break;
            case Snet2Tag.Posture when Body && Snet2BodyPose.TryRead(tlv.Payload, out BodyPoseHeader pose) && pose.Slot == _slot:
                Say(Snet2Tag.Posture, Snet2BodyPose.Moved(tlv.Payload, _x, _y), reliable: false);
                break;
            case Snet2Tag.WorldEvent when Body && Snet2LiveWire.TryDecode(tlv.Payload, out LiveWorldEvent e) && IsOriginal(e.Player):
                // An object of the map cannot be broken a few meters away from where it is.
                if (e.Kind != LiveEventKind.ObjectBroken) Say(Snet2Tag.WorldEvent, Snet2LiveWire.Encode(e with { Player = "", X = e.X + _x, Y = e.Y + _y }), reliable: true);
                break;
            case Snet2Tag.NpcAct when Snet2LiveWire.TryDecode(tlv.Payload, out LiveNpcAct npc):
                Repeat(npc, nowMs);
                break;
            case Snet2Tag.VehicleAct when Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleAct car) && !entities.Owns(car.NetId):
                if (_cars.TryGetValue(car.NetId, out CarNews? known)) { known.Act = car; known.Told.Clear(); }
                else _cars[car.NetId] = new CarNews { Act = car };
                break;
            case Snet2Tag.VehicleShape when Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleShape piece) && !entities.Owns(piece.NetId):
                Join(piece);
                break;
        }
    }

    /// <summary>The movement of the player, moved aside. Null while nothing recent is known.</summary>
    /// <param name="car">The own car of the double, or zero.</param>
    public Snet2Tlv? Movement(uint sequence, uint car, TrailPoint? inCar, long nowMs)
    {
        if (Last is not { } p || nowMs - LastMs > 2000) return null;
        if (car == 0) inCar = null;
        bool drives = inCar is not null;
        Snet2MovementNode m = p with
        {
            PlayerId = botId, Sequence = sequence, X = inCar?.X ?? p.X + _x, Y = inCar?.Y ?? p.Y + _y, Z = inCar?.Z ?? p.Z,
            Seat = drives ? 0 : -1, VehNetId = drives ? car : 0, VehModel = drives ? p.VehModel : 0, PedModel = 0, DisplayName = "", WantedLevel = 0, Health = 200,
        };
        return new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(m));
    }

    /// <summary>What there is to say. A car that is created later is told everything then.</summary>
    public List<(Snet2Tlv Tlv, bool Reliable)> Step()
    {
        foreach (uint gone in _cars.Keys.Where(IsGone).ToList()) _cars.Remove(gone);
        foreach (uint gone in _shapes.Keys.Where(IsGone).ToList()) _shapes.Remove(gone);
        if (On)
        {
            foreach ((uint source, CarNews news) in _cars)
            {
                uint twin = TwinOf(source);
                if (twin == 0 || !entities.Owns(twin) || news.Told.ContainsKey(twin)) continue;
                news.Told[twin] = news.Act.Seq;
                Say(Snet2Tag.VehicleAct, Snet2LiveWire.Encode(news.Act with { NetId = twin, Seq = Next(twin) }), reliable: true);
            }
            foreach ((uint source, ShapeNews news) in _shapes)
            {
                uint twin = TwinOf(source);
                if (news.Whole is null || twin == 0 || !entities.Owns(twin) || !news.Told.Add(twin)) continue;
                foreach (LiveVehicleShape piece in LiveShape.Split(twin, Next(twin), news.Whole)) Say(Snet2Tag.VehicleShape, Snet2LiveWire.Encode(piece), reliable: true);
            }
        }
        var ready = new List<(Snet2Tlv, bool)>(_out);
        _out.Clear();
        return ready;
    }

    private bool IsGone(uint car) => !entities.Copies.ContainsKey(car) && TwinOf(car) == 0;
    private bool IsOriginal(string id) => id.Length > 0 && string.Equals(id, Original, StringComparison.OrdinalIgnoreCase);
    private void Say(Snet2Tag tag, byte[] payload, bool reliable) => _out.Add((new Snet2Tlv((byte)tag, payload), reliable));
    private uint Next(uint netId) => _seqs[netId] = _seqs.GetValueOrDefault(netId) + 1;

    private void Join(LiveVehicleShape piece)
    {
        if (!_shapes.TryGetValue(piece.NetId, out ShapeNews? news)) _shapes[piece.NetId] = news = new ShapeNews();
        if (news.Coming is null || news.Coming.Version != piece.Version) news.Coming = new LiveShapeBuilder(piece.Version, piece.Parts);
        if (news.Coming.Add(piece) is not { } whole) return;
        news.Whole = whole;
        news.Told.Clear();
    }

    private void Repeat(LivePlayerAct m)
    {
        bool aims = m.AimX != 0 || m.AimY != 0;
        // A blow needs somebody in front: the double gives it to the player.
        bool strikes = m.Strike != 0 && !Harmless;
        uint door = TwinOf(m.BoardCar);
        Say(Snet2Tag.PlayerAct, Snet2LiveWire.Encode(m with
        {
            Player = "", Seq = ++_acts, X = m.X + _x, Y = m.Y + _y, AimX = aims ? m.AimX + _x : 0, AimY = aims ? m.AimY + _y : 0,
            TargetPlayer = strikes ? Original : "", TargetNet = 0, Ride = 0,
            Board = door == 0 ? LiveBoard.None : m.Board, BoardCar = door,
        }), reliable: false);
    }

    private void Repeat(LiveNpcAct m, long nowMs)
    {
        uint twin = TwinOf(m.NetId);
        if (twin == 0 || !entities.Owns(twin)) return;
        Say(Snet2Tag.NpcAct, Snet2LiveWire.Encode(m with { NetId = twin, Seq = Next(twin) }), reliable: false);
        // A few points now and then: that is how the characters of somebody else hurt.
        if ((m.Flags & LiveNpcFlags.Firing) == 0 || !IsOriginal(m.TargetPlayer) || nowMs < _nextHurtMs) return;
        _nextHurtMs = nowMs + HurtEveryMs;
        Say(Snet2Tag.NpcHit, Snet2LiveWire.Encode(new LiveNpcHit(twin, Original, m.Weapon, HurtPoints)), reliable: true);
    }

    /// <summary>SHOT:player|from (3)|to (3)|weapon</summary>
    private void RepeatShot(string text)
    {
        if (!text.StartsWith("SHOT:", StringComparison.Ordinal)) return;
        string[] f = text[5..].Split('|');
        if (f.Length < 8 || !IsOriginal(f[0])) return;
        foreach ((int at, double by) in new[] { (1, _x), (2, _y), (4, _x), (5, _y) })
        {
            if (!double.TryParse(f[at], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return;
            f[at] = (v + by).ToString("0.00", CultureInfo.InvariantCulture);
        }
        f[0] = botId;
        Say(Snet2Tag.LegacyTextTunnel, Encoding.UTF8.GetBytes("SHOT:" + string.Join('|', f)), reliable: false);
    }
}
