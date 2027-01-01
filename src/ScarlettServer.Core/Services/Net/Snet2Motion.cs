using System.Buffers.Binary;

namespace ScarlettServer.Services.Net;

/// <summary>
/// The movement of a player in a third of the bytes, from the server to the games. It names the player with a short number and leaves out
/// what almost never changes, which went before in a <see cref="LivePlayerCard"/>, and what has nothing to say at this moment.
/// Same layout as Snet2Motion.h in the client; both sides share the test vectors.
/// </summary>
public static class Snet2Motion
{
    private const int Wanted = 7, Moves = 1 << 3, Rides = 1 << 4, Drives = 1 << 5, Turns = 1 << 6, Aims = 1 << 7, Armoured = 1 << 8, Hurt = 1 << 9, Armed = 1 << 10, Acts = 1 << 11, Stamped = 1 << 12, Distant = 1 << 13;
    private const int UsualHealth = 200, LeastBytes = 7 + 9 + 2, MostBytes = 96;
    private const double PlaceStep = 0.002, PlaceMost = 16_000, AimStep = 0.02, AimMost = 650;

    public static byte[] Encode(Snet2MovementNode n, ushort slot, byte revision)
    {
        Span<byte> b = stackalloc byte[MostBytes];
        bool rides = n.Seat >= 0 || n.VehNetId != 0, drives = n.Seat == 0;
        bool distant = Math.Abs(n.X) > PlaceMost || Math.Abs(n.Y) > PlaceMost || Math.Abs(n.Z) > PlaceMost;
        int flags = Math.Min((int)n.WantedLevel, 6) | (n.VelX != 0 || n.VelY != 0 || n.VelZ != 0 ? Moves : 0) | (rides ? Rides : 0) | (drives ? Drives : 0) | (rides && n.HasRot3 ? Turns : 0)
            | (n.HasAimTarget ? Aims : 0) | (n.Armour != 0 ? Armoured : 0) | (n.Health != UsualHealth ? Hurt : 0) | (n.WeaponHash != 0 ? Armed : 0) | (n.CombatFlags != 0 ? Acts : 0)
            | (n.StampMs != 0 ? Stamped : 0) | (distant ? Distant : 0);
        int p = 0;
        U16(b, ref p, slot);
        U16(b, ref p, (ushort)n.Sequence);
        b[p++] = revision;
        U16(b, ref p, (ushort)flags);
        foreach (double at in (ReadOnlySpan<double>)[n.X, n.Y, n.Z])
        {
            int v = Whole(at, distant ? 0.001 : PlaceStep);
            for (int i = 0; i < (distant ? 4 : 3); i++) b[p++] = (byte)(v >> 8 * i);
        }
        U16(b, ref p, Snet2NodeCodecs.QuantHeading(n.HeadingRad));
        if ((flags & Stamped) != 0) U16(b, ref p, (ushort)n.StampMs);
        if ((flags & Moves) != 0) { I16(b, ref p, n.VelX, 0.01); I16(b, ref p, n.VelY, 0.01); I16(b, ref p, n.VelZ, 0.01); }
        if ((flags & Armed) != 0) Var(b, ref p, n.WeaponHash);
        if ((flags & Acts) != 0) Var(b, ref p, n.CombatFlags);
        if ((flags & Hurt) != 0) Var(b, ref p, (uint)Math.Max(0, n.Health));
        if ((flags & Armoured) != 0) Var(b, ref p, (uint)Math.Max(0, n.Armour));
        if (rides) { b[p++] = (byte)(sbyte)Math.Clamp(n.Seat, -128, 127); BinaryPrimitives.WriteUInt32LittleEndian(b[p..], n.VehNetId); p += 4; }
        if (drives) { I16(b, ref p, n.VehSteer, 1 / 32767.0); I16(b, ref p, n.VehFwdSpeed, 0.01); Var(b, ref p, n.VehFlags); }
        if ((flags & Turns) != 0) { I16(b, ref p, n.RotPitch, 0.01); I16(b, ref p, n.RotRoll, 0.01); I16(b, ref p, n.RotYaw, 0.01); }
        if ((flags & Aims) != 0)
        {
            // Where it aims, from where it is. Something too far away keeps its direction.
            double x = n.AimX - n.X, y = n.AimY - n.Y, z = n.AimZ - n.Z, most = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
            double less = most > AimMost ? AimMost / most : 1;
            I16(b, ref p, x * less, AimStep); I16(b, ref p, y * less, AimStep); I16(b, ref p, z * less, AimStep);
        }
        return b[..p].ToArray();
    }

    /// <summary>Whose it is and with which card it was written.</summary>
    public static bool TryPeek(ReadOnlySpan<byte> b, out ushort slot, out byte revision)
    {
        bool whole = b.Length is >= LeastBytes and <= MostBytes;
        (slot, revision) = whole ? (BinaryPrimitives.ReadUInt16LittleEndian(b), b[4]) : default;
        return whole;
    }

    /// <param name="card">The one of its number.</param>
    /// <param name="lastSequence">Of the same player, to know the half of the number that does not travel.</param>
    public static bool TryDecode(ReadOnlySpan<byte> b, LivePlayerCard card, uint lastSequence, out Snet2MovementNode n)
    {
        n = default!;
        if (!TryPeek(b, out ushort slot, out _) || slot != card.Slot) return false;
        int p = 2, flags = BinaryPrimitives.ReadUInt16LittleEndian(b[5..]);
        uint sequence = lastSequence + (uint)(short)(ReadU16(b, ref p) - (ushort)lastSequence);
        p = 7;
        bool distant = (flags & Distant) != 0;
        if (distant && b.Length < LeastBytes + 3) return false;
        Span<double> at = stackalloc double[3];
        for (int axis = 0; axis < 3; axis++)
        {
            int v = b[p] | b[p + 1] << 8 | b[p + 2] << 16;
            at[axis] = distant ? (v | b[p + 3] << 24) * 0.001 : (v << 8 >> 8) * PlaceStep;
            p += distant ? 4 : 3;
        }
        double heading = ReadU16(b, ref p) * (Math.PI * 2 / 65536), vx = 0, vy = 0, vz = 0, steer = 0, forward = 0, pitch = 0, roll = 0, yaw = 0, ax = 0, ay = 0, az = 0;
        uint weapon = 0, acts = 0, health = UsualHealth, armour = 0, vehFlags = 0, net = 0;
        ushort stamp = 0;
        int seat = -1;
        bool ok = true;
        if ((flags & Stamped) != 0) ok = Room(b, p, 2) && (stamp = ReadU16(b, ref p)) >= 0;
        if (ok && (flags & Moves) != 0) ok = ReadI16(b, ref p, 0.01, out vx) && ReadI16(b, ref p, 0.01, out vy) && ReadI16(b, ref p, 0.01, out vz);
        if (ok && (flags & Armed) != 0) ok = ReadVar(b, ref p, out weapon);
        if (ok && (flags & Acts) != 0) ok = ReadVar(b, ref p, out acts);
        if (ok && (flags & Hurt) != 0) ok = ReadVar(b, ref p, out health);
        if (ok && (flags & Armoured) != 0) ok = ReadVar(b, ref p, out armour);
        if (ok && (flags & Rides) != 0 && (ok = Room(b, p, 5))) { seat = (sbyte)b[p]; net = BinaryPrimitives.ReadUInt32LittleEndian(b[(p + 1)..]); p += 5; }
        if (ok && (flags & Drives) != 0) ok = ReadI16(b, ref p, 1 / 32767.0, out steer) && ReadI16(b, ref p, 0.01, out forward) && ReadVar(b, ref p, out vehFlags);
        if (ok && (flags & Turns) != 0) ok = ReadI16(b, ref p, 0.01, out pitch) && ReadI16(b, ref p, 0.01, out roll) && ReadI16(b, ref p, 0.01, out yaw);
        if (ok && (flags & Aims) != 0) ok = ReadI16(b, ref p, AimStep, out ax) && ReadI16(b, ref p, AimStep, out ay) && ReadI16(b, ref p, AimStep, out az);
        if (!ok || p != b.Length || health > int.MaxValue || armour > int.MaxValue) return false;
        bool aims = (flags & Aims) != 0, rides = (flags & Rides) != 0;
        n = new Snet2MovementNode(card.Player, sequence, at[0], at[1], at[2], heading, vx, vy, vz, (float)Math.Cos(heading / 2), 0, (float)Math.Sin(heading / 2), 0,
            seat, net, rides ? card.VehModel : 0, card.PedModel, weapon, (int)health, (int)armour, acts, (float)steer, (float)forward, vehFlags, 0, card.Name, (byte)Math.Min(flags & Wanted, 6),
            (flags & Turns) != 0, (float)pitch, (float)roll, (float)yaw, aims, aims ? (float)(at[0] + ax) : 0, aims ? (float)(at[1] + ay) : 0, aims ? (float)(at[2] + az) : 0, stamp);
        return true;
    }

    /// <summary>On foot, in the same place and doing the same. It is compared with the last one that was different, so nobody goes away little by little.</summary>
    public static bool IsStill(Snet2MovementNode a, Snet2MovementNode b) =>
        a.Seat < 0 && a.VehNetId == 0 && Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(a.Z - b.Z) < 0.01
        && Math.Abs(Math.IEEERemainder(a.HeadingRad - b.HeadingRad, Math.PI * 2)) < 0.01
        && (!b.HasAimTarget || Math.Abs(a.AimX - b.AimX) + Math.Abs(a.AimY - b.AimY) + Math.Abs(a.AimZ - b.AimZ) < 0.1)
        && a with
        {
            Sequence = b.Sequence, StampMs = b.StampMs, X = b.X, Y = b.Y, Z = b.Z, HeadingRad = b.HeadingRad, QuatW = b.QuatW, QuatX = b.QuatX, QuatY = b.QuatY, QuatZ = b.QuatZ,
            RotPitch = b.RotPitch, RotRoll = b.RotRoll, RotYaw = b.RotYaw, AimX = b.AimX, AimY = b.AimY, AimZ = b.AimZ,
        } == b;

    private static int Whole(double v, double step) => double.IsFinite(v) ? (int)Math.Clamp(Math.Round(v / step), int.MinValue, int.MaxValue) : 0;
    private static void U16(Span<byte> b, ref int p, ushort v) { BinaryPrimitives.WriteUInt16LittleEndian(b[p..], v); p += 2; }
    private static void I16(Span<byte> b, ref int p, double v, double step) { BinaryPrimitives.WriteInt16LittleEndian(b[p..], (short)Math.Clamp(Whole(v, step), -32767, 32767)); p += 2; }
    private static void Var(Span<byte> b, ref int p, uint v) { for (; v > 127; v >>= 7) b[p++] = (byte)(v | 128); b[p++] = (byte)v; }

    private static bool Room(ReadOnlySpan<byte> b, int p, int n) => p + n <= b.Length;
    private static ushort ReadU16(ReadOnlySpan<byte> b, ref int p) { p += 2; return BinaryPrimitives.ReadUInt16LittleEndian(b[(p - 2)..]); }
    private static bool ReadI16(ReadOnlySpan<byte> b, ref int p, double step, out double v)
    {
        bool ok = Room(b, p, 2);
        v = ok ? BinaryPrimitives.ReadInt16LittleEndian(b[p..]) * step : 0;
        p += 2;
        return ok;
    }
    private static bool ReadVar(ReadOnlySpan<byte> b, ref int p, out uint v)
    {
        v = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            if (p >= b.Length) return false;
            byte one = b[p++];
            v |= (uint)(one & 127) << shift;
            if (one < 128) return true;
        }
        return false;
    }
}

/// <summary>What a game knows of the short numbers: with it, each short movement is again a whole one.</summary>
public sealed class Snet2CardBook
{
    private readonly Dictionary<ushort, (LivePlayerCard Card, uint Sequence)> _known = [];

    public void Clear() => _known.Clear();

    public void Learn(LivePlayerCard card)
    {
        // The ones of the postures only say the name.
        if (card.Revision != 0) _known[card.Slot] = (card, _known.TryGetValue(card.Slot, out var old) ? old.Sequence : 0);
    }

    /// <summary>A whole movement goes with each card, so that nobody waits for it. It also says the whole number, and the models before the card does.</summary>
    public void Saw(Snet2MovementNode n)
    {
        foreach ((ushort slot, (LivePlayerCard card, _)) in _known)
        {
            if (!string.Equals(card.Player, n.PlayerId, StringComparison.Ordinal)) continue;
            _known[slot] = (card with { Name = n.DisplayName, PedModel = n.PedModel, VehModel = n.VehModel != 0 ? n.VehModel : card.VehModel }, n.Sequence);
            return;
        }
    }

    /// <summary>Null when its card has not arrived yet, or is not a movement.</summary>
    public Snet2MovementNode? Read(ReadOnlySpan<byte> motion)
    {
        if (!Snet2Motion.TryPeek(motion, out ushort slot, out _) || !_known.TryGetValue(slot, out var known) || !Snet2Motion.TryDecode(motion, known.Card, known.Sequence, out Snet2MovementNode n)) return null;
        if (unchecked((int)(n.Sequence - known.Sequence)) > 0) _known[slot] = (known.Card, n.Sequence);
        return n;
    }
}
