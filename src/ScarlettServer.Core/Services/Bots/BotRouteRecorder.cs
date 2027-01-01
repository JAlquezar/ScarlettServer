using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Writes down what the game of one player says, without its name and with each car under a number of the route.</summary>
public sealed class BotRouteRecorder(string name, string playerId)
{
    private readonly object _gate = new();
    private readonly List<RouteStep> _steps = [];
    private readonly Dictionary<uint, uint> _cars = [];
    private long _startMs, _bytes;

    public string Name => name;
    public string PlayerId => playerId;
    /// <summary>It holds no more: it is time to save it.</summary>
    public bool Full { get; private set; }
    /// <summary>The model of a car that the server registers, or zero.</summary>
    public Func<uint, ulong> ModelOf { get; init; } = _ => 0;
    public Func<uint, LiveVehicleAct?> StateOf { get; init; } = _ => null;
    /// <summary>What it wears when it begins. Its game does not say it again until it changes.</summary>
    public byte[]? Look { get; init; }

    public void Hear(Snet2Tlv tlv, long nowMs)
    {
        lock (_gate)
        {
            switch ((Snet2Tag)tlv.Tag)
            {
                case Snet2Tag.NodeMovement when Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode m):
                    bool first = _steps.Count == 0;
                    uint car = m.Seat >= 0 && m.VehNetId != 0 ? Number(m, nowMs) : 0;
                    Add(tlv.Tag, Snet2NodeCodecs.EncodeMovement(m with { PlayerId = BotRoute.Who, DisplayName = "", BucketId = 0, WantedLevel = 0, VehNetId = car }), nowMs);
                    if (first && Look is { } worn) Dress(worn, nowMs);
                    break;
                // The rest only matters from the first place on.
                case var _ when _steps.Count == 0:
                    break;
                case Snet2Tag.NodeAppearance:
                    Dress(tlv.Payload, nowMs);
                    break;
                case Snet2Tag.PlayerAct when Snet2LiveWire.TryDecode(tlv.Payload, out LivePlayerAct act):
                    uint door = _cars.GetValueOrDefault(act.BoardCar);
                    Add(tlv.Tag, Snet2LiveWire.Encode(act with
                    {
                        Player = BotRoute.Who, TargetPlayer = "", TargetNet = 0, Ride = 0, BoardCar = door, Board = door == 0 ? LiveBoard.None : act.Board,
                    }), nowMs);
                    break;
                case Snet2Tag.WorldEvent when Snet2LiveWire.TryDecode(tlv.Payload, out LiveWorldEvent e):
                    Add(tlv.Tag, Snet2LiveWire.Encode(e with { Player = BotRoute.Who }), nowMs);
                    break;
                case Snet2Tag.Posture when Snet2BodyPose.TryRead(tlv.Payload, out _):
                    Add(tlv.Tag, Snet2BodyPose.WithSlot(tlv.Payload, 0), nowMs);
                    break;
                case Snet2Tag.VehicleAct when Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleAct state) && _cars.TryGetValue(state.NetId, out uint mine):
                    Add(tlv.Tag, Snet2LiveWire.Encode(state with { NetId = mine }), nowMs);
                    break;
                case Snet2Tag.VehicleShape when Snet2LiveWire.TryDecode(tlv.Payload, out LiveVehicleShape shape) && _cars.TryGetValue(shape.NetId, out uint dented):
                    Add(tlv.Tag, Snet2LiveWire.Encode(shape with { NetId = dented }), nowMs);
                    break;
                case Snet2Tag.LegacyTextTunnel when Encoding.UTF8.GetString(tlv.Payload) is { } text && text.StartsWith("SHOT:", StringComparison.Ordinal) && text.IndexOf('|') is > 0 and int cut:
                    Add(tlv.Tag, Encoding.UTF8.GetBytes($"SHOT:{BotRoute.Who}{text[cut..]}"), nowMs);
                    break;
            }
        }
    }

    /// <summary>Null when the player has not moved.</summary>
    public BotRoute? Finish()
    {
        lock (_gate) return BotRoute.From(_steps.ToList());
    }

    private void Dress(byte[] payload, long nowMs)
    {
        if (Snet2NodeCodecs.TryDecodeAppearance(payload, out Snet2AppearanceNode look))
            Add((byte)Snet2Tag.NodeAppearance, Snet2NodeCodecs.EncodeAppearance(look with { PlayerId = BotRoute.Who }), nowMs);
    }

    private uint Number(Snet2MovementNode m, long nowMs)
    {
        bool known = _cars.TryGetValue(m.VehNetId, out uint number);
        if (!known) _cars[m.VehNetId] = number = BotRoute.FirstCar + (uint)_cars.Count;
        // At the wheel its game says where the car is, many times each second. The server hears less of a car that nobody else sees.
        const double Degrees = 180 / Math.PI;
        var at = new TrailPoint(m.X, m.Y, m.Z, m.HeadingRad, m.HasRot3 ? m.RotPitch * Degrees : 0, m.HasRot3 ? m.RotRoll * Degrees : 0);
        ulong model = ModelOf(m.VehNetId);
        Add(BotRoute.CarTag, BotRoute.Write(new RouteCar(0, number, model != 0 ? model : m.VehModel, at, m.VelX, m.VelY)), nowMs);
        // What its game said of it before is not said again.
        if (!known && StateOf(m.VehNetId) is { } state) Add((byte)Snet2Tag.VehicleAct, Snet2LiveWire.Encode(state with { NetId = number }), nowMs);
        return number;
    }

    private void Add(byte tag, byte[] payload, long nowMs)
    {
        if (_steps.Count == 0) _startMs = nowMs;
        long at = nowMs - _startMs;
        Full = Full || at > BotRoute.MostMs || _bytes + payload.Length > BotRoute.MostBytes;
        if (Full) return;
        _bytes += payload.Length;
        _steps.Add(new RouteStep((int)at, tag, payload));
    }
}
