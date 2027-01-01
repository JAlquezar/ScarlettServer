using System.Buffers.Binary;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>
/// Tolerant binary TLV payload codecs for quantized movement, vehicle damage v2,
/// character appearance, routing bucket assignment, and vehicle ownership migration.
/// Trailing extra bytes are safely ignored to preserve forward/backward crossplay.
/// </summary>
public static class Snet2NodeCodecs
{
    public static byte[] EncodeMovement(Snet2MovementNode n)
    {
        byte[] pid = Encoding.UTF8.GetBytes(n.PlayerId);
        int pidLen = Math.Min(64, pid.Length);
        bool hasTail = !string.IsNullOrEmpty(n.DisplayName) || n.WantedLevel != 0 || n.HasRot3 || n.HasAimTarget || n.StampMs != 0;
        byte[] nameBytes = hasTail && !string.IsNullOrEmpty(n.DisplayName)
            ? Encoding.UTF8.GetBytes(n.DisplayName)
            : Array.Empty<byte>();
        int nameLen = Math.Min(32, nameBytes.Length);
        int tailLen = hasTail
            ? (4 + nameLen + (n.HasRot3 ? 6 : 0) + (n.HasAimTarget ? 12 : 0) + (n.StampMs != 0 ? 4 : 0))
            : 0;
        byte[] b = new byte[1 + pidLen + 4 + 12 + 2 + 6 + 5 + 2 + 4 + 8 + 8 + 4 + 4 + 4 + 4 + 2 + 2 + 4 + 4 + tailLen];
        int p = 0;
        b[p++] = (byte)pidLen; pid.AsSpan(0, pidLen).CopyTo(b.AsSpan(p)); p += pidLen;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.Sequence); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.X)); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.Y)); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.Z)); p += 4;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(p, 2), QuantHeading(n.HeadingRad)); p += 2;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCms(n.VelX)); p += 2;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCms(n.VelY)); p += 2;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCms(n.VelZ)); p += 2;
        Snet2Wire.PackQuat40(n.QuatW, n.QuatX, n.QuatY, n.QuatZ, b.AsSpan(p, 5)); p += 5;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), (short)Math.Clamp(n.Seat, -128, 127)); p += 2;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.VehNetId); p += 4;
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(p, 8), n.VehModel); p += 8;
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(p, 8), n.PedModel); p += 8;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.WeaponHash); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), n.Health); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), n.Armour); p += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.CombatFlags); p += 4;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), (short)Math.Clamp((int)MathF.Round(n.VehSteer * 32767f), -32767, 32767)); p += 2;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCms(n.VehFwdSpeed)); p += 2;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.VehFlags); p += 4;
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), n.BucketId); p += 4;
        if (hasTail)
        {
            b[p++] = 0xA1;
            b[p++] = (byte)nameLen;
            if (nameLen > 0) { nameBytes.AsSpan(0, nameLen).CopyTo(b.AsSpan(p)); p += nameLen; }
            b[p++] = (byte)Math.Clamp(n.WantedLevel, (byte)0, (byte)5);
            byte extFlags = (byte)((n.HasRot3 ? 1 : 0) | (n.HasAimTarget ? 2 : 0) | (n.StampMs != 0 ? 4 : 0));
            b[p++] = extFlags;
            if (n.HasRot3)
            {
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCdeg(n.RotPitch)); p += 2;
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCdeg(n.RotRoll)); p += 2;
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p, 2), QuantCdeg(n.RotYaw)); p += 2;
            }
            if (n.HasAimTarget)
            {
                BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.AimX)); p += 4;
                BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.AimY)); p += 4;
                BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p, 4), QuantMm(n.AimZ)); p += 4;
            }
            if (n.StampMs != 0) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.StampMs);
        }
        return b;
    }

    public static bool TryDecodeMovement(ReadOnlySpan<byte> b, out Snet2MovementNode node)
    {
        node = default!;
        if (b.Length < 1) return false;
        int p = 0;
        int pidLen = b[p++];
        if (b.Length < 1 + pidLen + 75) return false;
        string pid = Encoding.UTF8.GetString(b.Slice(p, pidLen)); p += pidLen;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        double x = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000.0; p += 4;
        double y = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000.0; p += 4;
        double z = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000.0; p += 4;
        double hdg = BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(p, 2)) * (Math.PI * 2.0 / 65536.0); p += 2;
        double vx = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100.0; p += 2;
        double vy = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100.0; p += 2;
        double vz = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100.0; p += 2;
        (float qw, float qx, float qy, float qz) = Snet2Wire.UnpackQuat40(b.Slice(p, 5)); p += 5;
        int seat = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)); p += 2;
        uint vehNetId = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        ulong vehModel = BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(p, 8)); p += 8;
        ulong pedModel = BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(p, 8)); p += 8;
        uint wpn = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        int hp = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)); p += 4;
        int arm = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)); p += 4;
        uint cflags = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        float steer = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 32767f; p += 2;
        float fwd = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100f; p += 2;
        uint vflags = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        int bucketId = 0;
        if (p + 4 <= b.Length)
        {
            bucketId = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4));
            p += 4;
        }
        string displayName = "";
        byte wanted = 0;
        bool hasRot3 = false, hasAim = false;
        float rotPitch = 0f, rotRoll = 0f, rotYaw = 0f, aimX = 0f, aimY = 0f, aimZ = 0f;
        uint stamp = 0;
        if (p + 4 <= b.Length && b[p] == 0xA1)
        {
            int nl = b[p + 1];
            if (nl <= 32 && p + 4 + nl <= b.Length)
            {
                p += 2;
                displayName = nl > 0 ? Encoding.UTF8.GetString(b.Slice(p, nl)) : "";
                p += nl;
                wanted = Math.Clamp(b[p++], (byte)0, (byte)5);
                byte ext = b[p++];
                if ((ext & 1) != 0 && p + 6 <= b.Length)
                {
                    rotPitch = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100f; p += 2;
                    rotRoll = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100f; p += 2;
                    rotYaw = BinaryPrimitives.ReadInt16LittleEndian(b.Slice(p, 2)) / 100f; p += 2;
                    hasRot3 = true;
                }
                if ((ext & 2) != 0 && p + 12 <= b.Length)
                {
                    aimX = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000f; p += 4;
                    aimY = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000f; p += 4;
                    aimZ = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(p, 4)) / 1000f; p += 4;
                    hasAim = true;
                }
                if ((ext & 4) != 0 && p + 4 <= b.Length) stamp = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4));
            }
        }

        node = new Snet2MovementNode(
            pid, seq, x, y, z, hdg, vx, vy, vz, qw, qx, qy, qz,
            seat, vehNetId, vehModel, pedModel, wpn, hp, arm, cflags,
            steer, fwd, vflags, bucketId,
            displayName, wanted, hasRot3, rotPitch, rotRoll, rotYaw,
            hasAim, aimX, aimY, aimZ, stamp);
        return true;
    }

    public static byte[] EncodeVehicleDamage(Snet2VehicleDamageNode n)
    {
        byte[] b = new byte[4 + 2 + 2 + 3 + 8];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0, 4), n.VehNetId);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(4, 2), n.EngineHp);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(6, 2), n.BodyHp);
        b[8] = n.TyreMask; b[9] = n.DoorMask; b[10] = n.WindowMask;
        int copy = Math.Min(8, n.DeformZones.Length);
        n.DeformZones.AsSpan(0, copy).CopyTo(b.AsSpan(11));
        return b;
    }

    public static bool TryDecodeVehicleDamage(ReadOnlySpan<byte> b, out Snet2VehicleDamageNode node)
    {
        node = default!;
        if (b.Length < 11) return false;
        byte[] zones = new byte[8];
        if (b.Length >= 19) b.Slice(11, 8).CopyTo(zones);
        node = new Snet2VehicleDamageNode(
            BinaryPrimitives.ReadUInt32LittleEndian(b[..4]),
            BinaryPrimitives.ReadInt16LittleEndian(b.Slice(4, 2)),
            BinaryPrimitives.ReadInt16LittleEndian(b.Slice(6, 2)),
            b[8], b[9], b[10], zones);
        return true;
    }

    /// <summary>As many pieces as a character of the game can wear.</summary>
    public const int MaxWorn = 64;

    public static byte[] EncodeAppearance(Snet2AppearanceNode n)
    {
        byte[] pid = Encoding.UTF8.GetBytes(n.PlayerId);
        int pidLen = Math.Min(64, pid.Length);
        int count = Math.Min(32, n.OutfitItems.Length);
        int worn = Math.Min(MaxWorn, n.Worn.Length);
        byte[] b = new byte[1 + pidLen + 8 + 1 + count * 4 + (worn > 0 ? 1 + worn * 8 : 0)];
        int p = 0;
        b[p++] = (byte)pidLen; pid.AsSpan(0, pidLen).CopyTo(b.AsSpan(p)); p += pidLen;
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(p, 8), n.PedModel); p += 8;
        b[p++] = (byte)count;
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), n.OutfitItems[i]);
            p += 4;
        }
        // Older versions stop reading before this.
        if (worn > 0) b[p++] = (byte)worn;
        for (int i = 0; i < worn; i++, p += 8) BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(p, 8), n.Worn[i]);
        return b;
    }

    public static bool TryDecodeAppearance(ReadOnlySpan<byte> b, out Snet2AppearanceNode node)
    {
        node = default!;
        if (b.Length < 10) return false;
        int p = 0;
        int pidLen = b[p++];
        if (b.Length < 1 + pidLen + 9) return false;
        string pid = Encoding.UTF8.GetString(b.Slice(p, pidLen)); p += pidLen;
        ulong pedModel = BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(p, 8)); p += 8;
        int count = b[p++];
        if (b.Length < p + count * 4) return false;
        uint[] items = new uint[count];
        for (int i = 0; i < count; i++)
        {
            items[i] = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4));
            p += 4;
        }
        ulong[] worn = [];
        if (b.Length > p)
        {
            int many = b[p++];
            if (many > MaxWorn || b.Length < p + many * 8) return false;
            worn = new ulong[many];
            for (int i = 0; i < many; i++, p += 8) worn[i] = BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(p, 8));
        }
        node = new Snet2AppearanceNode(pid, pedModel, items) { Worn = worn };
        return true;
    }

    public static byte[] EncodeBucketAssign(Snet2BucketAssign n)
    {
        byte[] w = Encoding.UTF8.GetBytes(n.WeatherOverride);
        int wl = Math.Min(16, w.Length);
        byte[] b = new byte[4 + 1 + wl + 4];
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(0, 4), n.BucketId);
        b[4] = (byte)wl;
        w.AsSpan(0, wl).CopyTo(b.AsSpan(5));
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(5 + wl, 2), n.HourOverride);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(7 + wl, 2), n.MinuteOverride);
        return b;
    }

    public static bool TryDecodeBucketAssign(ReadOnlySpan<byte> b, out Snet2BucketAssign assign)
    {
        assign = default!;
        if (b.Length < 5) return false;
        int bucketId = BinaryPrimitives.ReadInt32LittleEndian(b[..4]);
        int wl = b[4];
        string weather = (5 + wl <= b.Length) ? Encoding.UTF8.GetString(b.Slice(5, wl)) : "";
        short hr = (5 + wl + 4 <= b.Length) ? BinaryPrimitives.ReadInt16LittleEndian(b.Slice(5 + wl, 2)) : (short)-1;
        short mn = (5 + wl + 4 <= b.Length) ? BinaryPrimitives.ReadInt16LittleEndian(b.Slice(7 + wl, 2)) : (short)-1;
        assign = new Snet2BucketAssign(bucketId, weather, hr, mn);
        return true;
    }

    public static byte[] EncodeVehicleOwnership(Snet2VehicleOwnership o)
    {
        byte[] pid = Encoding.UTF8.GetBytes(o.OwnerPlayerId);
        int pl = Math.Min(64, pid.Length);
        byte[] b = new byte[4 + 4 + 1 + pl];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0, 4), o.VehNetId);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4, 4), o.Epoch);
        b[8] = (byte)pl;
        pid.AsSpan(0, pl).CopyTo(b.AsSpan(9));
        return b;
    }

    public static bool TryDecodeVehicleOwnership(ReadOnlySpan<byte> b, out Snet2VehicleOwnership o)
    {
        o = default!;
        if (b.Length < 9) return false;
        uint vid = BinaryPrimitives.ReadUInt32LittleEndian(b[..4]);
        uint ep = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(4, 4));
        int pl = b[8];
        if (9 + pl > b.Length) return false;
        string owner = Encoding.UTF8.GetString(b.Slice(9, pl));
        o = new Snet2VehicleOwnership(vid, owner, ep);
        return true;
    }

    public static byte[] EncodeVoiceFrame(Snet2VoiceFrame f)
    {
        byte[] sid = Encoding.UTF8.GetBytes(f.SenderId ?? "");
        int sl = Math.Min(64, sid.Length);
        int plen = Math.Clamp(f.Payload?.Length ?? 0, 0, 512);
        byte[] b = new byte[1 + 1 + 4 + 1 + sl + 2 + plen];
        int p = 0;
        b[p++] = f.Codec;
        b[p++] = f.Channel;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p, 4), f.Sequence); p += 4;
        b[p++] = (byte)sl;
        sid.AsSpan(0, sl).CopyTo(b.AsSpan(p)); p += sl;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(p, 2), (ushort)plen); p += 2;
        if (plen > 0) f.Payload.AsSpan(0, plen).CopyTo(b.AsSpan(p));
        return b;
    }

    public static bool TryDecodeVoiceFrame(ReadOnlySpan<byte> b, out Snet2VoiceFrame frame)
    {
        frame = default!;
        if (b.Length < 9) return false;
        int p = 0;
        byte codec = b[p++];
        byte channel = b[p++];
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(p, 4)); p += 4;
        int sl = b[p++];
        if (sl > 64 || b.Length < p + sl + 2) return false;
        string senderId = Encoding.UTF8.GetString(b.Slice(p, sl)); p += sl;
        int plen = BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(p, 2)); p += 2;
        if (plen > 512 || b.Length < p + plen) return false;
        byte[] payload = plen > 0 ? b.Slice(p, plen).ToArray() : Array.Empty<byte>();
        frame = new Snet2VoiceFrame(senderId, seq, channel, codec, payload);
        return true;
    }

    private static int QuantMm(double meters) =>
        double.IsFinite(meters) ? (int)Math.Clamp(Math.Round(meters * 1000.0), -2_000_000_000.0, 2_000_000_000.0) : 0;

    private static short QuantCms(double mps) =>
        double.IsFinite(mps) ? (short)Math.Clamp(Math.Round(mps * 100.0), -32767.0, 32767.0) : (short)0;

    private static short QuantCdeg(float deg) =>
        float.IsFinite(deg) ? (short)Math.Clamp(MathF.Round(deg * 100f), -32767f, 32767f) : (short)0;

    internal static ushort QuantHeading(double rad)
    {
        if (!double.IsFinite(rad)) return 0;
        double twoPi = Math.PI * 2.0;
        double m = rad % twoPi;
        if (m < 0) m += twoPi;
        return (ushort)Math.Clamp((int)Math.Round(m * (65536.0 / twoPi)), 0, 65535);
    }
}
