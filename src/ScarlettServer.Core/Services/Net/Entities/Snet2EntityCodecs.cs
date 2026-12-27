using System.Buffers.Binary;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Binary codecs for the unified entity registry protocol. The layouts are shared
/// byte-for-byte with ScarlettNet's Snet2Protocol.h; all integers are little-endian.
/// </summary>
public static partial class Snet2EntityCodecs
{
    private const int MaxPeerIdBytes = 64;
    private const int MaxSeats = 8;
    /// <summary>Keeps an EntityCreate inside one datagram.</summary>
    public const int MaxMetadataBytes = 1024;
    public const int MaxRulesCells = 64;
    public const int MaxStateItems = 60;

    public static byte[] EncodeEntitySpawnReq(Snet2EntitySpawnReq n)
    {
        var w = new Writer();
        w.U32(n.RequestId);
        w.U8((byte)n.Kind);
        w.U8((byte)n.Origin);
        w.U16(n.Flags);
        w.U64(n.ModelHash);
        w.I32(QuantMm(n.X));
        w.I32(QuantMm(n.Y));
        w.I32(QuantMm(n.Z));
        w.U16(QuantHeading(n.HeadingRad));
        w.U16(0);
        w.I32(n.Health);
        WriteMetadata(w, n.Metadata);
        return w.ToArray();
    }

    public static byte[] EncodeSpawnPermit(Snet2SpawnPermit n)
    {
        var w = new Writer();
        w.U32(n.RequestId);
        w.U32(n.NetId);
        w.U32(n.OwnerEpoch);
        w.U8((byte)n.Result);
        w.U8((byte)n.Kind);
        w.U8((byte)n.Origin);
        w.U8(0);
        return w.ToArray();
    }

    public static byte[] EncodeEntityCreate(Snet2EntityCreate n)
    {
        var w = new Writer();
        w.U32(n.NetId);
        w.I32(n.Bucket);
        w.U8(n.SchemaVersion);
        w.U8((byte)n.Kind);
        w.U8((byte)n.Origin);
        w.U8((byte)((n.Damage is not null ? 1 : 0) | (n.IsTrailer ? 2 : 0) | (n.ServerOwned ? 4 : 0)));
        w.U64(n.ModelHash);
        w.PeerId(n.OwnerPeerId);
        w.U32(n.OwnerEpoch);
        w.I32(QuantMm(n.X));
        w.I32(QuantMm(n.Y));
        w.I32(QuantMm(n.Z));
        w.U16(QuantHeading(n.YawRaw));
        w.I16(QuantCdeg(n.PitchDeg));
        w.I16(QuantCdeg(n.RollDeg));
        w.I16(QuantCms(n.VelX));
        w.I16(QuantCms(n.VelY));
        w.I16(QuantCms(n.VelZ));
        w.I32(n.Health);
        w.U32(n.StateFlags);
        w.U32(n.Scenario);
        w.I16(QuantSteer(n.Steer));
        w.I16(QuantCms(n.FwdSpeed));
        w.U32(n.LinkedNetId);
        WriteSeats(w, n.SeatOccupants);
        WriteMetadata(w, n.Metadata);
        if (n.Damage is not null)
            WriteDamage(w, n.Damage);
        return w.ToArray();
    }

    public static byte[] EncodeEntitySnapshot(Snet2EntitySnapshot n)
    {
        ushort flags = 0;
        if (n.SeatOccupants is not null) flags |= 1;
        if (n.Metadata is not null) flags |= 2;
        if (n.Damage is not null) flags |= 4;

        var w = new Writer();
        w.U32(n.NetId);
        w.U32(n.OwnerEpoch);
        w.U32(n.Sequence);
        w.U16(flags);
        w.U16(n.SentMs);
        w.I32(QuantMm(n.X));
        w.I32(QuantMm(n.Y));
        w.I32(QuantMm(n.Z));
        w.U16(QuantHeading(n.YawRaw));
        w.I16(QuantCdeg(n.PitchDeg));
        w.I16(QuantCdeg(n.RollDeg));
        w.I16(QuantCms(n.VelX));
        w.I16(QuantCms(n.VelY));
        w.I16(QuantCms(n.VelZ));
        w.I32(n.Health);
        w.U32(n.StateFlags);
        w.U32(n.Scenario);
        w.I16(QuantSteer(n.Steer));
        w.I16(QuantCms(n.FwdSpeed));
        w.U32(n.LinkedNetId);
        if ((flags & 1) != 0) WriteSeats(w, n.SeatOccupants!);
        if ((flags & 2) != 0) WriteMetadata(w, n.Metadata!);
        if ((flags & 4) != 0) WriteDamage(w, n.Damage!);
        return w.ToArray();
    }

    public static byte[] EncodeEntityDespawn(Snet2EntityDespawn n)
    {
        var w = new Writer();
        w.U32(n.NetId);
        w.U8((byte)n.Reason);
        w.U8(0); w.U8(0); w.U8(0);
        return w.ToArray();
    }

    public static byte[] EncodeOwnerClaimReq(Snet2OwnerClaimReq n)
    {
        var w = new Writer();
        w.U32(n.NetId);
        w.U32(n.RequestId);
        w.U8((byte)n.Reason);
        w.I8(n.RequestedSeat);
        w.U16(0);
        return w.ToArray();
    }

    public static byte[] EncodeOwnerTransfer(Snet2OwnerTransfer n)
    {
        var w = new Writer();
        w.U32(n.NetId);
        w.U32(n.OwnerEpoch);
        w.U8((byte)n.Origin);
        w.U8((byte)n.Reason);
        w.U16(n.Flags);
        w.PeerId(n.OwnerPeerId);
        return w.ToArray();
    }

    public static byte[] EncodeEntityRules(Snet2EntityRules n)
    {
        var w = new Writer();
        w.U8((byte)n.Mode);
        w.U8(n.Flags);
        w.U16(n.CellSizeMeters);
        w.U32(n.Generation);
        int count = Math.Min(MaxRulesCells, n.OwnCells.Length);
        w.U8((byte)count);
        for (int i = 0; i < count; i++)
        {
            w.I16(n.OwnCells[i].X);
            w.I16(n.OwnCells[i].Y);
        }
        if (n.Rates != default)
        {
            w.U8((byte)n.Rates.Foot);
            w.U8((byte)n.Rates.Cars);
            w.U8((byte)n.Rates.Traffic);
        }
        return w.ToArray();
    }

    public static byte[] EncodeEntityState(IReadOnlyList<Snet2EntityStateItem> items)
    {
        var w = new Writer();
        int count = Math.Min(MaxStateItems, items.Count);
        w.U8((byte)count);
        for (int i = 0; i < count; i++)
        {
            w.U32(items[i].NetId);
            w.U32(items[i].OwnerEpoch);
            w.U8((byte)items[i].State);
        }
        return w.ToArray();
    }

    public static byte[] EncodeEntityDamage(Snet2EntityDamage n)
    {
        var w = new Writer();
        w.U32(n.NetId);
        w.U32(n.WeaponHash);
        w.U16(n.Amount);
        w.U8((byte)n.Kind);
        w.U8(n.Component);
        w.PeerId(n.AttackerId);
        return w.ToArray();
    }

    private static void WriteSeats(Writer w, Snet2SeatOccupant[] seats)
    {
        int count = Math.Min(MaxSeats, seats.Length);
        w.U8((byte)count);
        for (int i = 0; i < count; i++)
        {
            Snet2SeatOccupant s = seats[i];
            w.I8(s.Seat);
            w.U8(s.OccupantKind);
            if (s.OccupantKind == 2) w.PeerId(s.PeerId);
            else w.U32(s.EntityNetId);
        }
    }

    private static void WriteMetadata(Writer w, byte[]? metadata)
    {
        byte[] bytes = metadata ?? Array.Empty<byte>();
        int len = Math.Min(MaxMetadataBytes, bytes.Length);
        w.U16((ushort)len);
        w.Bytes(bytes, 0, len);
    }

    private static void WriteDamage(Writer w, Snet2VehicleDamageNode d)
    {
        w.I16(d.EngineHp);
        w.I16(d.BodyHp);
        w.U8(d.TyreMask);
        w.U8(d.DoorMask);
        w.U8(d.WindowMask);
        byte[] zones = d.DeformZones ?? Array.Empty<byte>();
        for (int i = 0; i < 8; i++) w.U8(i < zones.Length ? zones[i] : (byte)0);
    }

    internal static int QuantMm(double m) =>
        double.IsFinite(m) ? (int)Math.Clamp(Math.Round(m * 1000.0), -2_000_000_000.0, 2_000_000_000.0) : 0;

    internal static short QuantCms(double mps) =>
        double.IsFinite(mps) ? (short)Math.Clamp(Math.Round(mps * 100.0), -32767.0, 32767.0) : (short)0;

    private static short QuantCdeg(double deg) =>
        double.IsFinite(deg) ? (short)Math.Clamp(Math.Round(deg * 100.0), -32767.0, 32767.0) : (short)0;

    private static short QuantSteer(float v) =>
        float.IsFinite(v) ? (short)Math.Clamp(MathF.Round(v * 32767f), -32767f, 32767f) : (short)0;

    internal static ushort QuantHeading(double rad)
    {
        if (!double.IsFinite(rad)) return 0;
        double twoPi = Math.PI * 2.0;
        double m = rad % twoPi;
        if (m < 0) m += twoPi;
        return (ushort)Math.Clamp((int)Math.Round(m * (65536.0 / twoPi)), 0, 65535);
    }

    internal sealed class Writer
    {
        private readonly List<byte> _b = new();

        public void U8(byte v) => _b.Add(v);
        public void I8(sbyte v) => _b.Add((byte)v);
        public void U16(ushort v)
        {
            _b.Add((byte)v);
            _b.Add((byte)(v >> 8));
        }
        public void I16(short v) => U16((ushort)v);
        public void U32(uint v)
        {
            Span<byte> t = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(t, v);
            _b.Add(t[0]); _b.Add(t[1]); _b.Add(t[2]); _b.Add(t[3]);
        }
        public void I32(int v) => U32((uint)v);
        public void U64(ulong v)
        {
            Span<byte> t = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(t, v);
            for (int i = 0; i < 8; i++) _b.Add(t[i]);
        }
        public void Bytes(byte[] bytes, int offset, int count)
        {
            for (int i = 0; i < count; i++) _b.Add(bytes[offset + i]);
        }
        public void PeerId(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            int len = Math.Min(MaxPeerIdBytes, bytes.Length);
            U8((byte)len);
            Bytes(bytes, 0, len);
        }
        public byte[] ToArray() => _b.ToArray();
    }
}
