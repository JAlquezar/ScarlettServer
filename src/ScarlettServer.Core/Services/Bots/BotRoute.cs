using System.IO.Compression;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>One thing that the game of the player said, and when.</summary>
public readonly record struct RouteStep(int AtMs, byte Tag, byte[] Payload);

/// <summary>Where the car of the player was. The number is of this route: the one that it had in the server means nothing later.</summary>
public readonly record struct RouteCar(int AtMs, uint Id, ulong Model, TrailPoint At, double Vx, double Vy);

/// <summary>
/// What a player did for a while, as its game told it: the body, the actions, the shots and the car. It does not say who it was.
/// A file may come from somebody else, so what is not one of these messages is not read.
/// </summary>
public sealed class BotRoute
{
    /// <summary>The name that its player has inside.</summary>
    public const string Who = "scarlett-route";
    public const int MostMs = 10 * 60_000, MostBytes = 32 << 20;
    /// <summary>Not a message of the network: a <see cref="RouteCar"/>.</summary>
    public const byte CarTag = 0;
    /// <summary>The numbers of its cars begin here, far from those of a server.</summary>
    public const uint FirstCar = 0xB0800001;
    private const int MostPayload = 4096;
    private static readonly byte[] Mark = "SCROUTE1"u8.ToArray();

    private BotRoute(IReadOnlyList<RouteStep> steps)
    {
        Steps = steps;
        Cars = steps.Where(s => s.Tag == CarTag).Select(s => { _ = TryReadCar(s, out RouteCar car); return car; }).ToList();
        foreach (RouteStep s in steps)
        {
            if (s.Tag != (byte)Snet2Tag.NodeMovement || !Snet2NodeCodecs.TryDecodeMovement(s.Payload, out Snet2MovementNode m)) continue;
            Start = new TrailPoint(m.X, m.Y, m.Z, m.HeadingRad, 0, 0);
            break;
        }
    }

    public IReadOnlyList<RouteStep> Steps { get; }
    public IReadOnlyList<RouteCar> Cars { get; }
    public TrailPoint Start { get; }
    public int LengthMs => Steps[^1].AtMs;

    /// <summary>Null when there is nobody moving in it.</summary>
    public static BotRoute? From(IReadOnlyList<RouteStep> steps) =>
        steps.Any(s => s.Tag == (byte)Snet2Tag.NodeMovement) ? new BotRoute(steps) : null;

    public static byte[] Write(RouteCar car)
    {
        byte[] b = new byte[44];
        using var w = new BinaryWriter(new MemoryStream(b));
        w.Write(car.Id); w.Write(car.Model);
        foreach (double v in new[] { car.At.X, car.At.Y, car.At.Z, car.At.Yaw, car.At.Pitch, car.At.Roll, car.Vx, car.Vy }) w.Write((float)v);
        return b;
    }

    private static bool TryReadCar(RouteStep s, out RouteCar car)
    {
        car = default;
        if (s.Payload.Length != 44) return false;
        using var r = new BinaryReader(new MemoryStream(s.Payload));
        uint id = r.ReadUInt32();
        ulong model = r.ReadUInt64();
        var v = new double[8];
        for (int i = 0; i < v.Length; i++) if (!double.IsFinite(v[i] = r.ReadSingle())) return false;
        car = new RouteCar(s.AtMs, id, model, new TrailPoint(v[0], v[1], v[2], v[3], v[4], v[5]), v[6], v[7]);
        return true;
    }

    public void Save(Stream to)
    {
        to.Write(Mark);
        using var packed = new DeflateStream(to, CompressionLevel.Optimal, leaveOpen: true);
        using var w = new BinaryWriter(packed);
        int before = 0;
        foreach (RouteStep s in Steps)
        {
            w.Write7BitEncodedInt(s.AtMs - before);
            before = s.AtMs;
            w.Write(s.Tag);
            w.Write((ushort)s.Payload.Length);
            w.Write(s.Payload);
        }
    }

    /// <summary>Null when the file is not a route, or it is damaged.</summary>
    public static BotRoute? Load(Stream from)
    {
        try
        {
            byte[] mark = new byte[Mark.Length];
            if (from.ReadAtLeast(mark, mark.Length, throwOnEndOfStream: false) != mark.Length || !mark.AsSpan().SequenceEqual(Mark)) return null;
            using var r = new BinaryReader(new DeflateStream(from, CompressionMode.Decompress));
            var steps = new List<RouteStep>();
            long bytes = 0, at = 0;
            while (TryReadByte(r, out byte first))
            {
                at += ReadRest(r, first);
                var step = new RouteStep((int)Math.Min(at, int.MaxValue), r.ReadByte(), r.ReadBytes(r.ReadUInt16()));
                bytes += step.Payload.Length;
                if (at > MostMs || bytes > MostBytes || !Reads(step)) return null;
                steps.Add(step);
            }
            return From(steps);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException) { return null; }
    }

    private static bool TryReadByte(BinaryReader r, out byte b)
    {
        int read = r.BaseStream.ReadByte();
        b = (byte)Math.Max(0, read);
        return read >= 0;
    }

    /// <summary>Seven bits in each byte, and the eighth says that there are more.</summary>
    private static long ReadRest(BinaryReader r, byte b)
    {
        long value = b & 0x7F;
        for (int shift = 7; (b & 0x80) != 0; shift += 7)
        {
            if (shift > 28) throw new InvalidDataException();
            b = r.ReadByte();
            value |= (long)(b & 0x7F) << shift;
        }
        return value;
    }

    private static bool Reads(RouteStep s) => s.Payload.Length <= MostPayload && (s.Tag == CarTag ? TryReadCar(s, out _) : (Snet2Tag)s.Tag switch
    {
        Snet2Tag.NodeMovement => Snet2NodeCodecs.TryDecodeMovement(s.Payload, out Snet2MovementNode m) && double.IsFinite(m.X) && double.IsFinite(m.Y) && double.IsFinite(m.Z),
        Snet2Tag.NodeAppearance => Snet2NodeCodecs.TryDecodeAppearance(s.Payload, out _),
        Snet2Tag.PlayerAct => Snet2LiveWire.TryDecode(s.Payload, out LivePlayerAct _),
        Snet2Tag.WorldEvent => Snet2LiveWire.TryDecode(s.Payload, out LiveWorldEvent _),
        Snet2Tag.VehicleAct => Snet2LiveWire.TryDecode(s.Payload, out LiveVehicleAct _),
        Snet2Tag.VehicleShape => Snet2LiveWire.TryDecode(s.Payload, out LiveVehicleShape _),
        Snet2Tag.Posture => Snet2BodyPose.TryRead(s.Payload, out _),
        Snet2Tag.LegacyTextTunnel => Encoding.UTF8.GetString(s.Payload).StartsWith($"SHOT:{Who}|", StringComparison.Ordinal),
        _ => false,
    });
}
