namespace ScarlettServer.Services.Net;

/// <summary>One piece of the shape of a vehicle. The pieces of the same version together are a <see cref="LiveShape"/>.</summary>
public sealed record LiveVehicleShape(uint NetId, uint Version, byte Part, byte Parts, byte[] Bytes);

/// <summary>An object of the map that somebody pushed. Its model and its first place say which one it is.</summary>
public sealed record LiveObjectMove
{
    /// <summary>Written by the server.</summary>
    public string Player { get; init; } = "";
    public uint Seq { get; init; }
    /// <summary>It does not move any more.</summary>
    public bool Rest { get; init; }
    public ulong Model { get; init; }
    public double HomeX { get; init; }
    public double HomeY { get; init; }
    public double HomeZ { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    /// <summary>Degrees.</summary>
    public double Pitch { get; init; }
    public double Roll { get; init; }
    public double Yaw { get; init; }
}

/// <summary>
/// How the body of a vehicle is bent: where its points are, which groups of the model they belong to, and which parts have come off.
/// The server does not look at it. It only checks that it is one, because every game will copy it into its own memory.
/// </summary>
public static class LiveShape
{
    public const int PartBytes = 900, MaxParts = 16, MaxPoints = 2048, MaxGroups = 256, MaxLoose = 64, MaxGroupNumber = 4096;

    public static bool IsValid(ReadOnlySpan<byte> b)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        if (!(r.U16(out ushort points) & r.U16(out ushort groups) & r.U16(out ushort loose))) return false;
        if (points > MaxPoints || groups > MaxGroups || loose > MaxLoose || (points == 0) != (groups == 0)) return false;
        if (b.Length != 6 + points * 6 + groups * 2 + loose * 4) return false;
        // The groups are numbers of the model, in order. The game itself checks that they have as many points as arrive.
        for (int i = 0, last = -1; i < groups; i++)
        {
            int at = 6 + points * 6 + i * 2, group = b[at] | b[at + 1] << 8;
            if (group <= last || group >= MaxGroupNumber) return false;
            last = group;
        }
        return true;
    }

    public static IEnumerable<LiveVehicleShape> Split(uint netId, uint version, byte[] shape)
    {
        int parts = Math.Max(1, (shape.Length + PartBytes - 1) / PartBytes);
        for (int i = 0; i < parts; i++)
            yield return new LiveVehicleShape(netId, version, (byte)i, (byte)parts, shape[(i * PartBytes)..Math.Min(shape.Length, (i + 1) * PartBytes)]);
    }
}

/// <summary>Joins the pieces of one shape, whatever their order.</summary>
public sealed class LiveShapeBuilder(uint version, int parts)
{
    private readonly byte[]?[] _parts = new byte[]?[parts];

    public uint Version => version;
    public int Parts => parts;

    /// <summary>The whole shape when this was the last piece that was missing.</summary>
    public byte[]? Add(LiveVehicleShape piece)
    {
        if (piece.Part >= _parts.Length) return null;
        _parts[piece.Part] = piece.Bytes;
        return _parts.Any(p => p is null) ? null : _parts.SelectMany(p => p!).ToArray();
    }
}

public static partial class Snet2LiveWire
{
    public static byte[] Encode(LiveVehicleShape m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U32(m.NetId); w.U32(m.Version); w.U8(m.Part); w.U8(m.Parts);
        w.Bytes(m.Bytes, 0, m.Bytes.Length);
        return w.ToArray();
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveVehicleShape m)
    {
        const int Head = 10;
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U32(out uint netId) & r.U32(out uint version) & r.U8(out byte part) & r.U8(out byte parts)
            && parts is >= 1 and <= LiveShape.MaxParts && part < parts && b.Length is > Head and <= Head + LiveShape.PartBytes;
        m = new LiveVehicleShape(netId, version, part, parts, ok ? b[Head..].ToArray() : []);
        return ok;
    }

    public static byte[] Encode(LiveObjectMove m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.PeerId(m.Player); w.U32(m.Seq); w.U8(m.Rest ? (byte)1 : (byte)0); w.U64(m.Model);
        Place(w, m.HomeX, m.HomeY, m.HomeZ);
        Place(w, m.X, m.Y, m.Z);
        w.I16(Snet2EntityCodecs.QuantCms(m.Pitch)); w.I16(Snet2EntityCodecs.QuantCms(m.Roll)); w.I16(Snet2EntityCodecs.QuantCms(m.Yaw));
        return w.ToArray();
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveObjectMove m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.PeerId(out string player) & r.U32(out uint seq) & r.U8(out byte rest) & r.U64(out ulong model)
            & Place(ref r, out double hx, out double hy, out double hz) & Place(ref r, out double x, out double y, out double z)
            & r.I16(out short pitch) & r.I16(out short roll) & r.I16(out short yaw) && model != 0;
        m = new LiveObjectMove
        {
            Player = player, Seq = seq, Rest = rest == 1, Model = model, HomeX = hx, HomeY = hy, HomeZ = hz, X = x, Y = y, Z = z,
            Pitch = pitch * 0.01, Roll = roll * 0.01, Yaw = yaw * 0.01,
        };
        return ok;
    }
}
